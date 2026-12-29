using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Inventory;
using Dalamud.Utility;
using MirageManager = FFXIVClientStructs.FFXIV.Client.Game.MirageManager;
using Lumina.Excel.Sheets;
using UIState = FFXIVClientStructs.FFXIV.Client.Game.UI.UIState;

namespace LumenUI.Core;

public enum CollectionKind { Outfit, Mount, Minion, Ornament, Glasses, Emote, Orchestrion, Card, Piece }
public enum PieceSlot { Weapon, OffHand, Head, Body, Hands, Legs, Feet, Ears, Neck, Wrists, Ring }

/// <summary>Un élément de collection. Pour une tenue, Pieces donne ses pièces ; sinon Items donne les objets qui le débloquent.</summary>
public sealed class Collectible(CollectionKind kind, uint id, string name, uint icon, Func<bool>? unlocked)
{
    public CollectionKind Kind => kind;
    public uint Id => id;
    public string Name { get; } = name.Length == 0 ? name : char.ToUpper(name[0]) + name[1..];
    public uint Icon => icon;
    public Func<bool>? Unlocked => unlocked;
    public List<uint> Items { get; } = [];
    public uint[] Pieces { get; init; } = [];
    public PieceSlot Slot { get; init; } // pièce seule
    public uint JobCategory { get; init; } // pièce seule : qui peut la porter
    public List<Source> Direct { get; } = [];
    public bool Owned { get; set; }
    public int OwnedPieces { get; set; }
}

/// <summary>Listes de collections du jeu et ce que le personnage possède. Lecture seule.</summary>
public sealed class Collectibles
{
    // ItemAction.Action : effet d'un objet utilisé (mêmes numéros que Dalamud).
    private const uint UseMinion = 853, UseMount = 1322, UseUnlockLink = 2633, UseCard = 3357, UseOrnament = 20086, UseRoll = 25183, UseGlasses = 37312;
    private const uint HqOffset = 1_000_000;
    private const uint FirstQuest = 65536; // un lien de déblocage au-delà désigne une quête

    private static readonly GameInventoryType[] Bags =
    [
        GameInventoryType.Inventory1, GameInventoryType.Inventory2, GameInventoryType.Inventory3, GameInventoryType.Inventory4,
        GameInventoryType.EquippedItems, GameInventoryType.ArmoryMainHand, GameInventoryType.ArmoryOffHand, GameInventoryType.ArmoryHead,
        GameInventoryType.ArmoryBody, GameInventoryType.ArmoryHands, GameInventoryType.ArmoryLegs, GameInventoryType.ArmoryFeets,
        GameInventoryType.ArmoryEar, GameInventoryType.ArmoryNeck, GameInventoryType.ArmoryWrist, GameInventoryType.ArmoryRings,
        GameInventoryType.SaddleBag1, GameInventoryType.SaddleBag2, GameInventoryType.PremiumSaddleBag1, GameInventoryType.PremiumSaddleBag2,
    ];

    private readonly Dictionary<CollectionKind, List<Collectible>> lists = Enum.GetValues<CollectionKind>().ToDictionary(k => k, _ => new List<Collectible>());
    private Dictionary<uint, uint[]>? sets; // tenue, ses 11 emplacements (0 : vide)

    public ItemSources Sources { get; } = new();
    public HashSet<uint> OwnedItems { get; private set; } = [];

    public List<Collectible> Of(CollectionKind kind) => lists[kind];

    private void Add(Collectible c) => lists[c.Kind].Add(c);

    private Dictionary<uint, uint[]> Sets() => sets ??= Services.Data.GetExcelSheet<MirageStoreSetItem>().Where(r => r.RowId > 0).ToDictionary(r => r.RowId, r => new[]
    {
        r.MainHand.RowId, r.OffHand.RowId, r.Head.RowId, r.Body.RowId, r.Hands.RowId, r.Legs.RowId,
        r.Feet.RowId, r.Earrings.RowId, r.Necklace.RowId, r.Bracelets.RowId, r.Ring.RowId,
    });

    /// <summary>Dresse les listes, puis cherche les provenances, par petits morceaux.</summary>
    public IEnumerable<bool> Build()
    {
        var data = Services.Data;
        var items = data.GetExcelSheet<Item>();
        foreach (var (id, slots) in Sets())
        {
            var pieces = slots.Where(p => p != 0).ToArray();
            if (pieces.Length == 0 || items.GetRowOrDefault(id) is not { } item || item.Name.IsEmpty) continue;
            Add(new Collectible(CollectionKind.Outfit, id, item.Name.ExtractText(), item.Icon, null) { Pieces = pieces });
        }

        yield return true;
        foreach (var row in data.GetExcelSheet<Mount>())
            if (row.Icon != 0 && row.Order >= 0 && !row.Singular.IsEmpty)
                Add(new Collectible(CollectionKind.Mount, row.RowId, row.Singular.ExtractText(), row.Icon, () => LateServices.Unlocks.IsMountUnlocked(row)));
        yield return true;
        foreach (var row in data.GetExcelSheet<Companion>())
            if (row.Icon != 0 && !row.Singular.IsEmpty)
                Add(new Collectible(CollectionKind.Minion, row.RowId, row.Singular.ExtractText(), row.Icon, () => LateServices.Unlocks.IsCompanionUnlocked(row)));
        yield return true;
        foreach (var row in data.GetExcelSheet<Ornament>())
            if (row.Icon != 0 && !row.Singular.IsEmpty)
                Add(new Collectible(CollectionKind.Ornament, row.RowId, row.Singular.ExtractText(), row.Icon, () => LateServices.Unlocks.IsOrnamentUnlocked(row)));
        yield return true;
        foreach (var row in data.GetExcelSheet<GlassesStyle>())
            if (row.Icon > 0 && !row.Name.IsEmpty)
                Add(new Collectible(CollectionKind.Glasses, row.RowId, row.Name.ExtractText(), (uint)row.Icon, () => LateServices.Unlocks.IsGlassesStyleUnlocked(row)));
        yield return true;
        var links = new Dictionary<uint, List<Collectible>>();
        foreach (var row in data.GetExcelSheet<Emote>())
        {
            // Sans lien de déblocage, l'emote est connue dès le début.
            if (row.Icon == 0 || row.UnlockLink == 0 || row.Name.IsEmpty) continue;
            var emote = new Collectible(CollectionKind.Emote, row.RowId, row.Name.ExtractText(), row.Icon, () => LateServices.Unlocks.IsEmoteUnlocked(row));
            Add(emote);
            if (row.UnlockLink >= FirstQuest)
            {
                if (data.GetExcelSheet<Quest>().GetRowOrDefault(row.UnlockLink) is { } quest) emote.Direct.Add(ItemSources.FromQuest(quest));
            }
            else
            {
                if (!links.TryGetValue(row.UnlockLink, out var same)) links[row.UnlockLink] = same = [];
                same.Add(emote);
            }
        }

        yield return true;
        foreach (var row in data.GetExcelSheet<Orchestrion>())
            if (row.RowId > 0 && !row.Name.IsEmpty)
                Add(new Collectible(CollectionKind.Orchestrion, row.RowId, row.Name.ExtractText(), 0, () => LateServices.Unlocks.IsOrchestrionUnlocked(row)));
        yield return true;
        foreach (var row in data.GetExcelSheet<TripleTriadCard>())
            if (row.RowId > 0 && !row.Name.IsEmpty)
                Add(new Collectible(CollectionKind.Card, row.RowId, row.Name.ExtractText(), 88000 + row.RowId, () => LateServices.Unlocks.IsTripleTriadCardUnlocked(row)));
        yield return true;

        // L'objet qui débloque chaque élément.
        var inSets = Sets().Values.SelectMany(p => p).ToHashSet();
        var index = lists.Values.SelectMany(l => l).ToDictionary(c => (c.Kind, c.Id));
        foreach (var item in items)
        {
            if (item.ItemAction.RowId != 0 && item.ItemAction.ValueNullable is { } action)
            {
                uint value = action.Data[0];
                var key = action.Action.RowId switch
                {
                    UseMount => (CollectionKind.Mount, value),
                    UseMinion => (CollectionKind.Minion, value),
                    UseOrnament => (CollectionKind.Ornament, value),
                    UseGlasses when item.AdditionalData.TryGetValue<Glasses>(out var glasses) => (CollectionKind.Glasses, glasses.Style.RowId),
                    UseRoll => (CollectionKind.Orchestrion, item.AdditionalData.RowId),
                    UseCard => (CollectionKind.Card, item.AdditionalData.RowId),
                    _ => (CollectionKind.Outfit, 0u),
                };
                if (key.Item2 != 0 && index.TryGetValue(key, out var found)) found.Items.Add(item.RowId);
                else if (action.Action.RowId == UseUnlockLink && links.TryGetValue(value, out var emotes))
                    foreach (var emote in emotes) emote.Items.Add(item.RowId);
            }

            // Les pièces qui ne font partie d'aucune tenue.
            if (SlotOf(item.EquipSlotCategory.RowId) is { } slot && item.Icon != 0 && !inSets.Contains(item.RowId) && !item.Name.IsEmpty)
                Add(new Collectible(CollectionKind.Piece, item.RowId, item.Name.ExtractText(), item.Icon, null) { Pieces = [item.RowId], Slot = slot, JobCategory = item.ClassJobCategory.RowId });

            yield return true;
        }

        lists[CollectionKind.Piece].Reverse(); // les plus récentes d'abord
        var wanted = lists.Values.SelectMany(l => l).SelectMany(c => c.Items.Concat(c.Pieces)).ToHashSet();
        foreach (var step in Sources.Build(wanted)) yield return step;
    }

    /// <summary>Vrai si l'élément est débloqué ; faux pour l'équipement, qui se possède au lieu de se débloquer.</summary>
    public static bool IsUnlocked(CollectionKind kind, uint id)
    {
        if (!LateServices.Ready) return false;
        var data = Services.Data;
        var unlocks = LateServices.Unlocks;
        return kind switch
        {
            CollectionKind.Mount => data.GetExcelSheet<Mount>().GetRowOrDefault(id) is { } row && unlocks.IsMountUnlocked(row),
            CollectionKind.Minion => data.GetExcelSheet<Companion>().GetRowOrDefault(id) is { } row && unlocks.IsCompanionUnlocked(row),
            CollectionKind.Ornament => data.GetExcelSheet<Ornament>().GetRowOrDefault(id) is { } row && unlocks.IsOrnamentUnlocked(row),
            CollectionKind.Glasses => data.GetExcelSheet<GlassesStyle>().GetRowOrDefault(id) is { } row && unlocks.IsGlassesStyleUnlocked(row),
            CollectionKind.Emote => data.GetExcelSheet<Emote>().GetRowOrDefault(id) is { } row && unlocks.IsEmoteUnlocked(row),
            CollectionKind.Orchestrion => data.GetExcelSheet<Orchestrion>().GetRowOrDefault(id) is { } row && unlocks.IsOrchestrionUnlocked(row),
            CollectionKind.Card => data.GetExcelSheet<TripleTriadCard>().GetRowOrDefault(id) is { } row && unlocks.IsTripleTriadCardUnlocked(row),
            _ => false,
        };
    }

    /// <summary>Emplacement d'après EquipSlotCategory ; rien pour les ceintures (6) et les cristaux de job (17).</summary>
    private static PieceSlot? SlotOf(uint category) => category switch
    {
        0 or 6 or 17 => null,
        1 or 13 or 14 => PieceSlot.Weapon,
        2 => PieceSlot.OffHand,
        3 => PieceSlot.Head,
        5 => PieceSlot.Hands,
        7 or 18 => PieceSlot.Legs,
        8 => PieceSlot.Feet,
        9 => PieceSlot.Ears,
        10 => PieceSlot.Neck,
        11 => PieceSlot.Wrists,
        12 => PieceSlot.Ring,
        _ => PieceSlot.Body, // seul, ou couvrant aussi d'autres emplacements
    };

    /// <summary>Retient la commode de mirage et l'armoire quand le jeu les a chargées.</summary>
    public unsafe void Remember(CharacterStore store)
    {
        var changed = false;
        var mirage = MirageManager.Instance();
        if (mirage != null && mirage->PrismBoxLoaded)
        {
            var found = new HashSet<uint>();
            var ids = mirage->PrismBoxItemIds;
            for (var i = 0; i < ids.Length; i++)
            {
                var id = ids[i] % HqOffset;
                if (id == 0) continue;
                if (!Sets().TryGetValue(id, out var slots))
                {
                    found.Add(id);
                    continue;
                }

                // Une tenue rangée d'un bloc peut être incomplète.
                for (var slot = 0; slot < slots.Length; slot++)
                    if (slots[slot] != 0 && mirage->IsSetSlotUnlocked((uint)i, slot))
                        found.Add(slots[slot]);
            }

            if (!found.SetEquals(store.Dresser))
            {
                store.Dresser = found;
                changed = true;
            }
        }

        var state = UIState.Instance();
        if (state != null && state->Cabinet.IsCabinetLoaded())
        {
            var found = new HashSet<uint>();
            foreach (var row in Services.Data.GetExcelSheet<Cabinet>())
                if (row.Item.RowId != 0 && state->Cabinet.IsItemInCabinet(row.RowId))
                    found.Add(row.Item.RowId);
            if (!found.SetEquals(store.Armoire))
            {
                store.Armoire = found;
                changed = true;
            }
        }

        if (changed) Theme.Cfg.Save();
    }

    public void RefreshOwned(CharacterStore store)
    {
        var owned = new HashSet<uint>(store.Dresser);
        owned.UnionWith(store.Armoire);
        owned.UnionWith(Storage.Kept(store));
        foreach (var type in Bags)
            foreach (ref readonly var item in Services.Inventory.GetInventoryItems(type))
                if (!item.IsEmpty)
                    owned.Add(item.BaseItemId);
        OwnedItems = owned;

        foreach (var list in lists.Values)
        {
            foreach (var c in list)
            {
                if (c.Unlocked != null)
                {
                    c.Owned = c.Unlocked();
                    continue;
                }

                c.OwnedPieces = c.Pieces.Count(p => owned.Contains(p));
                c.Owned = c.OwnedPieces == c.Pieces.Length;
            }
        }
    }
}
