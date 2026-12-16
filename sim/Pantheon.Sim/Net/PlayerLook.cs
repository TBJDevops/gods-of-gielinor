using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.Net
{
    /// <summary>A player's avatar: one ID per slot of data/cosmetics.json. Never affects the game.</summary>
    public sealed class PlayerLook
    {
        /// <summary>The slots, in the order they are written.</summary>
        public static readonly IReadOnlyList<string> Slots = new[] { "icon", "frame", "backdrop", "title" };

        public string Icon { get; }
        public string Frame { get; }
        public string Backdrop { get; }
        public string Title { get; }

        public PlayerLook(string icon, string frame, string backdrop, string title)
        {
            Icon = icon;
            Frame = frame;
            Backdrop = backdrop;
            Title = title;
        }

        public string Get(string slot) => slot switch
        {
            "icon" => Icon, "frame" => Frame, "backdrop" => Backdrop, "title" => Title, _ => "",
        };

        /// <summary>The free choice of every slot.</summary>
        public static PlayerLook Default(CosmeticsConfig c)
        {
            string Free(string slot) => c.Slot(slot).FirstOrDefault(x => x.Price == 0)?.Id ?? "";
            return new PlayerLook(Free("icon"), Free("frame"), Free("backdrop"), Free("title"));
        }

        /// <summary>A bot's look, from its seat and a number that differs per lobby. Everyone can see the result, so never pass the
        /// game's seed: each item would give away a part of it.</summary>
        public static PlayerLook ForBot(CosmeticsConfig c, int seat, ulong lobbyNumber)
        {
            string Pick(string slot, ulong salt)
            {
                var list = c.Slot(slot).Where(x => x.Source == "").ToList(); // not what only the campaign gives
                return list.Count == 0 ? "" : list[(int)((lobbyNumber / salt + (ulong)seat * 3 + salt) % (ulong)list.Count)].Id;
            }
            return new PlayerLook(Pick("icon", 1), Pick("frame", 7), Pick("backdrop", 11), Pick("title", 13));
        }

        public static PlayerLook From(ClientMessage m) =>
            new PlayerLook(m.Str("icon") ?? "", m.Str("frame") ?? "", m.Str("backdrop") ?? "", m.Str("title") ?? "");

        /// <summary>True if every slot holds an ID from the data.</summary>
        public bool IsKnown(CosmeticsConfig c) => Slots.All(slot => c.Slot(slot).Any(x => x.Id == Get(slot)));

        /// <summary>Writes "look": {...} into an open object.</summary>
        public void WriteTo(JsonWriter w)
        {
            w.Obj("look");
            foreach (var slot in Slots) w.Prop(slot, Get(slot));
            w.End();
        }
    }
}
