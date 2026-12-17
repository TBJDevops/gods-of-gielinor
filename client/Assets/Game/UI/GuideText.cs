using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.State;
using Pantheon.Sim.Data;
using UnityEngine;

namespace Pantheon.Client.UI
{
    /// <summary>
    /// The written part of the guide and the short hints on the HUD, from Resources/guide.json. Numbers are placeholders filled
    /// from the rules' own data ({reroll_cost}, {win_points}…), so the text can't disagree with the game.
    /// </summary>
    public sealed class GuideText
    {
        public readonly List<(string title, List<string> lines)> Chapters = new List<(string, List<string>)>();
        private readonly Dictionary<string, string> _tips = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _numbers = new Dictionary<string, string>();

        public GuideText(GameData data)
        {
            var e = data.Economy;
            if (e != null)
            {
                Add("players", e.Players); Add("start_hp", e.StartHp); Add("base_income", e.BaseIncome); Add("interest_per_gold", e.InterestPerGold);
                Add("interest_max", e.InterestMax); Add("interest_full", e.InterestMax * e.InterestPerGold); Add("streak_max", e.StreakBonus.DefaultIfEmpty(0).Max());
                Add("pvp_win_gold", e.PvpWinGold); Add("reroll_cost", e.RerollCost); Add("xp_cost", e.XpCost); Add("xp_per_buy", e.XpPerBuy);
                Add("passive_xp", e.PassiveXp); Add("max_level", e.MaxLevel); Add("bench_size", e.BenchSize); Add("shop_size", e.ShopSize);
                Add("offer_stage", e.ChampionOfferStage); Add("offer_count", e.ChampionOfferCount); Add("stage1_rounds", e.Stage1Rounds);
                Add("rounds_per_stage", e.RoundsPerStage); Add("renown_veteran", e.RenownForVeteran); Add("renown_master", e.RenownForMaster);
                Add("renown_per_combat", e.RenownPerCombat); Add("renown_per_win", e.RenownPerWin); Add("renown_per_three_star", e.RenownPerThreeStar);
            }
            Add("unit_slots", data.Items.UnitSlots);
            Add("inventory_slots", data.Items.InventorySlots);
            Add("components", data.Items.Of(ItemKind.Component).Count);
            Add("combined", data.Items.Of(ItemKind.Combined).Count);
            Add("favor_choices", data.Favors.Choices);
            Add("favor_rerolls", data.Favors.Rerolls);
            if (data.Loot.Exchange is ExchangeConfig market)
            {
                Add("exchange_slots", market.Slots); Add("exchange_group", market.GroupSize); Add("exchange_round", market.RoundInStage);
                Add("exchange_stage", market.FirstStage);
            }
            _numbers["favor_rounds"] = string.Join(", ", data.Favors.Offers.Keys.OrderBy(k => k, StringComparer.Ordinal));
            Add("win_points", data.Boards.WinPoints);
            Add("first_points", data.Boards.ForPlacement(1));
            Add("last_points", data.Boards.PlacementPoints.DefaultIfEmpty(0).Last());
            if (data.Pve != null) Add("gold_per_kill", data.Pve.GoldPerKill);
            if (data.Pve != null) _numbers["boss_rounds"] = string.Join(", ", data.Pve.Rounds.Keys.Where(data.Pve.IsBossRound).OrderBy(k => k, StringComparer.Ordinal));

            var file = Resources.Load<TextAsset>("guide");
            if (file == null) return;
            try
            {
                var o = J.Parse(file.text);
                foreach (var kv in J.Obj(o, "tips") ?? new Dictionary<string, object>()) _tips[kv.Key] = Fill(kv.Value as string);
                foreach (var item in J.Arr(o, "chapters"))
                {
                    var c = item as Dictionary<string, object>;
                    Chapters.Add((J.Str(c, "title"), J.Arr(c, "lines").Select(l => Fill(l as string)).ToList()));
                }
            }
            catch (FormatException ex) { Debug.LogError("guide.json: " + ex.Message); }

            void Add(string key, int value) => _numbers[key] = value.ToString();
        }

        public string Tip(string id) => _tips.TryGetValue(id, out var t) ? t : "";

        private string Fill(string text)
        {
            text = text ?? "";
            foreach (var kv in _numbers) text = text.Replace("{" + kv.Key + "}", $"<color=#ffff00>{kv.Value}</color>");
            int at = text.IndexOf('{');
            if (at >= 0) Debug.LogError("guide.json: unknown number in \"" + text + "\"");
            return text;
        }
    }
}
