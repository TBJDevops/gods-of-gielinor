using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Abilities;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;
using Pantheon.Sim.Items;
using Pantheon.Sim.Traits;

namespace Pantheon.Sim.Combat
{
    /// <summary>Details of one damage instance, passed to trait hooks after it resolves.</summary>
    public sealed class DamageInfo
    {
        public CombatUnit? Source;
        public CombatUnit Target = null!;
        /// <summary>Amount before amplification, crits and resistances.</summary>
        public int RawAmount;
        /// <summary>Amount after resistances (including any part absorbed by shields).</summary>
        public int FinalAmount;
        public DamageKind Kind;
        public DamageSource From;
        public string? Ability;
        public bool Crit;
    }

    /// <summary>A damage instance about to be worked out. <see cref="CombatEffect.ModifyHit"/> may change how it works.</summary>
    public sealed class Hit
    {
        public CombatUnit Source = null!;
        public CombatUnit Target = null!;
        public DamageKind Kind;
        public DamageSource From;
        public string? Ability;

        /// <summary>Per-mille more damage (adds to the other bonuses).</summary>
        public int BonusPm;
        /// <summary>Basic attacks can always deal critical hits; other damage only if an effect says so.</summary>
        public bool CanCrit;
        /// <summary>Per-mille of armor or magic resist ignored; the second only counts for critical hits.</summary>
        public int IgnoreResistPm, CritIgnoreResistPm;
        public bool IgnoreShields;
        /// <summary>Per-mille less damage (adds to the target's other damage reduction).</summary>
        public int ReductionPm;
    }

    /// <summary>
    /// Runs one combat deterministically: same <see cref="GameData"/> + same <see cref="CombatSetup"/> = same event log.
    /// Units act in ascending ID order each tick; IDs alternate between teams so neither side always acts first.
    /// </summary>
    public sealed class CombatSim
    {
        public GameData Data { get; }
        public Pcg32 Rng { get; }
        public int Tick { get; private set; }
        /// <summary>All units, in ID order (dead ones included).</summary>
        public IReadOnlyList<CombatUnit> Units => _units;
        public IReadOnlyList<ActiveEffect> ActiveEffects => _effects;

        private readonly List<CombatUnit> _units = new List<CombatUnit>();
        private readonly List<ActiveEffect> _effects = new List<ActiveEffect>();
        private readonly List<CombatEvent> _traitsShown = new List<CombatEvent>();
        private readonly Dictionary<Placement, CombatUnit> _placed = new Dictionary<Placement, CombatUnit>();
        private readonly Board<CombatUnit> _board = new Board<CombatUnit>();
        private readonly List<CombatEvent> _events = new List<CombatEvent>();
        private int _suddenDeathPulses;

        public CombatSim(GameData data, CombatSetup setup)
        {
            Data = data;
            Rng = new Pcg32(setup.Seed);
            Spawn(setup);
            ActivateEffects(setup);
        }

        // ================= Setup =================

        private void Spawn(CombatSetup setup)
        {
            // Interleave teams: team0[0], team1[0], team0[1], team1[1], ...
            int id = 1;
            int max = Math.Max(setup.Teams[0].Count, setup.Teams[1].Count);
            for (int i = 0; i < max; i++)
            {
                for (int team = 0; team < 2; team++)
                {
                    if (i >= setup.Teams[team].Count) continue;
                    var p = setup.Teams[team][i];
                    if (p.Star < 1 || p.Star > 3) throw new ArgumentException($"Star must be 1-3 ({p.UnitId})");
                    if (p.Col < 0 || p.Col >= Board<CombatUnit>.Cols || p.Row < 0 || p.Row >= Board<CombatUnit>.RowsPerTeam)
                        throw new ArgumentException($"Placement out of bounds ({p.UnitId} at {p.Col},{p.Row})");
                    var pos = ToBoard(team, p.Col, p.Row);
                    if (!_board.IsFree(pos)) throw new ArgumentException($"Two units on the same hex {pos}");
                    var unit = new CombatUnit(id++, team, Data.Unit(p.UnitId), p.Star, pos);
                    foreach (var b in p.Bonuses) unit.AddBonus(b.Kind, b.Value);
                    foreach (var item in p.Items)
                    {
                        foreach (var b in item.Stats) unit.AddBonus(b.Kind, b.Value);
                        if (item.Domain != null) unit.AddTrait(item.Domain);
                        unit.Items.Add(item);
                    }
                    _units.Add(unit);
                    _placed.Add(p, unit);
                    _board.Set(pos, unit);
                }
            }
        }

        /// <summary>Player coordinates → board coordinates. Team 1's half is rotated 180°.</summary>
        public static Hex ToBoard(int team, int col, int row) =>
            team == 0
                ? new Hex(col, Board<CombatUnit>.RowsPerTeam - 1 - row)
                : new Hex(Board<CombatUnit>.Cols - 1 - col, Board<CombatUnit>.RowsPerTeam + Board<CombatUnit>.GapRows + row);

        private void ActivateEffects(CombatSetup setup)
        {
            for (int team = 0; team < 2; team++)
            {
                var teamUnits = _units.Where(u => u.Team == team).ToList();
                foreach (var trait in Data.Traits.OrderBy(t => t.Id, StringComparer.Ordinal))
                {
                    var members = teamUnits.Where(u => u.HasTrait(trait.Id)).ToList();
                    int count = members.Select(u => u.Def.Id).Distinct(StringComparer.Ordinal).Count();
                    if (count > 0 && setup.TraitBonus[team].TryGetValue(trait.Id, out int more)) count += more;
                    int tier = trait.TierFor(count);
                    if (tier == 0) continue;
                    _traitsShown.Add(new CombatEvent { Type = "trait_active", Team = team, Trait = trait.Id, Count = count, Tier = tier });
                    var behavior = TraitRegistry.Find(trait.Id);
                    if (behavior != null) _effects.Add(new ActiveEffect(behavior, trait.Values, team, tier, members));
                }
                foreach (var e in setup.Effects[team])
                    _effects.Add(new ActiveEffect(EffectRegistry.Get(e.Id), e.Values, team, e.Tier,
                        e.Holder != null ? new List<CombatUnit> { _placed[e.Holder] } : new List<CombatUnit>()));
                foreach (var u in teamUnits)
                    foreach (var item in u.Items)
                        if (ItemRegistry.Find(item.Id) is CombatEffect effect)
                            _effects.Add(new ActiveEffect(effect, item.Values, team, 1, new List<CombatUnit> { u }));
            }
            // Order hooks by id, then team, so both teams' setup happens in a fair, fixed order (OrderBy is stable).
            var ordered = _effects.OrderBy(e => e.Behavior.Id, StringComparer.Ordinal).ThenBy(e => e.Team).ToList();
            _effects.Clear();
            _effects.AddRange(ordered);
        }

        // ================= Main loop =================

        public CombatResult Run()
        {
            foreach (var t in _effects) t.Behavior.OnCombatStart(this, t);   // stat changes, both teams
            foreach (var u in _units) EmitSpawn(u, null, null);
            foreach (var e in _traitsShown) Emit(e);
            foreach (var t in _effects) t.Behavior.OnCombatOpening(this, t); // actions (leaps, shields, bolts)

            int winner = WinnerOrNone();
            while (winner == int.MinValue && Tick < CombatRules.MaxTicks)
            {
                Tick++;
                SuddenDeath();
                LandHits();
                foreach (var t in _effects) t.Behavior.OnTick(this, t);
                int count = _units.Count; // whoever joins now acts from the next tick
                for (int i = 0; i < count; i++)
                    if (_units[i].Alive) Step(_units[i]);
                winner = _endedBy ?? WinnerOrNone();
            }
            if (winner == int.MinValue) winner = -1;

            Emit(new CombatEvent { Type = "combat_end", Winner = winner });
            return new CombatResult
            {
                Winner = winner,
                Ticks = Tick,
                Events = _events,
                Survivors = _units.Where(u => u.Alive && !u.IsSummon).ToList(),
                Units = _units.ToList(),
            };
        }

        private int? _endedBy;
        /// <summary>Ends the fight after this tick, whoever is still standing (someone flees, help arrives, time runs out).</summary>
        public void End(int winner) => _endedBy ??= winner;

        private void EmitSpawn(CombatUnit u, string? kind, CombatUnit? from) =>
            Emit(new CombatEvent
            {
                Type = "spawn", Src = u.Id, Dst = from?.Id, Unit = u.Def.Id, Team = u.Team, Star = u.Star,
                Col = u.Pos.Col, Row = u.Pos.Row, Amount = u.MaxHp, Kind = kind,
                Items = u.Items.Count == 0 ? null : u.Items.Select(i => i.Id).ToList(),
            });

        /// <summary>Returns the winning team, -1 for a draw (both wiped), or int.MinValue if combat continues.</summary>
        private int WinnerOrNone()
        {
            bool a = _units.Any(u => u.Alive && u.Team == 0);
            bool b = _units.Any(u => u.Alive && u.Team == 1);
            if (a && b) return int.MinValue;
            if (a) return 0;
            if (b) return 1;
            return -1;
        }

        private void SuddenDeath()
        {
            if (Tick <= CombatRules.SuddenDeathTick) return;
            if ((Tick - CombatRules.SuddenDeathTick) % CombatRules.TicksPerSecond != 0) return;
            _suddenDeathPulses++;
            int dmg = CombatRules.SuddenDeathDamagePerPulse * _suddenDeathPulses;
            foreach (var u in _units.ToArray())
                if (u.Alive) DealDamage(null, u, dmg, DamageKind.True, DamageSource.SuddenDeath, null);
        }

        private void Step(CombatUnit u)
        {
            TickStatuses(u);
            if (!u.Alive || u.IsStunned) return;

            var taunter = u.Statuses.Find(s => s.Kind == StatusKind.Taunt)?.Source;
            if (taunter != null && taunter.Alive) u.Target = taunter;
            else if (u.Target == null || !u.Target.Alive || u.Target.Has(StatusKind.Untargetable) || Hex.Distance(u.Pos, u.Target.Pos) > u.Range)
                u.Target = NearestEnemy(u);
            var target = u.Target;
            if (target == null) return;

            bool inRange = Hex.Distance(u.Pos, target.Pos) <= u.Range;
            if (u.Mana >= u.ManaMax && !u.Has(StatusKind.Silence) && (inRange || AbilityRegistry.Get(u.Def.Ability.Id).FromAnywhere))
            {
                Cast(u);
                return;
            }

            if (inRange)
            {
                u.AttackProgress += EffectiveAttackSpeed(u);
                if (u.AttackProgress >= CombatRules.AttackThreshold)
                {
                    u.AttackProgress -= CombatRules.AttackThreshold;
                    Attack(u, target);
                }
                return;
            }

            if (u.Has(StatusKind.Root)) return;
            if (u.MoveCooldown > 0) { u.MoveCooldown--; return; }
            var step = _board.FirstStepToward(u.Pos, target.Pos, u.Range);
            if (step == null) return; // blocked this tick; try again next tick
            MoveUnit(u, step.Value, "move");
            u.MoveCooldown = CombatRules.MoveTicksPerHex;
            u.AttackProgress = Math.Min(u.AttackProgress, CombatRules.AttackThreshold / 2);
        }

        private void Attack(CombatUnit u, CombatUnit target)
        {
            // A boosted attack speed also shortens the wind-up.
            int windup = Math.Max(1, u.Windup * u.AttackSpeedPm / Math.Max(1, Math.Max(u.AttackSpeedPm, EffectiveAttackSpeed(u))));
            bool missile = u.Range > 1;
            int travel = missile ? Math.Max(1, Hex.Distance(u.Pos, target.Pos) * CombatRules.MissileTenthTicksPerHex / 10) : 0;
            Emit(new CombatEvent { Type = "attack", Src = u.Id, Dst = target.Id, Windup = windup, Travel = missile ? travel : (int?)null });
            _hits.Add(new PendingHit { Tick = Tick + windup + travel, LeavesAt = Tick + windup, By = u, On = target, Missile = missile });
        }

        private sealed class PendingHit
        {
            public int Tick, LeavesAt;
            public CombatUnit By = null!, On = null!;
            public bool Missile;
            public bool Cancelled;
        }

        private readonly List<PendingHit> _hits = new List<PendingHit>();

        /// <summary>
        /// Swings and missiles that arrive this tick, in the order they were started. A fighter who falls mid-swing doesn't
        /// hit, but an arrow already in the air does.
        /// </summary>
        private void LandHits()
        {
            foreach (var h in _hits)
                if (!h.By.Alive && Tick <= h.LeavesAt) h.Cancelled = true;
            for (int i = 0; i < _hits.Count; i++)
            {
                var h = _hits[i];
                if (h.Tick > Tick || h.Cancelled) continue;
                h.Cancelled = true;
                if (h.On.Alive && (h.Missile || h.By.Alive)) Land(h.By, h.On);
            }
            _hits.RemoveAll(h => h.Cancelled);
        }

        private void Land(CombatUnit u, CombatUnit target)
        {
            if (Misses(u, target))
            {
                Emit(new CombatEvent { Type = "damage", Src = u.Id, Dst = target.Id, Amount = 0, Kind = KindName(DamageKind.Physical) });
                foreach (var t in _effects) t.Behavior.OnAttackMissed(this, t, u, target);
            }
            else
            {
                DealDamage(u, target, EffectiveAttackDamage(u), DamageKind.Physical, DamageSource.Attack, null);
                foreach (var s in u.Statuses.ToArray())
                    if (s.Kind == StatusKind.OnHitMagic && target.Alive)
                        DealDamage(u, target, s.Value, DamageKind.Magic, DamageSource.OnHit, s.Id);
                foreach (var t in _effects) t.Behavior.OnAttackLanded(this, t, u, target);
            }
            if (u.Alive) u.Mana = Math.Min(u.ManaMax, u.Mana + u.ManaPerAttack);
        }

        private bool Misses(CombatUnit u, CombatUnit target)
        {
            if (u.Range <= 1 && target.Has(StatusKind.Airborne) || target.Has(StatusKind.Untargetable)) return true;
            foreach (var t in _effects) if (t.Behavior.BlocksAttack(this, t, u, target)) return true;
            int dodge = Math.Min(CombatRules.MaxDodgePm, StatBonus(target, StatKind.DodgePm));
            return dodge > 0 && Rng.ChancePm(dodge);
        }

        private void Cast(CombatUnit u)
        {
            u.Mana = 0;
            u.Casts++;
            u.ChainedThisCast = false;
            Emit(new CombatEvent { Type = "cast", Src = u.Id, Ability = u.Def.Ability.Id });
            AbilityRegistry.Get(u.Def.Ability.Id).Cast(this, u);
            foreach (var t in _effects) t.Behavior.OnCast(this, t, u);
        }

        private void TickStatuses(CombatUnit u)
        {
            foreach (var s in u.Statuses.ToArray())
            {
                s.ElapsedTicks++;
                if (s.Kind == StatusKind.Bleed && s.ElapsedTicks % CombatRules.TicksPerSecond == 0 && u.Alive)
                    DealDamage(s.Source, u, s.Value, DamageKind.True, DamageSource.Bleed, s.Id);
                // Venom bites a third harder every second, up to three times as hard.
                if (s.Kind == StatusKind.Venom && s.ElapsedTicks % CombatRules.TicksPerSecond == 0 && u.Alive)
                    DealDamage(s.Source, u, s.Value + s.Value * Math.Min(6, s.ElapsedTicks / CombatRules.TicksPerSecond - 1) / 3, DamageKind.True, DamageSource.Bleed, s.Id);
                if (s.Kind == StatusKind.Regen && s.ElapsedTicks % CombatRules.TicksPerSecond == 0) Heal(s.Source, u, s.Value, s.Id);
                s.RemainingTicks--;
                if (s.RemainingTicks <= 0 && u.Statuses.Remove(s))
                    Emit(new CombatEvent { Type = "status_remove", Dst = u.Id, Status = s.Id });
            }
            foreach (var sh in u.Shields.ToArray())
            {
                sh.RemainingTicks--;
                if (sh.RemainingTicks <= 0 && u.Shields.Remove(sh))
                    Emit(new CombatEvent { Type = "shield_end", Dst = u.Id, Status = sh.Id, Amount = sh.Amount });
            }
        }

        // ================= Stats =================

        /// <summary>Everything that adds to a stat right now: permanent bonuses, statuses, traits and other effects.
        /// (Permanent HP, damage, armor and magic resist are already in the unit's own numbers.)</summary>
        public int StatBonus(CombatUnit u, StatKind kind)
        {
            int total = u.Bonus(kind);
            foreach (var s in u.Statuses) if (StatOf(s.Kind) == kind) total += s.Value;
            foreach (var t in _effects) total += t.Behavior.StatBonus(this, t, u, kind);
            return total;
        }

        private static StatKind? StatOf(StatusKind s) => s switch
        {
            StatusKind.AttackSpeed => StatKind.AttackSpeedPm,
            StatusKind.DamageAmp => StatKind.DamageAmpPm,
            StatusKind.DamageReduction => StatKind.DamageReductionPm,
            StatusKind.AbilityPower => StatKind.AbilityPowerPm,
            StatusKind.Lifesteal => StatKind.LifestealPm,
            StatusKind.Armor => StatKind.Armor,
            StatusKind.Dodge => StatKind.DodgePm,
            _ => (StatKind?)null,
        };

        public int EffectiveAttackSpeed(CombatUnit u) =>
            Math.Min(CombatRules.MaxAttackSpeedPm, Pm.Boost(u.AttackSpeedPm, Math.Max(-800, StatBonus(u, StatKind.AttackSpeedPm))));

        public int EffectiveAttackDamage(CombatUnit u) => u.AttackDamage + StatBonus(u, StatKind.AttackDamage);

        public int EffectiveArmor(CombatUnit u) =>
            Math.Max(0, Pm.Of(u.Armor + StatBonus(u, StatKind.Armor), 1000 - Math.Min(1000, u.Strongest(StatusKind.ArmorShred))));

        public int EffectiveMagicResist(CombatUnit u) =>
            Math.Max(0, Pm.Of(u.MagicResist + StatBonus(u, StatKind.MagicResist), 1000 - Math.Min(1000, u.Strongest(StatusKind.MrShred))));

        /// <summary>One of an ability's numbers after the caster's ability power.</summary>
        public int WithAbilityPower(CombatUnit caster, int value) =>
            Pm.Boost(value, Math.Max(-900, Pm.Boost(StatBonus(caster, StatKind.AbilityPowerPm), StatBonus(caster, StatKind.AbilityPowerScalePm))));

        // ================= Actions used by abilities and traits =================

        /// <summary>Deals damage and resolves shields, lifesteal, mana, death and trait hooks. Returns damage after resistances.</summary>
        public int DealDamage(CombatUnit? src, CombatUnit dst, int amount, DamageKind kind, DamageSource from, string? ability, bool forceCrit = false)
        {
            if (!dst.Alive || amount <= 0) return 0;

            int raw = amount;
            bool crit = false;
            int ignoreResist = 0, reduction = 0;
            bool ignoreShields = false;
            if (src != null)
            {
                var hit = new Hit { Source = src, Target = dst, Kind = kind, From = from, Ability = ability, CanCrit = from == DamageSource.Attack };
                foreach (var t in _effects) t.Behavior.ModifyHit(this, t, hit);
                int amp = StatBonus(src, StatKind.DamageAmpPm) + hit.BonusPm;
                foreach (var t in _effects) amp += t.Behavior.DamageBonusAgainst(this, t, src, dst);
                raw = Pm.Boost(raw, Math.Max(-900, amp));
                if (forceCrit || (hit.CanCrit && Rng.ChancePm(src.CritChancePm + StatBonus(src, StatKind.CritChancePm))))
                {
                    crit = true;
                    raw = Pm.Of(raw, src.CritDamagePm + StatBonus(src, StatKind.CritDamagePm));
                }
                ignoreResist = Math.Min(1000, hit.IgnoreResistPm + (crit ? hit.CritIgnoreResistPm : 0));
                reduction = hit.ReductionPm;
                ignoreShields = hit.IgnoreShields;
            }

            int final = kind switch
            {
                DamageKind.Physical => Pm.MulDiv(raw, 100, 100 + Pm.Of(EffectiveArmor(dst), 1000 - ignoreResist)),
                DamageKind.Magic => Pm.MulDiv(raw, 100, 100 + Pm.Of(EffectiveMagicResist(dst), 1000 - ignoreResist)),
                _ => raw,
            };
            if (from != DamageSource.SuddenDeath)
                final = Pm.Boost(final, -Math.Min(CombatRules.MaxDamageReductionPm, StatBonus(dst, StatKind.DamageReductionPm) + reduction));
            if (final < 1) final = 1;

            // Shields absorb first, oldest first.
            int remaining = final, absorbed = 0;
            List<Shield>? broken = null;
            foreach (var sh in dst.Shields)
            {
                if (remaining == 0 || ignoreShields) break;
                int take = Math.Min(sh.Amount, remaining);
                sh.Amount -= take;
                remaining -= take;
                absorbed += take;
                if (sh.Amount == 0) (broken ??= new List<Shield>()).Add(sh);
            }
            if (broken != null) foreach (var sh in broken) dst.Shields.Remove(sh);

            dst.Hp -= remaining;
            Emit(new CombatEvent
            {
                Type = "damage", Src = src?.Id, Dst = dst.Id, Amount = final, Shielded = absorbed > 0 ? absorbed : (int?)null,
                Kind = KindName(kind), Crit = crit ? true : (bool?)null, Ability = ability,
            });

            if (remaining > 0 && dst.Hp > 0)
                dst.Mana = Math.Min(dst.ManaMax, dst.Mana + Math.Min(CombatRules.MaxManaFromDamage, Pm.MulDiv(remaining, 100, dst.MaxHp)));

            if (src != null && src.Alive)
            {
                int heal = Pm.Of(final, StatBonus(src, StatKind.LifestealPm));
                if (heal > 0) Heal(src, src, heal, "lifesteal");
            }

            if (broken != null)
                foreach (var sh in broken)
                {
                    Emit(new CombatEvent { Type = "shield_end", Dst = dst.Id, Status = sh.Id, Amount = 0 });
                    sh.OnBreak?.Invoke(this);
                }

            if (dst.Hp <= 0 && dst.Alive) Kill(dst, src);

            var info = new DamageInfo { Source = src, Target = dst, RawAmount = amount, FinalAmount = final, Kind = kind, From = from, Ability = ability, Crit = crit };
            foreach (var t in _effects) t.Behavior.OnDamageDealt(this, t, info);
            return final;
        }

        public int Heal(CombatUnit? src, CombatUnit dst, int amount, string? ability)
        {
            if (!dst.Alive || amount <= 0) return 0;
            amount = Pm.Of(amount, 1000 - Math.Min(1000, dst.Strongest(StatusKind.HealCut)));
            int actual = Math.Min(amount, dst.MaxHp - dst.Hp);
            if (actual <= 0) return 0;
            dst.Hp += actual;
            Emit(new CombatEvent { Type = "heal", Src = src?.Id, Dst = dst.Id, Amount = actual, Ability = ability });
            return actual;
        }

        /// <summary>Gives mana outside of attacking and being hit (those aren't shown as events).</summary>
        public void AddMana(CombatUnit u, int amount, string id)
        {
            int gained = u.Alive ? Math.Min(amount, u.ManaMax - u.Mana) : 0;
            if (gained <= 0) return;
            u.Mana += gained;
            Emit(new CombatEvent { Type = "mana", Dst = u.Id, Amount = gained, Ability = id });
        }

        /// <summary>Adds a shield. One with the same id is topped up to the new amount instead of stacking.</summary>
        public void AddShield(CombatUnit dst, string id, int amount, int ticks, Action<CombatSim>? onBreak = null)
        {
            if (!dst.Alive || amount <= 0) return;
            var shield = dst.Shields.Find(s => s.Id == id);
            if (shield == null) dst.Shields.Add(shield = new Shield { Id = id });
            int added = Math.Max(0, amount - shield.Amount);
            shield.Amount += added;
            shield.RemainingTicks = Math.Max(shield.RemainingTicks, ticks);
            shield.OnBreak = onBreak;
            if (added > 0) Emit(new CombatEvent { Type = "shield", Dst = dst.Id, Status = id, Amount = added });
        }

        /// <summary>Adds a status. A status with the same id on the same unit is refreshed (stronger value, longer duration).</summary>
        public void AddStatus(CombatUnit dst, string id, StatusKind kind, int value, int ticks, CombatUnit? src)
        {
            if (!dst.Alive || ticks <= 0) return;
            if (kind == StatusKind.Stun && Tick < dst.SteadyUntil) return;
            var existing = dst.Statuses.Find(s => s.Id == id);
            // Nothing new to show when an attack merely keeps a slow going.
            bool show = existing == null || kind == StatusKind.Stun || Math.Abs(value) > Math.Abs(existing.Value);
            if (existing != null)
            {
                if (Math.Abs(value) > Math.Abs(existing.Value)) existing.Value = value;
                existing.RemainingTicks = Math.Max(existing.RemainingTicks, ticks);
                existing.Source = src;
            }
            else
            {
                dst.Statuses.Add(new Status
                {
                    Id = id, Kind = kind, Value = value, RemainingTicks = ticks, Source = src,
                    Harmful = src != null && src.Team != dst.Team,
                });
            }
            if (show) Emit(new CombatEvent { Type = "status_add", Src = src?.Id, Dst = dst.Id, Status = id, Amount = value });
        }

        /// <summary>Takes away everything enemies put on a unit.</summary>
        public void Cleanse(CombatUnit u)
        {
            foreach (var s in u.Statuses.ToArray())
                if (s.Harmful && u.Statuses.Remove(s)) Emit(new CombatEvent { Type = "status_remove", Dst = u.Id, Status = s.Id });
        }

        /// <summary>Brings a unit into the fight on the free hex nearest to <paramref name="near"/>. Null if there is no room.</summary>
        /// <param name="kind">"shade" or "summon": how the client shows it.</param>
        /// <param name="from">The unit it comes from.</param>
        public CombatUnit? Summon(UnitDef def, int star, int team, Hex near, string kind, CombatUnit from, int hp, int attackDamage)
        {
            var spot = _board.NearestFree(near);
            if (spot == null) return null;
            var unit = new CombatUnit(_units.Count + 1, team, def, star, spot.Value) { IsSummon = true };
            unit.MaxHp = unit.Hp = Math.Max(1, hp);
            unit.AttackDamage = attackDamage;
            _units.Add(unit);
            _board.Set(unit.Pos, unit);
            EmitSpawn(unit, kind, from);
            return unit;
        }

        /// <summary>Knocks a unit away from a hex, as far as there is free ground. As a "leap", the unit jumps back itself.</summary>
        public void Push(CombatUnit u, Hex away, int hexes, string eventType = "push")
        {
            if (!u.Alive || (eventType == "push" && Tick < u.SteadyUntil)) return;
            var to = u.Pos;
            for (int i = 0; i < hexes; i++)
            {
                var next = to;
                for (int d = 0; d < 6; d++)
                {
                    var n = to.Neighbor(d);
                    if (_board.IsFree(n) && Gap(n, away) > Gap(next, away)) next = n;
                }
                if (next == to) break;
                to = next;
            }
            MoveUnit(u, to, eventType);
        }

        /// <summary>Sends a unit to the free hex farthest from a place; a random one if several are as far.</summary>
        public void Teleport(CombatUnit u, Hex away)
        {
            if (!u.Alive || Tick < u.SteadyUntil) return;
            var best = new List<Hex>();
            for (int row = 0; row < Board<CombatUnit>.Rows; row++)
                for (int col = 0; col < Board<CombatUnit>.Cols; col++)
                {
                    var h = new Hex(col, row);
                    if (!_board.IsFree(h)) continue;
                    int farther = best.Count == 0 ? 1 : Hex.Distance(h, away) - Hex.Distance(best[0], away);
                    if (farther > 0) best.Clear();
                    if (farther >= 0) best.Add(h);
                }
            if (best.Count > 0) MoveUnit(u, best[Rng.NextInt(best.Count)], "teleport");
        }

        /// <summary>How far apart two hexes are as the crow flies (squared), so that pushes go straight back instead of sideways.</summary>
        private static int Gap(Hex a, Hex b)
        {
            int r = a.Row - b.Row;
            int q = (a.Col - (a.Row - (a.Row & 1)) / 2) - (b.Col - (b.Row - (b.Row & 1)) / 2);
            return q * q + r * r + q * r;
        }

        /// <summary>Moves a unit to a free hex. <paramref name="eventType"/> is "move", "leap", "dash", "push" or "teleport".</summary>
        public void MoveUnit(CombatUnit u, Hex to, string eventType)
        {
            if (u.Pos == to) return;
            if (!_board.IsFree(to)) throw new InvalidOperationException($"Hex {to} is occupied");
            _board.Set(u.Pos, null);
            u.Pos = to;
            _board.Set(to, u);
            Emit(new CombatEvent { Type = eventType, Src = u.Id, Col = to.Col, Row = to.Row });
        }

        /// <summary>Puts a unit back on the hex it started the fight on, or the free one nearest to it.</summary>
        public void ReturnToStart(CombatUnit u)
        {
            var spot = u.Pos == u.Start ? null : _board.NearestFree(u.Start);
            if (spot != null && Hex.Distance(spot.Value, u.Start) < Hex.Distance(u.Pos, u.Start)) MoveUnit(u, spot.Value, "leap");
            u.Target = null;
        }

        /// <summary>Moves <paramref name="u"/> next to <paramref name="target"/> (first free neighbour, else nearest free hex).</summary>
        public void JumpNextTo(CombatUnit u, CombatUnit target, string eventType)
        {
            if (u.Has(StatusKind.Root)) return;
            for (int d = 0; d < 6; d++)
            {
                var n = target.Pos.Neighbor(d);
                if (n == u.Pos) return; // already adjacent
                if (_board.IsFree(n)) { MoveUnit(u, n, eventType); return; }
            }
            var free = _board.NearestFree(target.Pos);
            if (free != null) MoveUnit(u, free.Value, eventType);
        }

        public void Emit(CombatEvent e)
        {
            e.Tick = Tick;
            _events.Add(e);
        }

        private void Kill(CombatUnit victim, CombatUnit? killer)
        {
            victim.Alive = false;
            victim.Hp = 0;
            _board.Set(victim.Pos, null);
            victim.Statuses.Clear();
            victim.Shields.Clear();
            Emit(new CombatEvent { Type = "death", Src = killer?.Id, Dst = victim.Id });
            AbilityRegistry.Get(victim.Def.Ability.Id).OnDeath(this, victim);
            foreach (var t in _effects) t.Behavior.OnUnitDied(this, t, victim, killer);
        }

        // ================= Queries (always in ID order) =================

        // Each returns a list of its own, so units may fall or join while the caller goes through it.

        /// <summary>The enemies a unit can aim at.</summary>
        public List<CombatUnit> Enemies(CombatUnit u)
        {
            var list = EnemiesOfTeam(u.Team);
            list.RemoveAll(e => e.Has(StatusKind.Untargetable));
            return list;
        }
        public List<CombatUnit> Allies(CombatUnit u) => EnemiesOfTeam(1 - u.Team);
        public List<CombatUnit> EnemiesOfTeam(int team)
        {
            var list = new List<CombatUnit>();
            foreach (var x in _units) if (x.Alive && x.Team != team) list.Add(x);
            return list;
        }

        /// <summary>Living units of <paramref name="team"/> within <paramref name="radius"/> hexes of <paramref name="center"/>.</summary>
        public List<CombatUnit> UnitsNear(Hex center, int radius, int team)
        {
            var list = new List<CombatUnit>();
            foreach (var x in _units) if (x.Alive && x.Team == team && Hex.Distance(x.Pos, center) <= radius) list.Add(x);
            return list;
        }

        /// <summary>Living enemies on the line from <paramref name="u"/> through a hex and on behind it.</summary>
        public List<CombatUnit> EnemiesInLine(CombatUnit u, Hex through)
        {
            // Hex centres in thousandths of a hex, with rows 866 apart.
            long X(Hex h) => h.Col * 1000 + (h.Row & 1) * 500 - (u.Pos.Col * 1000 + (u.Pos.Row & 1) * 500);
            long Y(Hex h) => (h.Row - u.Pos.Row) * 866;
            long dx = X(through), dy = Y(through);
            var list = new List<CombatUnit>();
            foreach (var x in Enemies(u))
            {
                long ex = X(x.Pos), ey = Y(x.Pos);
                long cross = ex * dy - ey * dx;
                bool ahead = ex * dx + ey * dy > 0;
                // At most 0.55 hexes to the side of the line. Squares: distance to the line is cross / length.
                if (ahead && cross / 1000 * (cross / 1000) <= (dx * dx + dy * dy) * 3025 / 10000) list.Add(x);
            }
            return list;
        }

        public CombatUnit? NearestEnemy(CombatUnit u) => ClosestTo(u.Pos, Enemies(u));
        public CombatUnit? FarthestEnemy(CombatUnit u) =>
            Enemies(u).OrderByDescending(e => Hex.Distance(u.Pos, e.Pos)).ThenBy(e => e.Id).FirstOrDefault();

        public static CombatUnit? ClosestTo(Hex pos, IEnumerable<CombatUnit> candidates) =>
            candidates.OrderBy(e => Hex.Distance(pos, e.Pos)).ThenBy(e => e.Id).FirstOrDefault();

        private static string KindName(DamageKind k) => k switch
        {
            DamageKind.Physical => "physical",
            DamageKind.Magic => "magic",
            _ => "true",
        };
    }
}
