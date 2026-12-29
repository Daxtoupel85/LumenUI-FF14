using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Utility;
using Lumina.Excel.Sheets;
using LumenUI.Core;

namespace LumenUI.Modules;

/// <summary>Suivi des collections : ce qui manque, où l'obtenir, et l'essayage des tenues.</summary>
public sealed class CollectionWindow
{
    private enum Filter { All, Missing, Owned, Wished }

    private static readonly (CollectionKind Kind, string Label)[] Kinds =
    [
        (CollectionKind.Outfit, "Outfits"),
        (CollectionKind.Piece, "Gear"),
        (CollectionKind.Mount, "Mounts"),
        (CollectionKind.Minion, "Minions"),
        (CollectionKind.Ornament, "Accessories"),
        (CollectionKind.Glasses, "Facewear"),
        (CollectionKind.Emote, "Emotes"),
        (CollectionKind.Orchestrion, "Orchestrion"),
        (CollectionKind.Card, "Cards"),
    ];

    private static readonly string[] FilterLabels = ["All", "Missing", "Owned", "Wish list"];
    // Dans l'ordre de PieceSlot, après « All slots ».
    private static readonly string[] SlotLabels =
        ["All slots", "Main Hand", "Off Hand", "Head", "Body", "Hands", "Legs", "Feet", "Earrings", "Necklace", "Bracelets", "Ring"];
    private const double BudgetMs = 4;
    private const int MaxSources = 12;

    private readonly Collectibles data = new();
    private IEnumerator<bool>? work;
    private bool started, ready;
    private CollectionKind kind = CollectionKind.Outfit;
    private Filter filter = Filter.All;
    private int slot; // 0 : tous
    private int job; // 0 : tous
    private (uint Id, string Name)[] jobs = [];
    private string[] jobLabels = [];
    private HashSet<uint> jobCategories = []; // ce que le job choisi peut porter
    private string search = "";
    private Collectible? selected;
    private uint selectedPiece;
    private List<Collectible> shown = [];
    private Dictionary<CollectionKind, int> counts = [];
    private long nextOwned, nextRemember;
    private (CollectionKind Kind, uint Id)? wanted; // élément à montrer dès que sa liste est prête

    public bool Open;

    /// <summary>Suit la commode et l'armoire même fenêtre fermée : le jeu ne les garde que tant qu'on reste sur place.</summary>
    public void Update()
    {
        FittingRoom.Update();
        var now = Environment.TickCount64;
        if (!Theme.Cfg.CollectionsEnabled || now < nextRemember || !Services.Player.IsLoaded) return;
        nextRemember = now + 2000;
        data.Remember(Theme.Cfg.Character(Services.Player.ContentId));
    }

    private static CharacterStore Store => Theme.Cfg.Character(Services.Player.ContentId);

    /// <summary>Ouvre la fenêtre sur une envie.</summary>
    public void Show(Wish wish)
    {
        (Open, kind, filter, slot, job, search, selected) = (true, wish.Kind, Filter.All, 0, 0, "", null);
        wanted = (wish.Kind, wish.Id);
        nextOwned = 0;
    }

    private void Prepare()
    {
        if (!started)
        {
            started = true;
            work = data.Build().GetEnumerator();
        }

        if (work != null)
        {
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalMilliseconds < BudgetMs)
            {
                if (work.MoveNext())
                {
                    if (work.Current) continue;
                    break; // un fichier se charge : la suite à la prochaine image
                }

                work = null;
                ready = true;
                if (Services.Player.IsLoaded) Wishes.Refresh(Store, data);
                break;
            }
        }

        var now = Environment.TickCount64;
        if (now < nextOwned || !Services.Player.IsLoaded) return;
        nextOwned = now + (ready ? 3000 : 500);
        data.RefreshOwned(Theme.Cfg.Character(Services.Player.ContentId));
        counts = Kinds.ToDictionary(k => k.Kind, k => data.Of(k.Kind).Count(c => c.Owned));
        Apply();
        if (wanted is not { } target || data.Of(target.Kind).Find(c => c.Id == target.Id) is not { } found) return;
        wanted = null;
        Select(found);
    }

    private void Apply()
    {
        var query = search.Trim();
        shown = data.Of(kind)
            .Where(c => filter switch
            {
                Filter.Missing => !c.Owned,
                Filter.Owned => c.Owned,
                Filter.Wished => Wishes.Find(Store, c.Kind, c.Id) != null,
                _ => true,
            })
            .Where(c => kind != CollectionKind.Piece || slot == 0 || (int)c.Slot == slot - 1)
            .Where(c => kind != CollectionKind.Piece || job == 0 || jobCategories.Contains(c.JobCategory))
            .Where(c => query.Length == 0 || InventoryWindow.Contains(c.Name, query))
            .ToList();
    }

    public void Draw()
    {
        if (!Open || !Theme.Cfg.CollectionsEnabled || !LateServices.Ready) return;
        Prepare();
        var s = Theme.Scale;
        ImGui.SetNextWindowSize(new Vector2(860, 580) * s, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(700, 380) * s, new Vector2(2400, 2000) * s);
        if (ImGui.Begin("Collections##lumen_collections", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            Theme.Header("Collections", ready ? null : "looking up sources...", ref Open);
            if (ImGui.BeginChild("##kinds", new Vector2(150 * s, 0))) DrawKinds();
            ImGui.EndChild();
            ImGui.SameLine(0, 10 * s);
            if (ImGui.BeginChild("##list", new Vector2(-300 * s, 0))) DrawList();
            ImGui.EndChild();
            ImGui.SameLine(0, 10 * s);
            if (ImGui.BeginChild("##detail", Vector2.Zero)) DrawDetail();
            ImGui.EndChild();
        }

        ImGui.End();
    }

    private void DrawKinds()
    {
        var s = Theme.Scale;
        foreach (var (value, label) in Kinds)
        {
            var total = data.Of(value).Count;
            var owned = counts.GetValueOrDefault(value);
            var min = ImGui.GetCursorScreenPos();
            var size = new Vector2(ImGui.GetContentRegionAvail().X, 2 * ImGui.GetTextLineHeight() + 12 * s);
            if (ImGui.InvisibleButton($"##kind{value}", size))
            {
                kind = value;
                selected = null;
                Apply();
            }

            var dl = ImGui.GetWindowDrawList();
            var max = min + size;
            var active = value == kind;
            dl.AddRectFilled(min, max, Theme.U32(active ? Theme.Alpha(Theme.Cfg.Accent, 0.30f) : ImGui.IsItemHovered() ? Theme.Alpha(Theme.Cfg.Accent, 0.14f) : Theme.Panel));
            dl.AddRect(min, max, Theme.U32(active ? Theme.Cfg.Accent : Theme.Border));
            dl.AddText(min + new Vector2(8, 4) * s, Theme.U32(Theme.Text), label);
            dl.AddText(min + new Vector2(8 * s, 5 * s + ImGui.GetTextLineHeight()), Theme.U32(Theme.Muted), $"{owned} / {total}");
            if (total > 0)
            {
                var y = max.Y - 3 * s;
                dl.AddRectFilled(new Vector2(min.X + 1, y), new Vector2(min.X + 1 + (size.X - 2) * owned / total, max.Y - 1), Theme.U32(Theme.Cfg.Accent));
            }
        }
    }

    private void DrawList()
    {
        var s = Theme.Scale;
        var combo = 110 * s;
        ImGui.SetNextItemWidth(Math.Max(80 * s, ImGui.GetContentRegionAvail().X - combo - 6 * s));
        if (ImGui.InputTextWithHint("##search", "Search by name", ref search, 64)) Apply();
        ImGui.SameLine(0, 6 * s);
        ImGui.SetNextItemWidth(combo);
        var current = (int)filter;
        if (ImGui.Combo("##filter", ref current, FilterLabels, FilterLabels.Length))
        {
            filter = (Filter)current;
            Apply();
        }

        if (kind == CollectionKind.Piece)
        {
            if (jobs.Length == 0)
            {
                jobs = GameData.Jobs();
                jobLabels = [.. jobs.Select(j => j.Name).Prepend("All jobs")];
            }

            ImGui.SetNextItemWidth((ImGui.GetContentRegionAvail().X - 6 * s) / 2);
            if (ImGui.Combo("##job", ref job, jobLabels, jobLabels.Length))
            {
                jobCategories = job == 0 ? [] : GameData.CategoriesOf(jobs[job - 1].Id);
                Apply();
            }

            ImGui.SameLine(0, 6 * s);
            ImGui.SetNextItemWidth(-1);
            if (ImGui.Combo("##slot", ref slot, SlotLabels, SlotLabels.Length)) Apply();
        }

        if (ImGui.BeginChild("##grid", Vector2.Zero))
        {
            if (shown.Count == 0) ImGui.TextColored(Theme.Muted, "Nothing to show here.");
            else DrawGrid(kind == CollectionKind.Orchestrion);
        }

        ImGui.EndChild();
    }

    /// <summary>Seules les cases visibles sont dessinées : certaines listes dépassent mille éléments.</summary>
    private void DrawGrid(bool rows)
    {
        var s = Theme.Scale;
        var gap = 5 * s;
        var avail = ImGui.GetContentRegionAvail().X;
        var size = rows ? new Vector2(avail, 26 * s) : new Vector2(48 * s);
        var columns = rows ? 1 : Math.Max(1, (int)((avail + gap) / (size.X + gap)));
        var step = size + new Vector2(gap);
        var lines = (shown.Count + columns - 1) / columns;
        var first = Math.Clamp((int)(ImGui.GetScrollY() / step.Y) - 1, 0, Math.Max(0, lines - 1));
        var last = Math.Min(lines, first + (int)(ImGui.GetWindowHeight() / step.Y) + 4);
        var start = ImGui.GetCursorPos();
        for (var i = first * columns; i < Math.Min(shown.Count, last * columns); i++)
        {
            ImGui.SetCursorPos(start + new Vector2(i % columns, i / columns) * step);
            DrawCell(shown[i], size, rows);
        }

        ImGui.SetCursorPos(start + new Vector2(0, lines * step.Y));
        ImGui.Dummy(Vector2.One);
    }

    private void DrawCell(Collectible c, Vector2 size, bool row)
    {
        var s = Theme.Scale;
        var min = ImGui.GetCursorScreenPos();
        var max = min + size;
        if (ImGui.InvisibleButton($"##c{c.Id}", size)) Select(c);
        var hovered = ImGui.IsItemHovered();
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(min, max, Theme.U32(Theme.Panel));
        if (row)
        {
            dl.PushClipRect(min, max, true);
            dl.AddText(min + new Vector2(8 * s, (size.Y - ImGui.GetTextLineHeight()) / 2), Theme.U32(c.Owned ? Theme.Text : Theme.Muted), c.Name);
            dl.PopClipRect();
        }
        else
        {
            Theme.Icon(dl, c.Icon, false, min + Vector2.One, max - Vector2.One, 0, c.Owned ? 1f : 0.38f);
            if (c.Pieces.Length > 0 && !c.Owned && c.OwnedPieces > 0)
            {
                var text = $"{c.OwnedPieces}/{c.Pieces.Length}";
                Theme.ShadowText(dl, max - ImGui.CalcTextSize(text) - new Vector2(3, 1) * s, Theme.Text, text);
            }
        }

        var frame = c == selected ? Theme.Text : hovered || c.Owned ? Theme.Cfg.Accent : Theme.Border;
        dl.AddRect(min, max, Theme.U32(frame), 0, ImDrawFlags.None, c == selected ? 2f : 1f);
        if (hovered && !row) ImGui.SetTooltip(c.Name);
    }

    private void Select(Collectible c)
    {
        selected = c;
        // La première pièce manquante est celle qu'on cherche le plus souvent.
        selectedPiece = c.Pieces.FirstOrDefault(p => !data.OwnedItems.Contains(p), c.Pieces.FirstOrDefault());
    }

    private void DrawDetail()
    {
        if (selected is not { } c)
        {
            ImGui.TextWrapped("Select something to see where to get it.");
            if (kind is not (CollectionKind.Outfit or CollectionKind.Piece)) return;
            ImGui.Spacing();
            ImGui.PushStyleColor(ImGuiCol.Text, Theme.Muted);
            ImGui.TextWrapped("For gear, open your Glamour Dresser and Armoire once: LumenUI remembers what they hold.");
            ImGui.PopStyleColor();
            return;
        }

        var s = Theme.Scale;
        ImGui.PushTextWrapPos(0);
        ImGui.TextColored(Theme.Cfg.Accent, c.Name);
        ImGui.PopTextWrapPos();
        ImGui.TextColored(Theme.Muted, c.Owned ? "Owned" : c.OwnedPieces > 0 ? $"{c.OwnedPieces} of {c.Pieces.Length} pieces" : "Missing");
        ImGui.Dummy(new Vector2(0, 2 * s));
        var wished = Wishes.Find(Store, c.Kind, c.Id) != null;
        if ((wished || !c.Owned) && ImGui.Button(wished ? "Remove from wish list" : "Add to wish list"))
        {
            Wishes.Toggle(Store, c, data);
            if (filter == Filter.Wished) Apply();
        }


        if (c.Kind == CollectionKind.Piece)
        {
            if (Services.Data.GetExcelSheet<Item>().GetRowOrDefault(c.Id) is { } gear)
            {
                ImGui.TextColored(Theme.Muted, $"{SlotLabels[(int)c.Slot + 1]}  -  Lv. {gear.LevelEquip}, item level {gear.LevelItem.RowId}");
                ImGui.PushStyleColor(ImGuiCol.Text, Theme.Muted);
                ImGui.TextWrapped(gear.ClassJobCategory.ValueNullable?.Name.ExtractText() ?? "");
                ImGui.PopStyleColor();
            }

            if (ImGui.Button("Try this piece")) FittingRoom.Try(c.Pieces);
            ImGui.Dummy(new Vector2(0, 4 * s));
        }
        else if (c.Pieces.Length > 0)
        {
            if (ImGui.Button("Try outfit")) FittingRoom.Try(c.Pieces);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("The whole outfit");
            ImGui.SameLine(0, 6 * s);
            if (ImGui.Button("Try this piece") && selectedPiece != 0) FittingRoom.Try(selectedPiece);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Only the piece selected below");
            ImGui.Dummy(new Vector2(0, 2 * s));
            foreach (var piece in c.Pieces) DrawPiece(piece);
            ImGui.Dummy(new Vector2(0, 4 * s));
        }

        Theme.Section("Where to get it");
        IEnumerable<uint> items = c.Pieces.Length > 0 ? [selectedPiece] : c.Items;
        var sources = c.Direct.Concat(items.SelectMany(i => data.Sources.For(i))).ToList();
        var lines = 0;
        var seen = new HashSet<string>();
        foreach (var source in sources) DrawSource(source, seen, ref lines);
        if (seen.Count > lines) ImGui.TextColored(Theme.Muted, $"and {seen.Count - lines} more");
        if (lines > 0) return;
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Muted);
        ImGui.TextWrapped(ready
            ? "The game data does not say: probably a dungeon, trial, raid, past event or the online store."
            : "Searching...");
        ImGui.PopStyleColor();
        var item = items.FirstOrDefault();
        if (item != 0 && ImGui.Button("Look up on Garland Tools")) Util.OpenLink($"https://www.garlandtools.org/db/#item/{item}");
    }

    private void DrawPiece(uint id)
    {
        if (Services.Data.GetExcelSheet<Item>().GetRowOrDefault(id) is not { } item) return;
        var s = Theme.Scale;
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, 28 * s);
        var max = min + size;
        if (ImGui.InvisibleButton($"##piece{id}", size)) selectedPiece = id;
        var owned = data.OwnedItems.Contains(id);
        var dl = ImGui.GetWindowDrawList();
        if (id == selectedPiece || ImGui.IsItemHovered())
            dl.AddRectFilled(min, max, Theme.U32(Theme.Alpha(Theme.Cfg.Accent, id == selectedPiece ? 0.25f : 0.12f)));
        Theme.Icon(dl, item.Icon, false, min + new Vector2(2 * s), min + new Vector2(26 * s), 0, owned ? 1f : 0.4f);
        dl.PushClipRect(min, max, true);
        dl.AddText(min + new Vector2(34 * s, (size.Y - ImGui.GetTextLineHeight()) / 2), Theme.U32(owned ? Theme.Text : Theme.Muted), item.Name.ExtractText());
        dl.PopClipRect();
    }

    private void DrawSource(Source source, HashSet<string> seen, ref int lines)
    {
        var vendors = source.Shop == 0 ? [] : data.Sources.Vendors(source.Shop);
        if (vendors.Count == 0)
        {
            // Une boutique sans vendeur connu n'est plus forcément ouverte : on le précise.
            var text = source.Shop == 0 ? source.Text : $"{source.Text} (unknown vendor)";
            DrawPlace(text, null, source.Place, seen, ref lines);
            return;
        }

        foreach (var npc in vendors)
        {
            var name = Services.Data.GetExcelSheet<ENpcResident>().GetRowOrDefault(npc)?.Singular.ExtractText();
            DrawPlace(source.Text, name, data.Sources.PlaceOf(npc), seen, ref lines);
        }
    }

    private static void DrawPlace(string text, string? npc, Place? place, HashSet<string> seen, ref int lines)
    {
        if (!seen.Add($"{text}|{npc}|{place?.Zone}") || lines >= MaxSources) return;
        lines++;
        ImGui.TextWrapped(text);
        if (npc != null) ImGui.TextColored(Theme.Muted, npc);
        if (place != null)
        {
            var x = place.Coordinates.X.ToString("0.0", CultureInfo.InvariantCulture);
            var y = place.Coordinates.Y.ToString("0.0", CultureInfo.InvariantCulture);
            if (ImGui.Button($"{place.Zone}  ({x}, {y})##place{lines}")) Services.Gui.OpenMapWithMapLink(place.Territory, place.Map, place.Position);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Show on the game map");
        }

        ImGui.Dummy(new Vector2(0, 4 * Theme.Scale));
    }
}
