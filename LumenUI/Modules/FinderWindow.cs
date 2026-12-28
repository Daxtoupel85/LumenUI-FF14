using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Lumina.Excel.Sheets;
using LumenUI.Core;

namespace LumenUI.Modules;

/// <summary>Où est chaque objet, et ce qui pourrait être rangé. Lecture seule : c'est le joueur qui range.</summary>
public sealed class FinderWindow
{
    private enum Tab { Find, Tidy }

    private sealed record Entry(ItemInfo Item, List<Stored> Places, int Total, string Summary);

    private sealed record Advice(ItemInfo Item, string Text, string Detail);

    private static readonly string[] PlaceLabels =
        ["Everywhere", "Bags", "Armoury Chest", "Equipped", "Crystals", "Saddlebag", "Glamour Dresser", "Armoire", "Retainers", "On sale"];

    private Tab tab = Tab.Find;
    private string search = "";
    private int place; // 0 : partout, sinon PlaceKind + 1
    private List<Entry> entries = [];
    private List<Entry> shown = [];
    private List<(string Title, string Hint, List<Advice> Lines)> tidy = [];
    private List<string> unseen = [];
    private HashSet<uint>? armoireItems;
    private long nextRefresh;

    public bool Open;

    public void Invalidate() => nextRefresh = 0;

    /// <summary>Ouvre la fenêtre sur une recherche.</summary>
    public void Find(string text)
    {
        (Open, tab, search, place) = (true, Tab.Find, text, 0);
        Apply();
    }

    private void Refresh()
    {
        var now = Environment.TickCount64;
        if (now < nextRefresh || !Services.Player.IsLoaded) return;
        nextRefresh = now + 2000;
        var store = Theme.Cfg.Character(Services.Player.ContentId);
        var list = new List<Entry>();
        foreach (var (id, places) in Storage.Index(store))
        {
            if (Storage.Info(id) is not { } item) continue;
            var ordered = places.OrderBy(p => p.Kind).ThenBy(p => p.Label, StringComparer.Ordinal).ThenBy(p => p.Hq).ToList();
            list.Add(new Entry(item, ordered, ordered.Sum(p => p.Count), string.Join("  -  ", ordered.Select(Describe))));
        }

        entries = list.OrderBy(e => e.Item.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var seen = store.Boxes.Values.Where(b => b.Kind == PlaceKind.Retainer).Select(b => b.Name).ToHashSet();
        unseen = store.Retainers.Select(r => r.Name).Where(n => !seen.Contains(n)).ToList();
        if (!store.Boxes.Values.Any(b => b.Kind == PlaceKind.Saddlebag)) unseen.Insert(0, "Saddlebag");
        tidy = FindTidy();
        Apply();
    }

    private void Apply()
    {
        var query = search.Trim();
        shown = entries
            .Where(e => place == 0 || e.Places.Any(p => (int)p.Kind == place - 1))
            .Where(e => query.Length == 0 || InventoryWindow.Contains(e.Item.Name, query))
            .ToList();
    }

    private static string Describe(Stored p) =>
        p.Count > 1 ? FormattableString.Invariant($"{p.Label}{(p.Hq ? " HQ" : "")} x{p.Count:N0}") : p.Label + (p.Hq ? " HQ" : "");

    private static bool AtHand(Stored p) => p.Kind is PlaceKind.Bags or PlaceKind.Armoury;

    private List<(string, string, List<Advice>)> FindTidy()
    {
        armoireItems ??= Services.Data.GetExcelSheet<Cabinet>().Where(r => r.Item.RowId != 0).Select(r => r.Item.RowId).ToHashSet();
        var sets = Storage.InGearSets();
        List<Advice> merge = [], elsewhere = [], stored = [], armoire = [], twins = [];
        foreach (var e in entries)
        {
            var hand = e.Places.Where(AtHand).ToList();
            if (hand.Count == 0) continue;
            var bags = hand.Where(p => p.Kind == PlaceKind.Bags).ToList();
            if (e.Item.StackSize > 1 && bags.Count > 0)
            {
                // Les piles HQ et normales ne se mélangent pas.
                var size = (int)e.Item.StackSize;
                var freed = bags.Sum(p => p.Stacks - (p.Count + size - 1) / size);
                if (freed > 0) merge.Add(new Advice(e.Item, freed == 1 ? "frees 1 slot" : $"frees {freed} slots", e.Summary));
                var others = e.Places.Where(p => p.Kind is PlaceKind.Saddlebag or PlaceKind.Retainer).ToList();
                if (others.Count > 0) elsewhere.Add(new Advice(e.Item, string.Join(", ", others.Select(p => p.Label).Distinct()), e.Summary));
            }

            if (!e.Item.IsGear || sets.Contains(e.Item.Id)) continue;
            var known = e.Places.FirstOrDefault(p => p.Kind is PlaceKind.Dresser or PlaceKind.Armoire);
            if (known != null) stored.Add(new Advice(e.Item, known.Label, e.Summary));
            else if (armoireItems.Contains(e.Item.Id)) armoire.Add(new Advice(e.Item, "", e.Summary));
            var copies = hand.Sum(p => p.Count);
            if (copies > 1) twins.Add(new Advice(e.Item, $"x{copies}", e.Summary));
        }

        return new List<(string, string, List<Advice>)>
        {
            ("Split stacks in your bags", "Stack them together to free slots.", merge),
            ("Also stored elsewhere", "You already keep some of these in another place.", elsewhere),
            ("Appearance already saved", "Already in your Glamour Dresser or Armoire. Not used by a gear set.", stored),
            ("Can go in the Armoire", "Check the piece is still eligible: dyed or melded gear may be refused.", armoire),
            ("Duplicate gear", "Several copies at hand. Not used by a gear set.", twins),
        }.Where(g => g.Item3.Count > 0).ToList();
    }

    public void Draw()
    {
        if (!Open || !Theme.Cfg.FinderEnabled) return;
        Refresh();
        var s = Theme.Scale;
        ImGui.SetNextWindowSize(new Vector2(520, 560) * s, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(380, 280) * s, new Vector2(1600, 2000) * s);
        if (ImGui.Begin("Item Finder##lumen_finder", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            Theme.Header("Item Finder", FormattableString.Invariant($"{entries.Count:N0} different items"), ref Open);
            TabButton(Tab.Find, "Find");
            ImGui.SameLine(0, 6 * s);
            TabButton(Tab.Tidy, "Tidy up");
            if (tab == Tab.Find) DrawFind();
            else DrawTidy();
        }

        ImGui.End();
    }

    private void TabButton(Tab value, string label)
    {
        var active = value == tab;
        if (active) ImGui.PushStyleColor(ImGuiCol.Button, Theme.Alpha(Theme.Cfg.Accent, 0.4f));
        if (ImGui.Button(label)) tab = value;
        if (active) ImGui.PopStyleColor();
    }

    private void DrawFind()
    {
        var s = Theme.Scale;
        var combo = 150 * s;
        ImGui.SetNextItemWidth(Math.Max(80 * s, ImGui.GetContentRegionAvail().X - combo - 6 * s));
        if (ImGui.InputTextWithHint("##search", "Search by name", ref search, 64)) Apply();
        ImGui.SameLine(0, 6 * s);
        ImGui.SetNextItemWidth(combo);
        if (ImGui.Combo("##place", ref place, PlaceLabels, PlaceLabels.Length)) Apply();
        if (unseen.Count > 0)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Theme.Muted);
            ImGui.TextWrapped($"Open once to include: {string.Join(", ", unseen)}.");
            ImGui.PopStyleColor();
        }

        if (ImGui.BeginChild("##results", Vector2.Zero))
        {
            if (shown.Count == 0) ImGui.TextColored(Theme.Muted, search.Trim().Length > 0 ? $"No item matches \"{search.Trim()}\"." : "Nothing to show here.");
            else DrawRows();
        }

        ImGui.EndChild();
    }

    /// <summary>Seules les lignes visibles sont dessinées : un personnage peut avoir plusieurs milliers d'objets.</summary>
    private void DrawRows()
    {
        var step = RowHeight + 4 * Theme.Scale;
        var first = Math.Clamp((int)(ImGui.GetScrollY() / step) - 1, 0, Math.Max(0, shown.Count - 1));
        var last = Math.Min(shown.Count, first + (int)(ImGui.GetWindowHeight() / step) + 4);
        var start = ImGui.GetCursorPos();
        for (var i = first; i < last; i++)
        {
            ImGui.SetCursorPos(start + new Vector2(0, i * step));
            var e = shown[i];
            if (Row($"##f{e.Item.Id}", e.Item, e.Total > 1 ? "x" + e.Total.ToString("N0", CultureInfo.InvariantCulture) : "", e.Summary)) Tooltip(e);
        }

        ImGui.SetCursorPos(start + new Vector2(0, shown.Count * step));
        ImGui.Dummy(Vector2.One);
    }

    private static float RowHeight => 2 * ImGui.GetTextLineHeight() + 8 * Theme.Scale;

    /// <summary>Icône, nom, valeur à droite et détail dessous ; renvoie vrai si la ligne est survolée.</summary>
    private static bool Row(string id, ItemInfo item, string value, string detail)
    {
        var s = Theme.Scale;
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), RowHeight);
        var max = min + size;
        ImGui.InvisibleButton(id, size);
        var hovered = ImGui.IsItemHovered();
        if (ImGui.BeginPopupContextItem(id + "_menu"))
        {
            if (ImGui.MenuItem("Copy name")) ImGui.SetClipboardText(item.Name);
            ImGui.EndPopup();
            hovered = false;
        }

        var dl = ImGui.GetWindowDrawList();
        var side = size.Y - 4 * s;
        var icon = min + new Vector2(2 * s);
        dl.AddRectFilled(min, max, Theme.U32(hovered ? Theme.Alpha(Theme.Cfg.Accent, 0.12f) : Theme.Panel));
        Theme.Icon(dl, item.Icon, false, icon, icon + new Vector2(side));
        dl.AddRect(icon, icon + new Vector2(side), Theme.U32(Theme.Rarity(item.Rarity)));
        var width = ImGui.CalcTextSize(value).X;
        var x = icon.X + side + 9 * s;
        dl.PushClipRect(min, new Vector2(max.X - width - 14 * s, max.Y), true);
        dl.AddText(new Vector2(x, min.Y + 3 * s), Theme.U32(Theme.Text), item.Name);
        dl.PopClipRect();
        dl.AddText(new Vector2(max.X - width - 7 * s, min.Y + 3 * s), Theme.U32(Theme.Text), value);
        dl.PushClipRect(min, max - new Vector2(7 * s, 0), true);
        dl.AddText(new Vector2(x, min.Y + 5 * s + ImGui.GetTextLineHeight()), Theme.U32(Theme.Muted), detail);
        dl.PopClipRect();
        return hovered;
    }

    private static void Tooltip(Entry e)
    {
        ImGui.BeginTooltip();
        ImGui.TextColored(Theme.Rarity(e.Item.Rarity), e.Item.Name);
        foreach (var p in e.Places)
        {
            ImGui.TextUnformatted(Describe(p));
            if (p.Seen is not { } seen) continue;
            ImGui.SameLine();
            ImGui.TextColored(Theme.Muted, Age(DateTime.UtcNow - seen));
        }

        ImGui.EndTooltip();
    }

    private static string Age(TimeSpan t) =>
        t.TotalDays >= 2 ? $"seen {(int)t.TotalDays} days ago" : t.TotalHours >= 2 ? $"seen {(int)t.TotalHours} hours ago" : t.TotalMinutes >= 2 ? $"seen {(int)t.TotalMinutes} min ago" : "just seen";

    private void DrawTidy()
    {
        var s = Theme.Scale;
        if (ImGui.BeginChild("##tidy", Vector2.Zero))
        {
            if (tidy.Count == 0) ImGui.TextColored(Theme.Muted, "Nothing to tidy up. Well done!");
            for (var g = 0; g < tidy.Count; g++)
            {
                var (title, hint, lines) = tidy[g];
                Theme.Section(title, lines.Count.ToString());
                ImGui.PushStyleColor(ImGuiCol.Text, Theme.Muted);
                ImGui.TextWrapped(hint);
                ImGui.PopStyleColor();
                foreach (var line in lines)
                {
                    Row($"##t{g}_{line.Item.Id}", line.Item, line.Text, line.Detail);
                    ImGui.Dummy(new Vector2(0, 0));
                }

                ImGui.Dummy(new Vector2(0, 6 * s));
            }
        }

        ImGui.EndChild();
    }
}
