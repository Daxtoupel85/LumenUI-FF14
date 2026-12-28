using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Inventory;
using Dalamud.Utility;
using Lumina.Excel.Sheets;
using CurrencyManager = FFXIVClientStructs.FFXIV.Client.Game.CurrencyManager;
using InventoryManager = FFXIVClientStructs.FFXIV.Client.Game.InventoryManager;
using InventoryType = FFXIVClientStructs.FFXIV.Client.Game.InventoryType;
using PlayerState = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState;
using RaptureGearsetModule = FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureGearsetModule;
using RetainerManager = FFXIVClientStructs.FFXIV.Client.Game.RetainerManager;

namespace LumenUI.Core;

public enum PlaceKind { Bags, Armoury, Equipped, Crystals, Saddlebag, Dresser, Armoire, Retainer, Market }

/// <summary>Une quantité d'un objet à un endroit. Stacks : nombre de cases occupées, 0 si inconnu.</summary>
public sealed record Stored(PlaceKind Kind, string Label, bool Hq, int Count, int Stacks, DateTime? Seen);

/// <summary>Ce qu'il faut savoir d'un objet pour l'afficher.</summary>
public sealed record ItemInfo(uint Id, string Name, uint Icon, byte Rarity, uint StackSize, bool IsGear, bool Unique);

/// <summary>
/// Où se trouve chaque objet du personnage. Les sacs sont lus en direct ; la sacoche et les servants
/// sont retenus quand le joueur les ouvre, car le jeu ne les envoie qu'à ce moment. Lecture seule.
/// </summary>
public static class Storage
{
    public const uint Gil = 1;
    public const uint Seals = 20; // sceaux de la Grande Compagnie, quelle qu'elle soit
    private const uint HqOffset = 1_000_000;
    private const string SaddlebagKey = "saddlebag";
    private static readonly string[] RetainerBags = ["InventoryRetainer", "InventoryRetainerLarge"];
    private static readonly string[] RetainerSales = ["RetainerSellList"];

    private static readonly GameInventoryType[] Saddlebags =
        [GameInventoryType.SaddleBag1, GameInventoryType.SaddleBag2, GameInventoryType.PremiumSaddleBag1, GameInventoryType.PremiumSaddleBag2];

    private static readonly GameInventoryType[] RetainerPages =
    [
        GameInventoryType.RetainerPage1, GameInventoryType.RetainerPage2, GameInventoryType.RetainerPage3, GameInventoryType.RetainerPage4,
        GameInventoryType.RetainerPage5, GameInventoryType.RetainerPage6, GameInventoryType.RetainerPage7,
        GameInventoryType.RetainerEquippedItems, GameInventoryType.RetainerCrystals,
    ];

    private static readonly (PlaceKind Kind, string Label, GameInventoryType[] Types)[] Live =
    [
        (PlaceKind.Bags, "Bags", [GameInventoryType.Inventory1, GameInventoryType.Inventory2, GameInventoryType.Inventory3, GameInventoryType.Inventory4]),
        (PlaceKind.Armoury, "Armoury Chest",
        [
            GameInventoryType.ArmoryMainHand, GameInventoryType.ArmoryOffHand, GameInventoryType.ArmoryHead, GameInventoryType.ArmoryBody,
            GameInventoryType.ArmoryHands, GameInventoryType.ArmoryLegs, GameInventoryType.ArmoryFeets, GameInventoryType.ArmoryEar,
            GameInventoryType.ArmoryNeck, GameInventoryType.ArmoryWrist, GameInventoryType.ArmoryRings, GameInventoryType.ArmorySoulCrystal,
        ]),
        (PlaceKind.Equipped, "Equipped", [GameInventoryType.EquippedItems]),
        (PlaceKind.Crystals, "Crystals", [GameInventoryType.Crystals]),
    ];

    private static readonly Dictionary<uint, ItemInfo?> Infos = [];
    private static long nextRead;
    private static ulong lastRetainer;

    public static ItemInfo? Info(uint id)
    {
        if (Infos.TryGetValue(id, out var known)) return known;
        ItemInfo? info = null;
        if (Services.Data.GetExcelSheet<Item>().TryGetRow(id, out var row) && !row.Name.IsEmpty)
            info = new ItemInfo(id, row.Name.ExtractText(), row.Icon, row.Rarity, row.StackSize, row.EquipSlotCategory.RowId != 0, row.IsUnique);
        return Infos[id] = info;
    }

    /// <summary>Retient ce que le joueur a sous les yeux. À appeler à chaque image, dans le fil du jeu.</summary>
    public static unsafe void Update()
    {
        var now = Environment.TickCount64;
        if (now < nextRead || !Services.Player.IsLoaded) return;
        nextRead = now + 1000;
        var store = Theme.Cfg.Character(Services.Player.ContentId);
        var changed = false;
        if (IsLoaded(GameInventoryType.SaddleBag1)) changed |= Keep(store, SaddlebagKey, "Saddlebag", PlaceKind.Saddlebag, Saddlebags);

        var retainers = RetainerManager.Instance();
        if (retainers != null && retainers->IsReady)
        {
            changed |= Forget(store, retainers);
            var bags = AnyVisible(RetainerBags);
            var sales = AnyVisible(RetainerSales);
            var active = bags || sales ? retainers->GetActiveRetainer() : null;
            var id = active == null ? 0 : active->RetainerId;
            // Deux lectures de suite sur le même servant : jamais les objets de l'un au nom de l'autre.
            if (id != 0 && id == lastRetainer)
            {
                var name = active->NameString;
                if (bags && IsLoaded(GameInventoryType.RetainerPage1)) changed |= Keep(store, $"retainer_{id}", name, PlaceKind.Retainer, RetainerPages);
                if (sales && IsLoaded(GameInventoryType.RetainerMarket)) changed |= Keep(store, $"market_{id}", name, PlaceKind.Market, [GameInventoryType.RetainerMarket]);
            }

            lastRetainer = id;
        }

        if (changed) Theme.Cfg.Save();
    }

    private static bool AnyVisible(string[] names)
    {
        foreach (var name in names)
        {
            var addon = Services.Gui.GetAddonByName(name);
            if (!addon.IsNull && addon.IsReady && addon.IsVisible) return true;
        }

        return false;
    }

    private static unsafe bool IsLoaded(GameInventoryType type)
    {
        var manager = InventoryManager.Instance();
        if (manager == null) return false;
        var container = manager->GetInventoryContainer((InventoryType)(uint)type);
        return container != null && container->IsLoaded;
    }

    private static bool Keep(CharacterStore store, string key, string name, PlaceKind kind, GameInventoryType[] types)
    {
        var items = new Dictionary<uint, int>();
        foreach (var type in types)
        {
            foreach (ref readonly var item in Services.Inventory.GetInventoryItems(type))
            {
                if (item.IsEmpty) continue;
                var id = item.BaseItemId + (item.IsHq ? HqOffset : 0);
                items[id] = items.GetValueOrDefault(id) + item.Quantity;
            }
        }

        var known = store.Boxes.TryGetValue(key, out var box);
        var same = known && box!.Name == name && box.Items.Count == items.Count && items.All(i => box.Items.TryGetValue(i.Key, out var n) && n == i.Value);
        var utc = DateTime.UtcNow;
        if (!known) store.Boxes[key] = box = new StoredBox();
        var stale = utc - box!.Seen > TimeSpan.FromMinutes(10);
        (box.Name, box.Kind, box.Items, box.Seen) = (name, kind, items, utc);
        // Rien de neuf : inutile d'écrire le fichier de réglages à chaque lecture.
        return !same || stale;
    }

    /// <summary>Oublie les servants renvoyés.</summary>
    private static unsafe bool Forget(CharacterStore store, RetainerManager* manager)
    {
        var ids = new HashSet<string>();
        foreach (ref var r in manager->Retainers)
            if (r.RetainerId != 0)
                ids.Add(r.RetainerId.ToString());
        if (ids.Count == 0) return false;
        var gone = store.Boxes.Keys.Where(k => k != SaddlebagKey && !ids.Contains(k[(k.IndexOf('_') + 1)..])).ToList();
        foreach (var key in gone) store.Boxes.Remove(key);
        return gone.Count > 0;
    }

    /// <summary>Tous les objets du personnage et leurs endroits.</summary>
    public static Dictionary<uint, List<Stored>> Index(CharacterStore store)
    {
        var result = new Dictionary<uint, List<Stored>>();
        void Add(uint id, Stored stored)
        {
            if (!result.TryGetValue(id, out var list)) result[id] = list = [];
            list.Add(stored);
        }

        foreach (var (kind, label, types) in Live)
        {
            var found = new Dictionary<(uint Id, bool Hq), (int Count, int Stacks)>();
            foreach (var type in types)
            {
                foreach (ref readonly var item in Services.Inventory.GetInventoryItems(type))
                {
                    if (item.IsEmpty) continue;
                    var before = found.GetValueOrDefault((item.BaseItemId, item.IsHq));
                    found[(item.BaseItemId, item.IsHq)] = (before.Count + item.Quantity, before.Stacks + 1);
                }
            }

            foreach (var (key, value) in found) Add(key.Id, new Stored(kind, label, key.Hq, value.Count, value.Stacks, null));
        }

        foreach (var box in store.Boxes.Values)
            foreach (var (id, count) in box.Items)
                Add(id % HqOffset, new Stored(box.Kind, box.Kind == PlaceKind.Market ? $"{box.Name} (on sale)" : box.Name, id >= HqOffset, count, 0, box.Seen));
        foreach (var id in store.Dresser) Add(id, new Stored(PlaceKind.Dresser, "Glamour Dresser", false, 1, 0, null));
        foreach (var id in store.Armoire) Add(id, new Stored(PlaceKind.Armoire, "Armoire", false, 1, 0, null));
        return result;
    }

    /// <summary>Objets utilisés par une tenue enregistrée (gear set) : à ne jamais proposer de ranger.</summary>
    public static unsafe HashSet<uint> InGearSets()
    {
        var used = new HashSet<uint>();
        var module = RaptureGearsetModule.Instance();
        if (module == null) return used;
        for (var i = 0; i < module->Entries.Length; i++)
        {
            if (!module->IsValidGearset(i)) continue;
            var set = module->GetGearset(i);
            if (set == null) continue;
            foreach (ref var item in set->Items)
                if (item.ItemId != 0)
                    used.Add(item.ItemId % HqOffset);
        }

        return used;
    }

    /// <summary>Quantité possédée d'une monnaie ou d'un objet d'échange, sacs compris.</summary>
    public static unsafe long CountOf(uint item)
    {
        if (item == Gil) return GameData.Gil;
        var manager = InventoryManager.Instance();
        if (manager == null) return 0;
        if (item == Seals)
        {
            var player = PlayerState.Instance();
            return player == null || player->GrandCompany == 0 ? 0 : manager->GetCompanySeals(player->GrandCompany);
        }

        // Certaines monnaies ont leur propre compteur, hors de l'inventaire.
        var currencies = CurrencyManager.Instance();
        if (currencies != null && currencies->HasItem(item)) return currencies->GetItemCount(item);
        return manager->GetInventoryItemCount(item) + (long)manager->GetInventoryItemCount(item, true);
    }

    /// <summary>Vrai si le personnage possède cette pièce, où qu'elle soit (hors objets mis en vente).</summary>
    public static bool Has(CharacterStore store, uint item) =>
        store.Dresser.Contains(item) || store.Armoire.Contains(item) || CountOf(item) > 0
        || store.Boxes.Values.Any(b => b.Kind != PlaceKind.Market && (b.Items.ContainsKey(item) || b.Items.ContainsKey(item + HqOffset)));

    /// <summary>Objets retenus dans la sacoche et chez les servants.</summary>
    public static IEnumerable<uint> Kept(CharacterStore store) =>
        store.Boxes.Values.Where(b => b.Kind != PlaceKind.Market).SelectMany(b => b.Items.Keys).Select(id => id % HqOffset);
}
