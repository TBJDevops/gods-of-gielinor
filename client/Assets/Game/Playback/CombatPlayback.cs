using System;
using System.Collections.Generic;
using Pantheon.Client.Audio;
using Pantheon.Client.Board;
using Pantheon.Client.Effects;
using Pantheon.Client.Osrs;
using Pantheon.Client.State;
using Pantheon.Client.Units;
using Pantheon.Sim.Data;
using UnityEngine;

namespace Pantheon.Client.Playback
{
    /// <summary>
    /// Plays a combat event log from the server at 20 ticks per second. It never simulates: every move, hit and death
    /// comes from the log. The view is turned 180° when the player was team 1, so their units are always nearest.
    /// </summary>
    public sealed class CombatPlayback : MonoBehaviour
    {
        public const float TicksPerSecond = 20f;

        /// <summary>Called once at combat_end with: winner team (or -1 for a draw), and your team.</summary>
        public Action<int, int> OnFinished;

        /// <summary>The fight has gone on for so long that in 5 seconds everyone starts to take damage.</summary>
        public Action OnSuddenDeath;

        /// <summary>Something of the story happened that is worth words: its kind, a count, and the unit it is about (or null).</summary>
        public Action<string, int, UnitView> OnStory;

        public bool Playing { get; private set; }

        /// <summary>Seconds of the fight shown so far.</summary>
        public float Seconds => _time;

        /// <summary>The boss in this fight, or null.</summary>
        public string Boss { get; private set; }

        /// <summary>What each unit has done so far in this fight.</summary>
        public UI.FightCount Count { get; private set; } = new UI.FightCount();

        private GameData _data;
        private Transform _root, _fx;
        private readonly List<Dictionary<string, object>> _events = new List<Dictionary<string, object>>();
        private readonly Dictionary<int, UnitView> _units = new Dictionary<int, UnitView>();
        private readonly List<FloatingText> _texts = new List<FloatingText>();
        private int _next;
        private float _time, _auraTimer;
        /// <summary>Missiles waiting for their archer's wind-up.</summary>
        private readonly List<(float wait, Action act)> _later = new List<(float, Action)>();
        private int _yourTeam;
        private bool _monsters;
        private List<object> _report = new List<object>();

        private sealed class FloatingText
        {
            public GameObject Go;
            public float Age, Life, Rise;
        }

        public void Init(GameData data)
        {
            _data = data;
            _root = new GameObject("CombatUnits").transform;
            _root.SetParent(transform, false);
            _fx = new GameObject("Effects").transform;
            _fx.SetParent(transform, false);
        }

        public void Play(Dictionary<string, object> combat)
        {
            Clear();
            _yourTeam = J.Int(combat, "your_team");
            _root.localRotation = Quaternion.Euler(0, _yourTeam == 1 ? 180f : 0f, 0);
            foreach (var o in J.Arr(combat, "events"))
            {
                var e = (Dictionary<string, object>)o;
                _events.Add(e);
                if (J.Type(e) == "spawn" && UnitModels.IsBoss(J.Str(e, "unit"))) Boss = J.Str(e, "unit");
            }
            _monsters = J.Bool(combat, "pve");
            Count = new UI.FightCount { YourTeam = _yourTeam, Round = J.Str(combat, "round") ?? "" };
            _report = J.Arr(combat, "report");
            Playing = true;
            float late = J.Int(combat, "elapsed_ms") / 1000f;
            if (late > 0.5f) Skip(late);
        }

        /// <summary>Winds forward to where a fight that began earlier is now.</summary>
        private void Skip(float seconds)
        {
            Juice.Quiet = true;
            try
            {
                _time = seconds;
                while (_next < _events.Count && J.Int(_events[_next], "t") <= _time * TicksPerSecond) Apply(_events[_next++]);
                while (_later.Count > 0) { var l = _later[0]; _later.RemoveAt(0); l.act(); }
            }
            finally { Juice.Quiet = false; }
            foreach (var t in _texts) if (t.Go != null) Destroy(t.Go);
            _texts.Clear();
            foreach (var u in _units.Values) if (u != null && !u.Dead) u.transform.localPosition = u.Target;
        }

        public void Clear()
        {
            foreach (var u in _units.Values) if (u != null) Destroy(u.gameObject);
            _units.Clear();
            foreach (var t in _texts) if (t.Go != null) Destroy(t.Go);
            _texts.Clear();
            for (int i = _fx.childCount - 1; i >= 0; i--) Destroy(_fx.GetChild(i).gameObject);
            _events.Clear();
            _next = 0;
            _time = 0;
            _later.Clear();
            _popped.Clear();
            Boss = null;
            Playing = false;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (Playing)
            {
                float before = _time * TicksPerSecond;
                _time += dt;
                float tick = _time * TicksPerSecond;
                const int warn = Sim.Combat.CombatRules.SuddenDeathTick - 5 * Sim.Combat.CombatRules.TicksPerSecond;
                if (before < warn && tick >= warn) OnSuddenDeath?.Invoke();
                while (_next < _events.Count && J.Int(_events[_next], "t") <= tick) Apply(_events[_next++]);
            }
            foreach (var u in _units.Values) if (u != null && !u.Dead) u.Animate(dt);
            for (int i = 0; i < _later.Count; i++)
            {
                var l = _later[i];
                l.wait -= dt;
                _later[i] = l;
                if (l.wait <= 0) { _later.RemoveAt(i--); l.act(); }
            }
            _auraTimer -= dt;
            if (_auraTimer <= 0)
            {
                _auraTimer = 0.18f;
                foreach (var u in _units.Values)
                    if (u != null && !u.Dead && u.Auras.Count > 0) Juice.Motes(u.transform.position, Mathf.Max(0.35f, u.Wide * 0.3f), u.Glow, 1, 0.11f);
            }
            for (int i = _texts.Count - 1; i >= 0; i--)
            {
                var t = _texts[i];
                t.Age += dt;
                if (t.Go == null || t.Age > t.Life)
                {
                    if (t.Go != null) Destroy(t.Go);
                    _texts.RemoveAt(i);
                    continue;
                }
                t.Go.transform.position += Vector3.up * (dt * t.Rise);
            }
        }

        private UnitView Unit(Dictionary<string, object> e, string key)
        {
            int id = J.Int(e, key, -1);
            return id >= 0 && _units.TryGetValue(id, out var u) ? u : null;
        }

        private void Apply(Dictionary<string, object> e)
        {
            Count.Add(e);
            switch (J.Type(e))
            {
                case "spawn":
                {
                    int id = J.Int(e, "src");
                    var view = UnitModels.Create(_data, J.Str(e, "unit"), J.Int(e, "star", 1), _root);
                    view.CombatId = id;
                    view.Team = J.Int(e, "team");
                    view.MaxHp = view.Hp = Mathf.Max(1, J.Int(e, "amount", 1));
                    view.transform.localPosition = view.Target = HexLayout.BoardToWorld(J.Int(e, "col"), J.Int(e, "row"));
                    // Face the enemy side.
                    view.transform.localRotation = Quaternion.Euler(0, view.Team == 0 ? 0 : 180f, 0);
                    view.SetTeamColor(view.Team == _yourTeam);
                    view.SetBarVisible(true);
                    var items = new List<string>();
                    J.Ids(e, "items", items);
                    view.SetItems(items);
                    view.MakePickable();
                    _units[id] = view;
                    if (J.Str(e, "kind") is string joins)
                    {
                        // During the fight: a shade rises from the fallen, a summon appears beside its maker.
                        bool shade = joins == "shade";
                        if (shade) view.Shade(new Color(0.22f, 0.1f, 0.38f, 0.6f));
                        OsrsFx.At(shade ? "shadow" : "puff", _fx, view.transform.position, 1.15f);
                        Juice.Shockwave(view.transform.position, shade ? new Color(0.6f, 0.35f, 1f, 0.8f) : new Color(1f, 0.9f, 0.7f, 0.6f), 1.2f);
                        if (Unit(e, "dst") is UnitView maker && maker.Team == view.Team) view.transform.localRotation = maker.transform.localRotation;
                    }
                    // Monsters arrive in a puff of smoke, the boss with a thud.
                    else if (_monsters && view.Team != _yourTeam)
                    {
                        OsrsFx.At(UnitModels.IsHuge(view.UnitId) ? "puff_huge" : "puff", _fx, view.transform.position, UnitModels.IsHuge(view.UnitId) ? 1.3f : 1f);
                        if (UnitModels.IsHuge(view.UnitId)) Thud(view, 1.4f);
                    }
                    break;
                }
                case "move":
                case "dash":
                case "leap":
                {
                    var u = Unit(e, "src");
                    if (u == null) break;
                    u.Target = HexLayout.BoardToWorld(J.Int(e, "col"), J.Int(e, "row"));
                    u.FaceToward(u.transform.parent.TransformPoint(u.Target));
                    if (J.Type(e) == "leap") u.Leap();
                    break;
                }
                case "push":
                {
                    var u = Unit(e, "src");
                    if (u == null) break;
                    u.Push(HexLayout.BoardToWorld(J.Int(e, "col"), J.Int(e, "row")));
                    Juice.Puff(u.transform.position, 0.45f, Dust, 5);
                    break;
                }
                case "teleport":
                {
                    var u = Unit(e, "src");
                    if (u == null) break;
                    for (int i = 0; i < 2; i++)
                    {
                        // A puff where it was, and one where it is now.
                        OsrsFx.At("puff", _fx, u.transform.position, 1.2f);
                        Juice.Shockwave(u.transform.position, new Color(0.6f, 0.35f, 1f, 0.8f), 1.2f);
                        if (i == 0) u.Teleport(HexLayout.BoardToWorld(J.Int(e, "col"), J.Int(e, "row")));
                    }
                    break;
                }
                case "attack":
                {
                    var u = Unit(e, "src");
                    var target = Unit(e, "dst");
                    if (u == null || target == null) break;
                    const float tick = 1f / 20f;
                    int style = _data.HasUnit(u.UnitId) ? _data.Unit(u.UnitId).Stats.Windup : 5;
                    float windup = J.Int(e, "windup", style) * tick, travel = Mathf.Max(0.1f, J.Int(e, "travel", 6) * tick);
                    u.PlayAttack(target.transform.position, windup);
                    var shot = UnitModels.Projectile(_data, u.UnitId);
                    var loud = UnitSounds.Attack(_data, u.UnitId, shot);
                    if (shot == null) { _later.Add((windup, () => { if (u != null && !u.Dead) Sound.Fight(loud, u.transform.position.x, 0.7f); })); break; }
                    bool breath = shot.StartsWith("dragon_");
                    _later.Add((windup, () =>
                    {
                        if (u == null || target == null || u.Dead) return;
                        Sound.Fight(loud, u.transform.position.x, 0.7f);
                        if (UnitSounds.Landing(shot) is string lands) _later.Add((travel, () => Sound.Fight(lands, target != null ? target.transform.position.x : 0, 0.4f)));
                        var from = Chest(u) + (target.transform.position - u.transform.position).normalized * (u.Wide * 0.35f);
                        OsrsFx.Fly(shot, _fx, from, target.transform, travel, shot == "arrow" ? 0.4f : 0.1f, breath ? 1.5f : 1.1f, UnitModels.Impact(shot), UnitModels.Glow(shot));
                        if (breath) { Juice.Burst(from, UnitModels.Glow(shot), 16, 4f, 0.24f); CameraRig.Shake(0.08f); }
                    }));
                    break;
                }
                case "cast":
                {
                    var u = Unit(e, "src");
                    if (u == null) break;
                    u.PlayCast();
                    var fx = UnitModels.FxFor(J.Str(e, "ability"));
                    Sound.Fight(fx.Slam > 0 ? "slam" : UnitSounds.Cast(_data, u.UnitId, fx.Projectile), u.transform.position.x);
                    if (fx.Caster != null) OsrsFx.At(fx.Caster, _fx, u.transform.position, 1.15f);
                    Juice.Shockwave(u.transform.position, new Color(u.Glow.r, u.Glow.g, u.Glow.b, 0.8f), fx.Slam > 0 ? fx.Slam : Mathf.Max(0.9f, u.Wide * 0.6f));
                    if (fx.Slam > 0) { Juice.Puff(u.transform.position, fx.Slam * 0.5f, Dust, 9); CameraRig.Shake(0.14f); }
                    else Juice.Motes(u.transform.position, 0.45f, u.Glow, 7);
                    Float(u, UI.Explain.NameOf(_data, J.Str(e, "ability"), _data.HasUnit(u.UnitId) ? _data.Unit(u.UnitId) : null), Color.yellow, 0.044f);
                    break;
                }
                case "damage":
                {
                    var u = Unit(e, "dst");
                    if (u == null) break;
                    // "amount" is the whole hit; a shield takes its part first, and only the rest costs health.
                    int amount = J.Int(e, "amount"), shielded = J.Int(e, "shielded"), lost = Mathf.Max(0, amount - shielded);
                    u.Hp = Mathf.Max(0, u.Hp - lost);
                    u.Shield = Mathf.Max(0, u.Shield - shielded);
                    if (amount > 0) u.PlayHit(lost * 2f / Mathf.Max(1, u.MaxHp));
                    bool crit = J.Bool(e, "crit");
                    // Red: health lost. Blue: what a shield stopped, or 0 for a miss.
                    Hitsplat(u, lost > 0 ? "damage" : "block", lost > 0 ? lost : shielded, crit ? 1.35f : 1f);
                    Impact(Unit(e, "src"), u, J.Str(e, "kind"), amount, crit);
                    if (amount > 0) AbilityHit(e, u);
                    break;
                }
                case "heal":
                {
                    var u = Unit(e, "dst");
                    if (u == null) break;
                    int amount = J.Int(e, "amount");
                    u.Hp = Mathf.Min(u.MaxHp, u.Hp + amount);
                    if (amount > 0) Hitsplat(u, "heal", amount, 1f);
                    if (amount > 0) Juice.Motes(u.transform.position, 0.4f, new Color(0.35f, 1f, 0.45f), 3);
                    AbilityHit(e, u);
                    break;
                }
                case "shield":
                {
                    var u = Unit(e, "dst");
                    if (u != null) u.Shield += J.Int(e, "amount");
                    break;
                }
                case "shield_end":
                {
                    var u = Unit(e, "dst");
                    if (u == null) break;
                    bool had = u.Shield > 0;
                    u.Shield = Mathf.Max(0, u.Shield - J.Int(e, "amount"));
                    if (had && u.Shield == 0) Sound.Fight("shield_break", u.transform.position.x, 0.5f);
                    if (had && u.Shield == 0) Juice.Burst(Chest(u), new Color(0.6f, 0.8f, 1f), 14, 3.4f);
                    break;
                }
                case "status_add":
                {
                    var u = Unit(e, "dst");
                    var s = J.Str(e, "status");
                    if (u != null && s != null && UnitModels.HasAura(s)) u.Auras.Add(s);
                    if (u != null && s == "venom") { u.Shade(Venom); Juice.Burst(Chest(u), Venom, 10, 2.4f); }
                    else if (u != null && s == "untargetable") { u.Shade(new Color(0.75f, 0.9f, 1f, 0.6f)); Juice.Shockwave(u.transform.position, new Color(0.6f, 0.85f, 1f, 0.8f), 1.3f); }
                    if (u != null && s == "stun") Sound.Fight("stun", u.transform.position.x, 0.5f);
                    if (u != null && s == "stun") OsrsFx.At("stunned", _fx, u.transform.position + Vector3.up * (u.Height - 0.75f), 0.8f, 1f);
                    else if (u != null && s == "fire_shield_down") { Juice.Burst(Chest(u), Flame, 26, 4.5f, 0.2f); Juice.Shockwave(u.transform.position, Flame, 2f); Float(u, "shield down", Color.yellow, 0.044f); }
                    else if (u != null && (s == "root" || s == "silence")) Float(u, s, Color.yellow, 0.044f);
                    break;
                }
                case "status_remove":
                {
                    var u = Unit(e, "dst");
                    var s = J.Str(e, "status") ?? "";
                    if (u != null) u.Auras.Remove(s);
                    if (u != null && (s == "venom" || s == "untargetable")) u.Shade(Color.clear);
                    break;
                }
                case "trait_proc":
                {
                    var u = Unit(e, "src") ?? Unit(e, "dst");
                    if (u != null && J.Str(e, "kind") == "gold") Coin(u, J.Int(e, "amount", 1));
                    else if (u != null) Float(u, UI.Explain.NameOf(_data, J.Str(e, "trait")), new Color(0.4f, 1f, 1f), 0.036f);
                    break;
                }
                case "hazard": Hazard(e); break;
                case "item_proc":
                {
                    // The item jumps out of its holder, and a spark goes to the one it is for.
                    var u = Unit(e, "src");
                    if (u == null) break;
                    Pop(u, J.Str(e, "ability"));
                    if (Unit(e, "dst") is UnitView on && on != u) Juice.Burst(Chest(on), UI.Ui.Gold, 8, 2.6f, 0.14f);
                    break;
                }
                case "mana":
                {
                    var u = Unit(e, "dst");
                    if (u != null && J.Int(e, "amount") > 0) Juice.Motes(u.transform.position, 0.4f, new Color(0.35f, 0.65f, 1f), 3);
                    break;
                }
                case "death":
                {
                    var u = Unit(e, "dst");
                    if (u == null) break;
                    Sound.Fight(UnitModels.Vanishes(u.UnitId) ? "teleport" : UnitSounds.Death(_data, u.UnitId), u.transform.position.x, 0.75f);
                    if (UnitModels.Vanishes(u.UnitId))
                    {
                        OsrsFx.At("abyssal_teleport", _fx, u.transform.position, 1.3f);
                        Juice.Shockwave(u.transform.position, new Color(0.6f, 0.35f, 1f, 0.8f), 1.6f);
                        Juice.Burst(Chest(u), new Color(0.6f, 0.35f, 1f), 16, 3.2f);
                        u.Vanish();
                        break;
                    }
                    u.Die();
                    Juice.Motes(u.transform.position, Mathf.Max(0.3f, u.Wide * 0.3f), u.Glow, 9, 0.15f);
                    if (UnitModels.IsHuge(u.UnitId)) { OsrsFx.At("puff_huge", _fx, u.transform.position, 1.4f); Thud(u, 1.6f); }
                    else Juice.Puff(u.transform.position, Mathf.Clamp(u.Wide * 0.5f, 0.45f, 1.2f), Dust, 7);
                    break;
                }
                case "combat_end":
                    Playing = false;
                    Count.Read(_report);
                    foreach (var u in _units.Values)
                        if (u != null && !u.Dead && u.Team == J.Int(e, "winner", -1))
                        {
                            u.PlayVictory();
                            if (u.Team == _yourTeam) OsrsFx.At("level_up", _fx, u.transform.position);
                        }
                    OnFinished?.Invoke(J.Int(e, "winner", -1), _yourTeam);
                    break;
            }
        }

        // ---------------- what the story does (docs/12-campaign.md) ----------------

        private static readonly Color Flame = new Color(1f, 0.42f, 0.12f), Frost = new Color(0.5f, 0.82f, 1f), Gloom = new Color(0.6f, 0.35f, 1f), Sea = new Color(0.45f, 0.7f, 0.85f, 0.6f);

        private Vector3 Cell(int col, int row) => _root.TransformPoint(HexLayout.BoardToWorld(col, row));

        private void Hazard(Dictionary<string, object> e)
        {
            var kind = J.Str(e, "kind") ?? "";
            int count = J.Int(e, "count");
            UnitView by = Unit(e, "src"), on = Unit(e, "dst");
            switch (kind)
            {
                case "dragonfire":
                {
                    int row = J.Int(e, "row");
                    if (by != null) by.PlayCast();
                    CameraRig.Shake(0.2f);
                    for (int c = 0; c < HexLayout.Cols; c++)
                    {
                        var at = Cell(c, row);
                        _later.Add((0.05f * c, () =>
                        {
                            OsrsFx.At("fire_blast", _fx, at, 1.5f);
                            Juice.Burst(at + Vector3.up * 0.4f, Flame, 14, 3.4f, 0.24f);
                            Juice.Motes(at, 0.5f, Flame, 5, 0.16f);
                        }));
                    }
                    break;
                }
                case "dragonfire_blocked":
                    if (on == null) break;
                    OsrsFx.At("camp_blocked", _fx, on.transform.position, 1.2f);
                    Juice.Shockwave(on.transform.position, Frost, 1.2f);
                    break;
                case "ice":
                {
                    var at = Cell(J.Int(e, "col"), J.Int(e, "row"));
                    BoardView.Tile(_fx, at + Vector3.up * 0.02f, HexLayout.Tile, 6, new Color32(190, 235, 255, 255), 150);
                    Juice.Burst(at + Vector3.up * 0.2f, Frost, 6, 2f, 0.14f);
                    break;
                }
                case "smoke":
                    for (int i = 0; i < 10 + 4 * count; i++)
                        Juice.Puff(new Vector3(UnityEngine.Random.Range(-5f, 5f), 0.3f, UnityEngine.Random.Range(-6f, 6f)), 1.1f, new Color(0.3f, 0.3f, 0.28f, 0.5f), 4);
                    break;
                case "wave":
                    CameraRig.Shake(0.22f);
                    for (int c = 0; c < HexLayout.Cols; c++)
                    {
                        int col = count > 0 ? c : HexLayout.Cols - 1 - c;
                        _later.Add((0.06f * c, () => { for (int r = 0; r < HexLayout.Rows; r++) { if (r % 3 == 1) OsrsFx.At("camp_wave", _fx, Cell(col, r), 1.2f); Juice.Puff(Cell(col, r), 0.5f, Sea, 4); } }));
                    }
                    break;
                case "shadow":
                    if (on == null) break;
                    OsrsFx.At("camp_shadow_hit", _fx, on.transform.position, 1.6f);
                    Juice.Shockwave(on.transform.position, Gloom, 1.8f);
                    Juice.Burst(Chest(on), Gloom, 20, 4f);
                    CameraRig.Shake(0.12f);
                    break;
                case "flees":
                    if (by == null) break;
                    OsrsFx.At("abyssal_teleport", _fx, by.transform.position, 1.4f);
                    Juice.Shockwave(by.transform.position, Gloom, 2f);
                    by.Vanish();
                    break;
                case "protect_failed":
                    if (on == null) break;
                    Juice.Shockwave(on.transform.position, new Color(1f, 0.2f, 0.1f), 2.4f, 0.8f);
                    CameraRig.Shake(0.2f);
                    break;
                default:
                    if (by == null || !kind.StartsWith("phase_")) break;
                    var c2 = kind == "phase_smoke" ? new Color(0.7f, 0.7f, 0.65f) : kind == "phase_blood" ? new Color(1f, 0.12f, 0.1f) : kind == "phase_ice" ? Frost : Gloom;
                    by.PlayCast();
                    OsrsFx.At(kind == "phase_zaros" ? "camp_nex_wrath" : "camp_nex_" + kind.Substring(6), _fx, by.transform.position, 1.6f);
                    Juice.Shockwave(by.transform.position, c2, 4.5f, 0.9f);
                    Juice.Burst(Chest(by), c2, 40, 6f, 0.22f);
                    Juice.Motes(by.transform.position, 1.2f, c2, 18, 0.2f);
                    CameraRig.Shake(0.25f);
                    break;
            }
            OnStory?.Invoke(kind, count, on ?? by);
        }

        private static readonly Color Venom = new Color(0.2f, 0.75f, 0.25f, 0.4f);
        private readonly Dictionary<int, float> _popped = new Dictionary<int, float>();

        /// <summary>An item's picture over its holder for a moment. Not more than one at a time per unit.</summary>
        private void Pop(UnitView u, string item)
        {
            if (item == null || _popped.TryGetValue(u.CombatId, out var last) && _time - last < 0.9f) return;
            _popped[u.CombatId] = _time;
            Juice.Motes(u.transform.position, 0.4f, UI.Ui.Gold, 4);
            var go = new GameObject("Item");
            go.transform.SetParent(transform, false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = UnitView.ItemSprite(item);
            r.sortingOrder = 12;
            go.transform.localScale = Vector3.one * 0.62f;
            go.transform.position = u.transform.position + Vector3.up * (u.Height + 0.75f);
            var cam = Camera.main;
            if (cam != null) go.transform.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
            _texts.Add(new FloatingText { Go = go, Life = 0.9f, Rise = 0.7f });
        }

        private static readonly Color Dust = new Color(0.72f, 0.64f, 0.52f, 0.55f);

        private static void Thud(UnitView u, float size)
        {
            Juice.Puff(u.transform.position, size, Dust, 14);
            Juice.Shockwave(u.transform.position, new Color(1f, 0.55f, 0.25f, 0.8f), size * 2.2f, 0.7f);
            CameraRig.Shake(0.28f);
        }

        /// <summary>Sparks where a hit lands; heavy ones open a ring and nudge the view.</summary>
        private void Impact(UnitView by, UnitView on, string kind, int amount, bool crit)
        {
            if (amount <= 0) { Juice.Burst(Chest(on), new Color(0.6f, 0.8f, 1f), 4, 2.4f, 0.12f); return; }
            bool magic = kind != "physical";
            var at = Chest(on);
            if (by != null && by != on) at = Vector3.Lerp(at, Chest(by), Mathf.Min(0.35f, on.Wide * 0.25f / Mathf.Max(0.5f, Vector3.Distance(at, Chest(by)))));
            var c = magic && by != null ? by.Glow : magic ? new Color(0.5f, 0.75f, 1f) : new Color(1f, 0.85f, 0.55f);
            Juice.Burst(at, c, crit ? 14 : magic ? 7 : 4, crit ? 4.6f : 2.8f, crit ? 0.2f : 0.14f);
            bool heavy = amount * 4 > on.MaxHp;
            if (by != null && kind == "physical" && _data.HasUnit(by.UnitId) && _data.Unit(by.UnitId).Stats.Windup >= 8)
            {
                // Giants and great weapons: the ground feels it.
                Juice.Puff(on.transform.position, 0.6f, Dust, 6);
                CameraRig.Shake(0.05f);
            }
            if (crit || heavy) Juice.Shockwave(on.transform.position, new Color(c.r, c.g, c.b, 0.6f), 0.9f, 0.3f);
            if (heavy || (by != null && UnitModels.IsHuge(by.UnitId))) CameraRig.Shake(0.09f);
        }

        private void Float(UnitView u, string text, Color c, float size)
        {
            var go = Shadowed(text, c, size);
            go.transform.position = u.transform.position + new Vector3(UnityEngine.Random.Range(-0.2f, 0.2f), u.Height + 0.55f, 0);
            _texts.Add(new FloatingText { Go = go, Life = 1.1f, Rise = 0.5f });
        }

        /// <summary>Text facing the camera with the interface's black drop shadow.</summary>
        private GameObject Shadowed(string text, Color c, float size)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(transform, false);
            var back = Look.Text(go.transform, text, Color.black, size);
            back.transform.localPosition = new Vector3(size * 1.1f, -size * 1.1f, 0.01f);
            back.GetComponent<MeshRenderer>().sortingOrder = 11;
            Look.Text(go.transform, text, c, size).GetComponent<MeshRenderer>().sortingOrder = 12;
            var cam = Camera.main;
            if (cam != null) go.transform.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
            return go;
        }

        /// <summary>OSRS hitsplat: a splash with the number on it.</summary>
        private void Hitsplat(UnitView u, string kind, int amount, float scale)
        {
            scale *= 0.74f; // in a crowd the fighters must stay visible behind them
            var go = Shadowed(amount.ToString(), Color.white, 0.046f * scale);
            var splat = SplatSprite(kind);
            if (splat != null)
            {
                var r = new GameObject("Splat").AddComponent<SpriteRenderer>();
                r.transform.SetParent(go.transform, false);
                r.transform.localScale = Vector3.one * (0.72f * scale);
                r.sprite = splat;
                r.sortingOrder = 10;
            }
            // As in OSRS: the first splat in the middle, the next ones above and to the sides, so numbers stay readable.
            var spot = SplatSpots[u.Splats++ % SplatSpots.Length];
            go.transform.position = u.transform.position + Vector3.up * (u.Height * 0.5f) + go.transform.rotation * new Vector3(spot.x, spot.y, -Mathf.Max(0.5f, u.Wide * 0.6f));
            _texts.Add(new FloatingText { Go = go, Life = 0.6f, Rise = 0.25f });
        }

        /// <summary>A coin hops out of the one who earned it.</summary>
        private void Coin(UnitView u, int amount)
        {
            var go = Shadowed("+" + amount, UI.Ui.Gold, 0.05f);
            var t = UI.Glyphs.Icon("coin", UI.Ui.Gold);
            if (!Splats.TryGetValue("coin", out var coin)) Splats["coin"] = coin = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), t.width);
            var r = new GameObject("Coin").AddComponent<SpriteRenderer>();
            r.transform.SetParent(go.transform, false);
            r.transform.localPosition = new Vector3(-0.42f, 0, 0);
            r.transform.localScale = Vector3.one * 0.42f;
            r.sprite = coin;
            r.sortingOrder = 12;
            go.transform.position = u.transform.position + Vector3.up * (u.Height + 0.5f);
            _texts.Add(new FloatingText { Go = go, Life = 1.3f, Rise = 0.7f });
            Juice.Burst(Chest(u), UI.Ui.Gold, 8, 2.6f);
        }

        private static readonly Vector2[] SplatSpots = { new Vector2(0, 0), new Vector2(0, 0.4f), new Vector2(-0.36f, 0.2f), new Vector2(0.36f, 0.2f) };

        private static readonly Dictionary<string, Sprite> Splats = new Dictionary<string, Sprite>();

        private static Sprite SplatSprite(string kind)
        {
            if (Splats.TryGetValue(kind, out var s)) return s;
            var t = OsrsFiles.Crisp("ui.hit." + kind);
            return Splats[kind] = t == null ? null : Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), t.width);
        }

        private static Vector3 Chest(UnitView u) => u.transform.position + Vector3.up * (u.Height * 0.6f);

        /// <summary>The graphic of the ability that caused a damage or heal event, on the unit it reached.</summary>
        private void AbilityHit(Dictionary<string, object> e, UnitView hit)
        {
            var fx = UnitModels.FxFor(J.Str(e, "ability"));
            var caster = Unit(e, "src");
            if (fx.Projectile != null && caster != null && caster != hit) OsrsFx.Fly(fx.Projectile, _fx, Chest(caster), hit.transform, 0.3f, 0.3f, 1.3f, fx.Hit, UnitModels.Glow(fx.Projectile));
            else if (fx.Hit != null) OsrsFx.At(fx.Hit, _fx, hit.transform.position, 1.15f);
        }

    }
}
