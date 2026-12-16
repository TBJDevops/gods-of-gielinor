using Pantheon.Sim.Campaign;
using Pantheon.Sim.Data;
using Pantheon.Sim.Net;

namespace Pantheon.Platform;

/// <param name="Source">Null: free or bought with points. Otherwise how it's earned ("campaign"), and then it has no price.</param>
public sealed record CatalogItem(string Slot, string Id, int Price, string? Source)
{
    public bool IsFree => Source == null && Price == 0;
    public bool IsForSale => Source == null && Price > 0;
}

/// <summary>
/// What can be owned: the boards and avatar parts from /data. Slots: board, icon, frame, backdrop, title.
/// It reads the files itself instead of using <see cref="GameData"/>, because "not for sale" must never turn into
/// "price 0, so everyone has it".
/// </summary>
public sealed class Catalog
{
    public const string BoardSlot = "board";
    public static readonly IReadOnlyList<string> AllSlots = new[] { BoardSlot }.Concat(PlayerLook.Slots).ToList();

    private readonly List<CatalogItem> _items = new();
    /// <summary>More points than any single match can give; a result above it is refused.</summary>
    public int MaxMatchPoints { get; }

    /// <summary>The single-player campaigns, whose rewards are items with the source "campaign".</summary>
    public IReadOnlyList<CampaignDef> Campaigns { get; }

    public Catalog(string boardsJson, string cosmeticsJson, IReadOnlyList<CampaignDef>? campaigns = null)
    {
        Campaigns = campaigns ?? Array.Empty<CampaignDef>();
        var boards = (Dictionary<string, object?>)Json.Parse(boardsJson)!;
        var cosmetics = (Dictionary<string, object?>)Json.Parse(cosmeticsJson)!;
        Add(BoardSlot, boards["boards"]);
        foreach (var slot in PlayerLook.Slots) Add(slot, cosmetics[slot + "s"]);
        MaxMatchPoints = (int)(100 * (long)boards["win_points"]! + ((List<object?>)boards["placement_points"]!).Max(p => (long)p!));

        foreach (var slot in AllSlots)
            if (!_items.Any(i => i.Slot == slot && i.IsFree)) throw new InvalidOperationException($"data: no free {slot}");
    }

    public static Catalog Load(string dataDir) =>
        new(File.ReadAllText(Path.Combine(dataDir, "boards.json")), File.ReadAllText(Path.Combine(dataDir, "cosmetics.json")), GameData.LoadFromDirectory(dataDir).Campaigns);

    private void Add(string slot, object? list)
    {
        foreach (var o in ((List<object?>)list!).Cast<Dictionary<string, object?>>())
        {
            var id = (string)o["id"]!;
            var source = o.GetValueOrDefault("source") as string;
            if (source == "points") source = null;
            int price = o.GetValueOrDefault("price") is long p ? (int)p : source != null ? 0 : throw new InvalidOperationException($"data: {slot} '{id}' has neither a price nor a source");
            _items.Add(new CatalogItem(slot, id, price, source));
        }
    }

    public CatalogItem? Find(string? slot, string? id) => _items.Find(i => i.Slot == slot && i.Id == id);
    public IEnumerable<CatalogItem> FreeItems => _items.Where(i => i.IsFree);
    public string Default(string slot) => _items.First(i => i.Slot == slot && i.IsFree).Id;
}
