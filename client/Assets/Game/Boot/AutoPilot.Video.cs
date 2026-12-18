using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.Board;
using Pantheon.Client.State;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client
{
    /// <summary>
    /// -autoplay-video DIR [-autoplay-name NAME] [-autoplay-patron GOD] [-autoplay-board BOARD]: a whole game filmed with its sound for
    /// a gameplay video (tools/press/gameplay.py cuts it). It plays the way the autopilot does, but by hand: a pointer goes to every
    /// card, button and unit first, units are carried across the board, and now and then it looks at a card or another board.
    /// </summary>
    public sealed partial class AutoPilot
    {
        public static bool Films => Requested && Arg("-autoplay-video") != null;
        /// <summary>-autoplay-seed: the same game again. With the same choices it plays out the same, so a fast trial run finds a good one to film.</summary>
        public static ulong? Seed => Requested && ulong.TryParse(Arg("-autoplay-seed"), out var s) ? s : (ulong?)null;
        private float _fast = 1f;

        private Hand _hand;
        private Recorder _rec;
        private int _looks;

        private VisualElement UiRoot => FindFirstObjectByType<UIDocument>().rootVisualElement;

        private void Mark(string text) => _rec?.Mark(text);

        /// <summary>The player's own chances (pauses, hand wobble): seeded by -autoplay-seed, so a rehearsal and its film play alike.</summary>
        internal static System.Random Dice = new System.Random();
        internal static float Roll(float from, float to) => from + (float)Dice.NextDouble() * (to - from);
        private static float Beat(float from, float to) => Roll(from, to);

        /// <summary>The menu, a moment of looking, a click on Play.</summary>
        private IEnumerator VideoStart()
        {
            if (Seed is ulong seed) Dice = new System.Random((int)(seed % int.MaxValue));
            _rec = Recorder.Begin(gameObject, Arg("-autoplay-video"), Has("-autoplay-dry")); // -autoplay-dry: the same game, timed the same, nothing saved
            _hand = new Hand(UiRoot, new Vector2(1300, 760));
            Mark("menu");
            yield return new WaitForSeconds(5.5f); // room for the title over the menu
            var play = Find("Play");
            if (play != null) yield return _hand.MoveTo(play, 0.8f);
            yield return new WaitForSeconds(0.5f);
            yield return _hand.Press(true);
            yield return _hand.Press(false);
            Mark("play");
        }

        /// <summary>A text on the screen, and the button it is on.</summary>
        private VisualElement Find(string text, VisualElement within = null)
        {
            VisualElement best = null;
            (within ?? UiRoot).Query<TextElement>().ForEach(t =>
            {
                if (best != null || t.text == null || t.resolvedStyle.display == DisplayStyle.None || t.worldBound.width < 1) return;
                if (!string.Equals(t.text.Trim(), text, StringComparison.OrdinalIgnoreCase)) return;
                VisualElement e = t;
                while (e != null && !(e is Button)) e = e.parent;
                best = e ?? t;
            });
            return best;
        }

        private string NameOf(string id)
        {
            var data = _client.Data;
            if (data.HasUnit(id)) return data.Unit(id).Name;
            if (data.Champions.Find(c => c.Id == id) is ChampionDef c) return c.Name;
            if (data.God(id) is GodDef g) return g.Name;
            if (UI.Explain.FindFavor(data, id) is FavorDef f) return f.Name;
            if (UI.Explain.FindItem(data, id) is ItemDef i) return i.Name;
            return id;
        }

        /// <summary>Clicks an element the way a mouse does. If the game hasn't answered in a moment, <paramref name="otherwise"/> does it.</summary>
        private IEnumerator Do(VisualElement target, Func<bool> done, Action otherwise, string what)
        {
            if (target != null)
            {
                yield return _hand.MoveTo(target);
                yield return new WaitForSeconds(Beat(0.08f, 0.22f));
                yield return _hand.Click();
            }
            float until = Time.time + 1.2f;
            while (!done() && Time.time < until) yield return null;
            if (done()) yield break;
            Log($"video: {what} by hand didn't work, done directly");
            otherwise();
        }

        private Vector2 PanelOf(Vector3 local) => _client.Hud.ToPanel(Camera.main.WorldToScreenPoint(_client.Board.transform.TransformPoint(local)));

        private Vector3 BoardUnder(Vector2 panel)
        {
            var board = _client.Board.transform;
            var ray = Camera.main.ScreenPointToRay(_client.Hud.ToScreen(panel));
            return new Plane(board.up, board.position).Raycast(ray, out float d) ? board.InverseTransformPoint(ray.GetPoint(d)) : Vector3.zero;
        }

        /// <summary>Takes a unit by hand and carries it to a place on the board or bench, or onto the shop to sell it.</summary>
        private IEnumerator Carry(int id, Vector3 to, bool sell = false)
        {
            var board = _client.Board;
            var view = board.ViewOf(id);
            if (view == null) yield break;
            yield return _hand.Move(PanelOf(view.transform.localPosition + Vector3.up * 0.5f));
            yield return new WaitForSeconds(Beat(0.05f, 0.15f));
            yield return _hand.Press(true);
            board.PickUp(view);
            var target = sell ? _client.Hud.Shop.Root.worldBound.center : PanelOf(to);
            yield return _hand.Move(target, 0.85f, p => board.Carry(sell ? view.transform.localPosition : BoardUnder(p)));
            yield return new WaitForSeconds(0.06f);
            yield return _hand.Press(false);
            board.PutDown(sell);
        }

        /// <summary>The item in the bag carried to a point of the panel.</summary>
        private IEnumerator CarryItem(int item, Vector2 to)
        {
            var bag = _client.Hud.Bag;
            yield return _hand.Move(bag.TileAt(item));
            yield return new WaitForSeconds(Beat(0.05f, 0.15f));
            yield return _hand.Press(true);
            bag.PickUp(item);
            yield return _hand.Move(to, 0.85f, p => bag.Move(p));
            yield return _hand.Press(false);
            bag.Drop();
        }

        private IEnumerator VideoPatron(List<string> gods)
        {
            Mark("patron_pick");
            yield return new WaitForSeconds(1.4f);
            var want = Arg("-autoplay-patron");
            string pick = gods.Contains(want) ? want : gods[0];
            foreach (var g in gods.Where(g => g != pick).Take(2))
            {
                yield return _hand.MoveTo(Find(NameOf(g)));
                yield return new WaitForSeconds(Beat(0.6f, 1.1f));
            }
            yield return Do(Find("Serve " + NameOf(pick)) ?? Find(NameOf(pick)), () => _client.Phase != SessionPhases.PatronPick, () => _client.Send(new JsonWriter().Obj().Prop("type", MessageTypes.PickPatron).Prop("god", pick)), "patron");
            Mark("patron " + pick);
        }

        /// <summary>An offer: a look at the others, then the one that is taken.</summary>
        private IEnumerator Choose(List<string> offer, string take, Func<bool> done, Action otherwise, string what)
        {
            Mark(what + " " + take);
            yield return new WaitForSeconds(Beat(0.7f, 1.1f));
            foreach (var o in offer.Where(o => o != take).Take(2))
            {
                yield return _hand.MoveTo(Find(NameOf(o)));
                yield return new WaitForSeconds(Beat(0.5f, 0.9f));
            }
            yield return Do(Find("Choose " + NameOf(take)) ?? Find("Take " + NameOf(take)) ?? Find(NameOf(take)), done, otherwise, what);
        }

        /// <summary>Now and then, as players do: a unit's card and one of its traits, a trait of the board, another player's board.</summary>
        private IEnumerator Look(ClientState s)
        {
            var hud = _client.Hud;
            var tip = _client.Ui.Tip;
            if (_looks == 0 && string.CompareOrdinal(s.Round, "2-2") >= 0)
            {
                _looks++;
                var unit = FindObjectsByType<Units.UnitView>(FindObjectsSortMode.None).Where(u => u.OwnedId >= 0 && s.Find(u.OwnedId)?.OnBoard == true)
                    .OrderByDescending(u => u.Star).ThenByDescending(u => _client.Data.HasUnit(u.UnitId) ? _client.Data.Unit(u.UnitId).Cost : 0).FirstOrDefault();
                if (unit == null) yield break;
                Mark("look card");
                yield return _hand.Move(PanelOf(unit.transform.localPosition + Vector3.up * 0.9f));
                yield return new WaitForSeconds(0.3f);
                yield return _hand.Press(true);
                hud.ClickUnit(unit);
                yield return _hand.Press(false);
                yield return new WaitForSeconds(2.2f);
                var trait = _client.Data.Unit(unit.UnitId).AllTraits().FirstOrDefault(_client.Data.HasTrait);
                if (trait != null)
                {
                    var label = Find(_client.Data.Trait(trait).Name, tip.Inner);
                    if (label != null) yield return _hand.MoveTo(label);
                    yield return new WaitForSeconds(0.25f);
                    yield return _hand.Press(true);
                    tip.Deeper(() => UI.TraitCard.Build(_client.Ui, _client.Data.Trait(trait)));
                    yield return _hand.Press(false);
                    yield return new WaitForSeconds(2.6f);
                }
                yield return _hand.Move(PanelOf(new Vector3(0, 0, 1.5f)));
                yield return _hand.Press(true);
                tip.Drop();
                hud.ClickUnit(null);
                yield return _hand.Press(false);
                yield return new WaitForSeconds(0.4f);
            }
            else if (_looks == 1 && string.CompareOrdinal(s.Round, "3-2") >= 0)
            {
                _looks++;
                Mark("look traits");
                var row = hud.TraitsRoot.Query<Button>().ToList().FirstOrDefault(b => b.worldBound.height > 0) ?? (VisualElement)hud.TraitsRoot;
                yield return _hand.MoveTo(row);
                yield return new WaitForSeconds(2.4f);
            }
            else if (_looks == 2 && string.CompareOrdinal(s.Round, "4-2") >= 0)
            {
                _looks++;
                var other = s.Players.Where(p => p.Alive && p.Seat != s.Seat).OrderBy(p => p.Hp).LastOrDefault();
                if (other == null) yield break;
                Mark("look board " + other.Name);
                yield return _hand.MoveTo(Find(other.Name));
                yield return new WaitForSeconds(0.3f);
                yield return _hand.Press(true);
                hud.PinPlayer(other.Seat);
                yield return _hand.Press(false);
                yield return new WaitForSeconds(3.4f);
                var mine = Find(PlayerName);
                if (mine != null) yield return _hand.MoveTo(mine);
                yield return _hand.Press(true);
                hud.PinPlayer(s.Seat);
                hud.Visit(-1);
                yield return _hand.Press(false);
                tip.Drop();
                yield return new WaitForSeconds(0.8f);
            }
        }

        /// <summary>A new state came while the hand was busy: go on with it.</summary>
        private void Next(ClientState s)
        {
            if (_client.State != s && !_busy) StartCoroutine(Step());
        }

        /// <summary>A unit moved by hand; if the game didn't take it, the message does it.</summary>
        private IEnumerator ByHand(ClientState s, IEnumerator move, Action otherwise)
        {
            _busy = true;
            yield return move;
            float until = Time.time + 1.2f;
            while (_client.State == s && Time.time < until) yield return null;
            if (_client.State == s) { Log("video: a carried unit didn't land, placed directly"); otherwise(); }
            _busy = false;
            Next(s);
        }

        /// <summary>Fights: the hand goes aside and fades.</summary>
        private IEnumerator Aside()
        {
            if (_hand == null) yield break;
            yield return new WaitForSeconds(Beat(0.3f, 0.8f));
            yield return _hand.Move(new Vector2(Beat(1380, 1560), Beat(560, 760)), 0.6f);
        }

        private IEnumerator VideoEnd(Dictionary<string, object> over)
        {
            _quitting = true;
            int place = 0;
            if (over != null) foreach (var p in J.Arr(over, "placements"))
            {
                var o = (Dictionary<string, object>)p;
                if (J.Int(o, "seat") == _client.Seat) place = J.Int(o, "placement");
            }
            Mark("game_over " + place);
            Log("video: game over, place " + place);
            yield return new WaitForSeconds(over != null ? 9f : 1f);
            yield return _rec.End();
            Log("video: filmed " + _rec.Frames + " pictures");
            CleanExit.Code = 0;
            Application.Quit(0);
        }

        // ---------------- a filmed player's play: the bots' plan (doc 04), one move at a time, by hand ----------------

        private int _rolls, _moves;
        private string _turn;

        private Sim.Data.UnitDef Def(string id) => _client.Data.HasUnit(id) ? _client.Data.Unit(id) : null;
        private int Stage(ClientState s) => s.Round.Length > 0 ? s.Round[0] - '0' : 1;
        private int InStage(ClientState s) => s.Round.Length > 2 ? s.Round[2] - '0' : 1;

        /// <summary>Gold kept back for interest, as the bots do.</summary>
        private int Reserve(ClientState s) => Stage(s) == 1 || s.Hp < 40 ? 0 : Math.Min(50, 10 * (Stage(s) - 1));

        private bool OnTheme(ClientState s, Sim.Data.UnitDef d)
        {
            if (d == null) return false;
            if (d.Category == Sim.Data.UnitCategory.Follower || d.Category == Sim.Data.UnitCategory.Neutral) return true;
            var god = _client.Data.GodOfUnit(d);
            if (god == null) return false;
            if (god == s.Patron) return true;
            var champ = s.Champion == null ? null : _client.Data.Champions.Find(c => c.Id == s.Champion);
            return champ != null && s.Patron != null && champ.Links.Contains(s.Patron) && champ.OtherLink(s.Patron) == god;
        }

        private int Copies(ClientState s, string id) => s.Units.Where(u => u.UnitId == id && u.Star < 3).Sum(u => u.Star == 1 ? 1 : 3);

        private int Power(ClientState s, OwnedUnitInfo u)
        {
            var d = Def(u.UnitId);
            int cost = d?.Cost ?? 1;
            return (10 + cost * 5) * (u.Star == 1 ? 10 : u.Star == 2 ? 18 : 32) / 10 + (OnTheme(s, d) ? 2 : 0) + u.Items.Count * 3 + (u.Hero || u.Guest ? 1000 : 0);
        }

        private static int Row(Sim.Data.UnitDef d) =>
            d == null ? 0 : d.Classes.Contains("rogue") ? 1 : d.Stats.Range >= 3 ? 3 : d.Stats.Range == 2 ? 2 : 0;

        private IEnumerator Plays(ClientState s, Action<bool> acted)
        {
            if (_turn != s.Round) { _turn = s.Round; _rolls = _moves = 0; }
            var send = new Func<JsonWriter, Action>(w => () => _client.Send(w));
            int bench = s.Units.Count(u => !u.OnBoard);
            bool open = _client.Campaign == null || _client.Campaign.ShopOpen;

            // Level on the bots' curve.
            int[] byStage = { 0, 3, 5, 6, 7, 8, 9 };
            int target = byStage[Math.Min(Stage(s), byStage.Length - 1)] + (InStage(s) >= 4 ? 1 : 0);
            if (s.XpToNext > 0 && s.Gold >= s.XpCost && (s.Level < target && s.Gold - s.XpCost >= Reserve(s) / 2 || s.Gold - s.XpCost >= 50 && Stage(s) >= 3))
            {
                _busy = true; yield return Do(_client.Hud.Shop.XpButton, () => _client.State != s, send(new JsonWriter().Obj().Prop("type", MessageTypes.BuyXp)), "xp"); _busy = false; Next(s);
                acted(true); yield break;
            }

            // Buy: pairs first, then the patron's and the champion's units, keeping interest gold.
            int best = -1, bestScore = -1;
            for (int i = 0; open && i < s.Shop.Count; i++)
            {
                var d = s.Shop[i] == null ? null : Def(s.Shop[i]);
                if (d == null || d.Cost > s.Gold || s.Units.Any(u => u.UnitId == d.Id && u.Star == 3)) continue;
                bool pair = Copies(s, d.Id) > 0;
                if (!pair && s.Gold - d.Cost < Reserve(s)) continue;
                if (!pair && !OnTheme(s, d) && s.Units.Count >= s.BoardSlots + 3) continue;
                if (!pair && bench >= s.BenchSize - 1) continue;
                int score = d.Cost + 4 * Copies(s, d.Id) + (OnTheme(s, d) ? 3 : 0);
                if (score > bestScore) { best = i; bestScore = score; }
            }
            if (best >= 0 && bench < s.BenchSize)
            {
                int slot = best;
                _busy = true; yield return Do(_client.Hud.Shop.CardAt(slot), () => _client.State != s, send(new JsonWriter().Obj().Prop("type", MessageTypes.Buy).Prop("slot", slot)), "buy"); _busy = false; Next(s);
                acted(true); yield break;
            }

            // Roll down when rich or low on health.
            bool roll = s.FreeRerolls > 0 && (s.Level >= 5 || s.Hp < 40) || (s.Hp < 40 ? s.Gold >= s.RerollCost : s.Level >= 7 && s.Gold - s.RerollCost >= Reserve(s));
            if (open && roll && _rolls < 15)
            {
                _rolls++;
                _busy = true; yield return Do(_client.Hud.Shop.RerollButton, () => _client.State != s, send(new JsonWriter().Obj().Prop("type", MessageTypes.Reroll)), "reroll"); _busy = false; Next(s);
                acted(true); yield break;
            }

            // The strongest units fight; tanks in front, ranged at the back.
            var chosen = s.Units.OrderByDescending(u => Power(s, u)).ThenBy(u => u.Id).Take(s.BoardSlots).ToList();
            var taken = new HashSet<(int, int)>();
            foreach (var u in chosen.Where(u => u.Guest && u.OnBoard)) taken.Add((u.Col, u.Row));
            int[] cols = { 3, 2, 4, 1, 5, 0, 6 };
            bool Closed(int c, int r) => _client.Campaign != null && _client.Campaign.Closed.Contains(new Vector2Int(c, r));
            if (_moves < 14)
                foreach (var u in chosen)
                {
                    if (u.Guest && u.OnBoard) continue;
                    int want = Row(Def(u.UnitId));
                    (int c, int r) cell = (-1, -1);
                    foreach (int r in Enumerable.Range(0, HexLayout.RowsPerTeam).OrderBy(r => Math.Abs(r - want)).ThenBy(r => r))
                    {
                        foreach (int c in cols) if (!taken.Contains((c, r)) && !Closed(c, r)) { cell = (c, r); break; }
                        if (cell.c >= 0) break;
                    }
                    if (cell.c < 0) break;
                    taken.Add(cell);
                    if (u.OnBoard && u.Col == cell.c && u.Row == cell.r) continue;
                    var there = s.Units.Find(o => o.OnBoard && o.Col == cell.c && o.Row == cell.r);
                    if (!u.OnBoard && there == null && s.BoardCount >= s.BoardSlots)
                    {
                        // a full board: it takes the place of the weakest that isn't chosen, which then moves
                        var out_ = s.Units.Where(o => o.OnBoard && !chosen.Contains(o)).OrderBy(o => Power(s, o)).FirstOrDefault();
                        if (out_ == null) continue;
                        cell = (out_.Col, out_.Row);
                    }
                    _moves++;
                    int id = u.Id, col = cell.c, row = cell.r;
                    yield return ByHand(s, Carry(id, HexLayout.LocalToWorld(col, row)), send(new JsonWriter().Obj().Prop("type", MessageTypes.Place).Prop("unit", id).Prop("col", col).Prop("row", row)));
                    acted(true); yield break;
                }

            // Two bench places stay free for pairs.
            if (bench > s.BenchSize - 2 && s.Units.Where(u => !u.OnBoard && !u.Guest).OrderBy(u => Power(s, u)).FirstOrDefault() is OwnedUnitInfo spare)
            {
                int id = spare.Id;
                yield return ByHand(s, Carry(id, Vector3.zero, sell: true), send(new JsonWriter().Obj().Prop("type", MessageTypes.Sell).Prop("unit", id)));
                acted(true); yield break;
            }
            acted(false);
        }
    }
}
