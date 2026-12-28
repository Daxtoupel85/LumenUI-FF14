using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using Dalamud.Utility;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace LumenUI.Core;

/// <summary>Un endroit du monde, avec ses coordonnées telles que le jeu les affiche.</summary>
public sealed record Place(string Zone, uint Territory, uint Map, Vector3 Position, Vector2 Coordinates);

/// <summary>Une façon d'obtenir un objet. Shop : boutique dont les vendeurs sont dans ItemSources.</summary>
public sealed record Source(string Text, uint Shop = 0, Place? Place = null);

/// <summary>
/// Provenance des objets, d'après les tables du jeu : boutiques, quêtes, hauts faits et artisanat.
/// Le butin des donjons et des raids n'y figure pas.
/// </summary>
public sealed class ItemSources
{
    // Zones où l'on trouve des vendeurs : villes, régions, quartiers, Gold Saucer, îles et zones d'exploration.
    private static readonly HashSet<uint> VendorZones = [0, 1, 13, 21, 23, 26, 41, 44, 48, 49, 60, 61];
    private const byte NpcLevelType = 8;

    private readonly Dictionary<uint, List<Source>> byItem = [];
    private readonly Dictionary<string, List<(uint Item, int Count)>> costs = []; // texte du prix, ce qu'il faut payer
    private readonly Dictionary<uint, List<uint>> vendors = []; // boutique, PNJ
    private readonly Dictionary<uint, Place> places = []; // PNJ, endroit

    public IReadOnlyList<Source> For(uint item) => byItem.TryGetValue(item, out var list) ? list : [];
    public IReadOnlyList<uint> Vendors(uint shop) => vendors.TryGetValue(shop, out var list) ? list : [];
    /// <summary>Ce que coûte une provenance ; vide si ce n'est pas un achat ou si une monnaie est inconnue.</summary>
    public IReadOnlyList<(uint Item, int Count)> CostsOf(Source source) => costs.TryGetValue(source.Text, out var list) ? list : [];
    public Place? PlaceOf(uint npc) => places.GetValueOrDefault(npc);

    private void Add(uint item, Source source)
    {
        if (!byItem.TryGetValue(item, out var list)) byItem[item] = list = [];
        if (!list.Contains(source)) list.Add(source);
    }

    /// <summary>Lit les tables par petits morceaux : chaque étape rend la main. Faux : attendre l'image suivante.</summary>
    public IEnumerable<bool> Build(IReadOnlySet<uint> wanted)
    {
        var data = Services.Data;
        var shops = new HashSet<uint>();
        foreach (var shop in data.GetSubrowExcelSheet<GilShopItem>())
        {
            foreach (var entry in shop)
            {
                if (!wanted.Contains(entry.Item.RowId) || entry.Item.ValueNullable is not { } item) continue;
                var gil = FormattableString.Invariant($"{item.PriceMid:N0} gil");
                costs[gil] = [(Storage.Gil, (int)item.PriceMid)];
                Add(item.RowId, new Source(gil, shop.RowId));
                shops.Add(shop.RowId);
            }

            yield return true;
        }

        var tomestones = data.GetExcelSheet<TomestonesItem>().Where(t => t.Tomestones.RowId > 0)
            .GroupBy(t => t.Tomestones.RowId).ToDictionary(g => g.Key, g => g.First().Item.RowId);
        foreach (var shop in data.GetExcelSheet<SpecialShop>())
        {
            foreach (var entry in shop.Item)
            {
                foreach (var gain in entry.ReceiveItems)
                {
                    if (gain.Item.RowId == 0 || !wanted.Contains(gain.Item.RowId)) continue;
                    Add(gain.Item.RowId, new Source(Cost(shop, entry, tomestones), shop.RowId));
                    shops.Add(shop.RowId);
                }
            }

            yield return true;
        }

        foreach (var shop in data.GetExcelSheet<FccShop>())
        {
            foreach (var entry in shop.ItemData)
            {
                if (entry.Item.RowId == 0 || !wanted.Contains(entry.Item.RowId)) continue;
                Add(entry.Item.RowId, new Source(FormattableString.Invariant($"{entry.Cost:N0} company credits"), shop.RowId));
                shops.Add(shop.RowId);
            }

            yield return true;
        }

        foreach (var category in data.GetSubrowExcelSheet<GCScripShopItem>())
        {
            foreach (var entry in category)
            {
                if (!wanted.Contains(entry.Item.RowId)) continue;
                var seals = FormattableString.Invariant($"Grand Company: {entry.CostGCSeals:N0} seals");
                costs[seals] = [(Storage.Seals, (int)entry.CostGCSeals)];
                Add(entry.Item.RowId, new Source(seals));
            }

            yield return true;
        }

        foreach (var quest in data.GetExcelSheet<Quest>())
        {
            foreach (var reward in quest.Reward)
                if (reward.RowId != 0 && wanted.Contains(reward.RowId) && reward.Is<Item>())
                    Add(reward.RowId, FromQuest(quest));
            foreach (var reward in quest.OptionalItemReward)
                if (reward.RowId != 0 && wanted.Contains(reward.RowId))
                    Add(reward.RowId, FromQuest(quest));
            yield return true;
        }

        foreach (var achievement in data.GetExcelSheet<Achievement>())
        {
            if (achievement.Item.RowId != 0 && wanted.Contains(achievement.Item.RowId))
                Add(achievement.Item.RowId, new Source($"Achievement: {achievement.Name.ExtractText()}. {achievement.Description.ExtractText()}"));
            yield return true;
        }

        foreach (var recipe in data.GetExcelSheet<Recipe>())
        {
            if (recipe.ItemResult.RowId != 0 && wanted.Contains(recipe.ItemResult.RowId))
                Add(recipe.ItemResult.RowId, new Source($"Crafted: {recipe.CraftType.ValueNullable?.Name.ExtractText()}"));
            yield return true;
        }

        // Les vendeurs, seulement pour les boutiques utiles.
        var names = data.GetExcelSheet<ENpcResident>();
        foreach (var npc in data.GetExcelSheet<ENpcBase>())
        {
            if (names.TryGetRow(npc.RowId, out var resident) && !resident.Singular.IsEmpty)
                foreach (var link in npc.ENpcData)
                    if (link.RowId != 0)
                        Link(npc.RowId, link, shops, 0);
            yield return true;
        }

        // Où ils se trouvent : une table du jeu en connaît une partie, le décor des zones donne les autres.
        var missing = vendors.Values.SelectMany(v => v).ToHashSet();
        foreach (var level in data.GetExcelSheet<Level>())
        {
            if (level.Type == NpcLevelType && missing.Contains(level.Object.RowId) && PlaceFrom(level) is { } place)
            {
                places[level.Object.RowId] = place;
                missing.Remove(level.Object.RowId);
            }

            yield return true;
        }

        var seen = new HashSet<string>();
        foreach (var territory in data.GetExcelSheet<TerritoryType>())
        {
            if (missing.Count == 0) yield break;
            if (!VendorZones.Contains(territory.TerritoryIntendedUse.RowId) || territory.Map.RowId == 0) continue;
            var background = territory.Bg.ExtractText();
            var end = background.IndexOf("/level/", StringComparison.Ordinal);
            if (end < 0 || !seen.Add(background)) continue;
            // Fichiers lourds : Dalamud les lit en arrière-plan, pour ne pas saccader le jeu.
            var file = data.GetFileAsync<LgbFile>($"bg/{background[..end]}/level/planevent.lgb", CancellationToken.None);
            while (!file.IsCompleted) yield return false;
            if (file.IsCompletedSuccessfully) ReadZone(file.Result, territory, missing);
            else Services.Log.Debug(file.Exception, "Unreadable zone layout: {Zone}", background);
            yield return true;
        }
    }

    private void ReadZone(LgbFile? file, TerritoryType territory, HashSet<uint> missing)
    {
        if (file == null) return;
        foreach (var layer in file.Layers)
        {
            if (layer.FestivalID != 0) continue; // PNJ d'un événement passé
            foreach (var instance in layer.InstanceObjects)
            {
                if (instance.AssetType != LayerEntryType.EventNPC || instance.Object is not LayerCommon.ENPCInstanceObject npc) continue;
                var id = npc.ParentData.ParentData.BaseId;
                if (!missing.Contains(id)) continue;
                var p = instance.Transform.Translation;
                if (MakePlace(territory, territory.Map.ValueNullable, new Vector3(p.X, p.Y, p.Z)) is not { } place) continue;
                places[id] = place;
                missing.Remove(id);
            }
        }
    }

    private void Link(uint npc, RowRef link, HashSet<uint> shops, int depth)
    {
        if (depth > 3 || link.RowId == 0) return;
        if (shops.Contains(link.RowId))
        {
            AddVendor(link.RowId, npc);
            return;
        }

        if (link.TryGetValue<TopicSelect>(out var topic))
        {
            foreach (var shop in topic.Shop) Link(npc, shop, shops, depth + 1);
        }
        else if (link.TryGetValue<PreHandler>(out var handler))
        {
            Link(npc, handler.Target, shops, depth + 1);
        }
        else if (link.TryGetValue<InclusionShop>(out var inclusion))
        {
            foreach (var category in inclusion.Category)
            {
                if (category.RowId == 0 || category.ValueNullable?.InclusionShopSeries.ValueNullable is not { } series) continue;
                foreach (var entry in series)
                    if (shops.Contains(entry.SpecialShop.RowId))
                        AddVendor(entry.SpecialShop.RowId, npc);
            }
        }
        else if (link.TryGetValue<CustomTalk>(out var talk))
        {
            foreach (var script in talk.Script)
                if (shops.Contains(script.ScriptArg))
                    AddVendor(script.ScriptArg, npc);
        }
    }

    private void AddVendor(uint shop, uint npc)
    {
        if (!vendors.TryGetValue(shop, out var list)) vendors[shop] = list = [];
        if (!list.Contains(npc)) list.Add(npc);
    }

    private string Cost(SpecialShop shop, SpecialShop.ItemStruct entry, Dictionary<uint, uint> tomestones)
    {
        var parts = new List<string>();
        var paid = new List<(uint Item, int Count)>();
        foreach (var cost in entry.ItemCosts)
        {
            if (cost.CurrencyCost == 0 || cost.ItemCost.RowId == 0) continue;
            var id = cost.ItemCost.RowId;
            // Sous 10, ce n'est pas un objet mais un numéro de monnaie, dont seuls les mémoquartz ont une table.
            if (id < 10) id = shop.UseCurrencyType == 4 ? tomestones.GetValueOrDefault(id) : 0;
            paid.Add((id, (int)cost.CurrencyCost));
            var name = id == 0 ? "special currency" : Services.Data.GetExcelSheet<Item>().GetRowOrDefault(id)?.Name.ExtractText();
            parts.Add(FormattableString.Invariant($"{cost.CurrencyCost:N0} x {name}"));
        }

        var text = parts.Count == 0 ? "Exchange" : string.Join(" + ", parts);
        if (paid.Count > 0 && paid.All(p => p.Item != 0)) costs[text] = paid;
        return text;
    }

    public static Source FromQuest(Quest quest) =>
        new($"Quest: {Clean(quest.Name.ExtractText())}", 0, quest.IssuerLocation.ValueNullable is { } level ? PlaceFrom(level) : null);

    /// <summary>Retire les symboles propres à la police du jeu.</summary>
    private static string Clean(string text) => new string(text.Where(c => c is < '\uE000' or > '\uF8FF').ToArray()).Trim();

    private static Place? PlaceFrom(Level level) =>
        level.Territory.ValueNullable is { } territory ? MakePlace(territory, level.Map.ValueNullable, new Vector3(level.X, level.Y, level.Z)) : null;

    private static Place? MakePlace(TerritoryType territory, Map? found, Vector3 p)
    {
        if (found is not { } map || map.SizeFactor == 0) return null;
        var zone = territory.PlaceName.ValueNullable?.Name.ExtractText();
        if (string.IsNullOrEmpty(zone)) return null;
        var scale = map.SizeFactor / 100f;
        return new Place(zone, territory.RowId, map.RowId, p, new Vector2(Coordinate(p.X, map.OffsetX, scale), Coordinate(p.Z, map.OffsetY, scale)));
    }

    private static float Coordinate(float value, short offset, float scale) =>
        41f / scale * (((value + offset) * scale + 1024f) / 2048f) + 1f;
}
