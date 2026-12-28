using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Inventory;
using Dalamud.Interface;
using LumenUI.Core;

namespace LumenUI.Modules;

public sealed class InventoryWindow
{
    private enum Tab { Bags, Armoury, Saddlebag, Crystals }

    private static readonly (Tab Tab, string Label, GameInventoryType[] Containers)[] Tabs =
    [
        (Tab.Bags, "Bags", [GameInventoryType.Inventory1, GameInventoryType.Inventory2, GameInventoryType.Inventory3, GameInventoryType.Inventory4]),
        (Tab.Armoury, "Armoury",
        [
            GameInventoryType.ArmoryMainHand, GameInventoryType.ArmoryOffHand, GameInventoryType.ArmoryHead, GameInventoryType.ArmoryBody,
            GameInventoryType.ArmoryHands, GameInventoryType.ArmoryLegs, GameInventoryType.ArmoryFeets, GameInventoryType.ArmoryEar,
            GameInventoryType.ArmoryNeck, GameInventoryType.ArmoryWrist, GameInventoryType.ArmoryRings, GameInventoryType.ArmorySoulCrystal,
        ]),
        (Tab.Saddlebag, "Saddlebag", [GameInventoryType.SaddleBag1, GameInventoryType.SaddleBag2, GameInventoryType.PremiumSaddleBag1, GameInventoryType.PremiumSaddleBag2]),
        (Tab.Crystals, "Crystals", [GameInventoryType.Crystals]),
    ];

    private static readonly string[] GroupLabels = ["Simple groups", "Game categories", "By bag", "No groups"];
    private static readonly string[] SortLabels = ["Type", "Name", "Item level", "Rarity", "Quantity"];

    private Tab tab = Tab.Bags;
    private string search = "";
    private long nextRefresh;
    private int capacity;
    private List<ItemView> items = [];

    public bool Open;

    public void Invalidate() => nextRefresh = 0;

    private void Refresh()
    {
        var now = Environment.TickCount64;
        if (now < nextRefresh) return;
        nextRefresh = now + 1000;
        var list = new List<ItemView>();
        capacity = 0;
        foreach (var type in Tabs.First(t => t.Tab == tab).Containers)
        {
            var slots = Services.Inventory.GetInventoryItems(type);
            capacity += slots.Length;
            foreach (ref readonly var slot in slots)
                if (ItemView.From(slot) is { } view)
                    list.Add(view);
        }

        items = list;
    }

    public void Draw()
    {
        var cfg = Theme.Cfg;
        if (!Open || !cfg.InventoryEnabled) return;
        Refresh();
        var s = Theme.Scale;
        ImGui.SetNextWindowSize(new Vector2(560, 620) * s, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(400, 300) * s, new Vector2(2000, 2000) * s);
        // Identifiant jamais affiché, gardé tel quel pour ne pas perdre la place de la fenêtre.
        if (ImGui.Begin("Inventaire##lumen_inventory", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            var detail = tab == Tab.Crystals || capacity == 0 ? null : $"{items.Count} / {capacity}";
            Theme.Header("Inventory", detail, ref Open);
            DrawTabs();
            DrawFilters(cfg);
            var footer = ImGui.GetTextLineHeightWithSpacing() + 6 * s;
            if (ImGui.BeginChild("##items", new Vector2(0, -footer)))
                DrawItems(cfg);
            ImGui.EndChild();
            DrawFooter();
        }

        ImGui.End();
    }

    private void DrawTabs()
    {
        foreach (var (value, label, _) in Tabs)
        {
            var active = value == tab;
            if (active) ImGui.PushStyleColor(ImGuiCol.Button, Theme.Alpha(Theme.Cfg.Accent, 0.4f));
            if (ImGui.Button(label) && !active)
            {
                tab = value;
                Invalidate();
                Refresh();
            }

            if (active) ImGui.PopStyleColor();
            ImGui.SameLine(0, 6 * Theme.Scale);
        }

        ImGui.NewLine();
    }

    private void DrawFilters(Config cfg)
    {
        var s = Theme.Scale;
        var combo = 145 * s;
        ImGui.SetNextItemWidth(Math.Max(100 * s, ImGui.GetContentRegionAvail().X - 2 * (combo + 6 * s)));
        ImGui.InputTextWithHint("##search", "Search by name or type", ref search, 64);
        ImGui.SameLine(0, 6 * s);
        ImGui.SetNextItemWidth(combo);
        var group = (int)cfg.Grouping;
        if (ImGui.Combo("##group", ref group, GroupLabels, GroupLabels.Length))
        {
            cfg.Grouping = (GroupMode)group;
            cfg.Save();
        }

        ImGui.SameLine(0, 6 * s);
        ImGui.SetNextItemWidth(combo);
        var sort = (int)cfg.Sorting;
        if (ImGui.Combo("##sort", ref sort, SortLabels, SortLabels.Length))
        {
            cfg.Sorting = (SortMode)sort;
            cfg.Save();
        }

        ImGui.Dummy(new Vector2(0, 2 * s));
    }

    internal static bool Contains(string text, string query) =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    private void DrawItems(Config cfg)
    {
        var query = search.Trim();
        var visible = query.Length == 0 ? items : items.Where(i => Contains(i.Name, query) || Contains(i.Category, query)).ToList();
        if (visible.Count == 0)
        {
            ImGui.Spacing();
            ImGui.TextColored(Theme.Muted, query.Length > 0 ? $"No item matches \"{query}\"."
                : tab == Tab.Saddlebag ? "Nothing to show. Open your chocobo saddlebag once in game to load it."
                : "Nothing to show here.");
            return;
        }

        if (cfg.Grouping == GroupMode.None)
        {
            DrawGrid(Sort(visible, cfg.Sorting), cfg);
            return;
        }

        foreach (var g in visible.GroupBy(i => GroupOf(i, cfg.Grouping)).OrderBy(g => g.Key.Order))
        {
            Theme.Section(g.Key.Label, g.Count().ToString());
            DrawGrid(Sort(g, cfg.Sorting), cfg);
            ImGui.Dummy(new Vector2(0, 6 * Theme.Scale));
        }
    }

    private static (int Order, string Label) GroupOf(ItemView i, GroupMode mode) => mode switch
    {
        GroupMode.Detailed => (i.CategoryOrder, i.Category),
        GroupMode.Bags => ((int)i.Container, ContainerName(i.Container)),
        _ => SimpleGroup(i),
    };

    private static (int, string) SimpleGroup(ItemView i)
    {
        if (i.IsGear) return (0, "Gear");
        return i.CategoryId switch
        {
            44 or 46 => (1, "Meals and medicine"),
            58 => (2, "Materia"),
            59 => (3, "Crystals"),
            45 or (>= 47 and <= 56) => (4, "Materials"),
            57 or (>= 64 and <= 80) => (5, "Housing"),
            _ => (6, "Miscellaneous"),
        };
    }

    private static string ContainerName(GameInventoryType type) => type switch
    {
        GameInventoryType.Inventory1 => "Bag 1",
        GameInventoryType.Inventory2 => "Bag 2",
        GameInventoryType.Inventory3 => "Bag 3",
        GameInventoryType.Inventory4 => "Bag 4",
        GameInventoryType.ArmoryMainHand => "Main Hand",
        GameInventoryType.ArmoryOffHand => "Off Hand",
        GameInventoryType.ArmoryHead => "Head",
        GameInventoryType.ArmoryBody => "Body",
        GameInventoryType.ArmoryHands => "Hands",
        GameInventoryType.ArmoryLegs => "Legs",
        GameInventoryType.ArmoryFeets => "Feet",
        GameInventoryType.ArmoryEar => "Earrings",
        GameInventoryType.ArmoryNeck => "Necklace",
        GameInventoryType.ArmoryWrist => "Bracelets",
        GameInventoryType.ArmoryRings => "Rings",
        GameInventoryType.ArmorySoulCrystal => "Soul Crystals",
        GameInventoryType.SaddleBag1 => "Saddlebag 1",
        GameInventoryType.SaddleBag2 => "Saddlebag 2",
        GameInventoryType.PremiumSaddleBag1 => "Premium Saddlebag 1",
        GameInventoryType.PremiumSaddleBag2 => "Premium Saddlebag 2",
        _ => "Crystals",
    };

    private static IEnumerable<ItemView> Sort(IEnumerable<ItemView> source, SortMode mode) => mode switch
    {
        SortMode.Name => source.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase),
        SortMode.ItemLevel => source.OrderByDescending(i => i.ItemLevel).ThenBy(i => i.Name),
        SortMode.Rarity => source.OrderByDescending(i => i.Rarity).ThenByDescending(i => i.ItemLevel).ThenBy(i => i.Name),
        SortMode.Quantity => source.OrderByDescending(i => i.Quantity).ThenBy(i => i.Name),
        _ => source.OrderBy(i => i.CategoryOrder).ThenByDescending(i => i.ItemLevel).ThenBy(i => i.Name),
    };

    private static void DrawGrid(IEnumerable<ItemView> source, Config cfg)
    {
        var size = cfg.SlotSize * Theme.Scale;
        var gap = 5 * Theme.Scale;
        var columns = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + gap) / (size + gap)));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(gap));
        var n = 0;
        foreach (var item in source)
        {
            if (n++ % columns != 0) ImGui.SameLine();
            var id = $"##{(uint)item.Container}_{item.Slot}";
            var hovered = ItemView.DrawSlot(id, item, size, cfg.ShowItemLevel);
            if (ImGui.BeginPopupContextItem(id + "_menu"))
            {
                if (ImGui.MenuItem("Copy name")) ImGui.SetClipboardText(item.Name);
                ImGui.EndPopup();
            }
            else if (hovered)
            {
                item.DrawTooltip();
            }
        }

        ImGui.PopStyleVar();
    }

    private static void DrawFooter()
    {
        var p = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddLine(p, p + new Vector2(ImGui.GetContentRegionAvail().X, 0), Theme.U32(Theme.Border));
        ImGui.Dummy(new Vector2(0, 2 * Theme.Scale));
        ImGui.TextColored(Theme.Muted, "Gil");
        ImGui.SameLine();
        ImGui.TextUnformatted(GameData.Gil.ToString("N0", CultureInfo.InvariantCulture));
    }
}
