using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Inventory;
using Dalamud.Game.Player;
using Dalamud.Utility;
using Lumina.Excel.Sheets;
using LumenUI.Core;

namespace LumenUI.Modules;

public sealed class CharacterWindow(GameArt art)
{
    // L'index est celui du conteneur EquippedItems ; 5 (ceinture) n'existe plus.
    private static readonly (int Slot, string Label)[] Left =
        [(0, "Main Hand"), (2, "Head"), (3, "Body"), (4, "Hands"), (6, "Legs"), (7, "Feet")];
    private static readonly (int Slot, string Label)[] Right =
        [(1, "Off Hand"), (8, "Earrings"), (9, "Necklace"), (10, "Bracelets"), (11, "Right Ring"), (12, "Left Ring")];

    private static readonly PlayerAttribute[] Main =
        [PlayerAttribute.Strength, PlayerAttribute.Dexterity, PlayerAttribute.Vitality, PlayerAttribute.Intelligence, PlayerAttribute.Mind];
    private static readonly PlayerAttribute[] Offensive =
        [PlayerAttribute.CriticalHit, PlayerAttribute.Determination, PlayerAttribute.DirectHitRate, PlayerAttribute.SkillSpeed, PlayerAttribute.SpellSpeed];
    private static readonly PlayerAttribute[] Defensive =
        [PlayerAttribute.Defense, PlayerAttribute.MagicDefense, PlayerAttribute.Tenacity, PlayerAttribute.Piety];
    private static readonly PlayerAttribute[] Crafter =
        [PlayerAttribute.Craftsmanship, PlayerAttribute.Control, PlayerAttribute.CraftingPoints];
    private static readonly PlayerAttribute[] Gatherer =
        [PlayerAttribute.Gathering, PlayerAttribute.Perception, PlayerAttribute.GatheringPoints];

    private readonly ItemView?[] gear = new ItemView?[14];
    private long nextRefresh;

    public bool Open;

    public void Invalidate() => nextRefresh = 0;

    private void Refresh()
    {
        var now = Environment.TickCount64;
        if (now < nextRefresh) return;
        nextRefresh = now + 1000;
        Array.Clear(gear);
        foreach (ref readonly var item in Services.Inventory.GetInventoryItems(GameInventoryType.EquippedItems))
            if (item.InventorySlot < gear.Length)
                gear[item.InventorySlot] = ItemView.From(item);
    }

    /// <summary>Moyenne sur 12 emplacements ; une arme à deux mains compte double.</summary>
    private int AverageItemLevel()
    {
        long total = Left.Concat(Right).Sum(s => (long)(gear[s.Slot]?.ItemLevel ?? 0));
        if (gear[0] is { TwoHanded: true } weapon && gear[1] == null) total += weapon.ItemLevel;
        return (int)(total / 12);
    }

    public void Draw()
    {
        if (!Open || !Theme.Cfg.CharacterEnabled) return;
        var s = Theme.Scale;
        ImGui.SetNextWindowSize(new Vector2(760, 510) * s, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(660, 420) * s, new Vector2(2000, 2000) * s);
        // Identifiant jamais affiché, gardé tel quel pour ne pas perdre la place de la fenêtre.
        if (ImGui.Begin("Personnage##lumen_character", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse))
        {
            var player = Services.Player;
            if (!player.IsLoaded)
            {
                Theme.Header("Character", null, ref Open);
                ImGui.TextColored(Theme.Muted, "Log in with a character to see its sheet.");
            }
            else
            {
                Refresh();
                var job = player.ClassJob.ValueNullable;
                Theme.Header(player.CharacterName, $"{job?.Name.ExtractText()} Lv. {player.Level}  -  {player.HomeWorld.ValueNullable?.Name.ExtractText()}", ref Open);
                if (ImGui.BeginTable("##layout", 3, ImGuiTableFlags.SizingStretchProp))
                {
                    ImGui.TableSetupColumn("##l", ImGuiTableColumnFlags.None, 1f);
                    ImGui.TableSetupColumn("##r", ImGuiTableColumnFlags.None, 1f);
                    ImGui.TableSetupColumn("##stats", ImGuiTableColumnFlags.None, 0.95f);
                    ImGui.TableNextColumn();
                    foreach (var (slot, label) in Left) DrawGear(slot, label);
                    ImGui.TableNextColumn();
                    foreach (var (slot, label) in Right) DrawGear(slot, label);
                    ImGui.TableNextColumn();
                    DrawStats(job);
                    ImGui.EndTable();
                }
            }
        }

        ImGui.End();
    }

    private void DrawGear(int slot, string label)
    {
        var s = Theme.Scale;
        var item = gear[slot];
        var size = 48 * s;
        var start = ImGui.GetCursorPos();
        var width = ImGui.GetContentRegionAvail().X;
        var hovered = ItemView.DrawSlot($"##gear{slot}", item, size, false);
        if (hovered && item != null) item.DrawTooltip();

        var origin = ImGui.GetItemRectMin();
        var dl = ImGui.GetWindowDrawList();
        var x = origin.X + size + 9 * s;
        var clipMax = new Vector2(origin.X + width - 6 * s, origin.Y + size);
        dl.PushClipRect(new Vector2(x, origin.Y), clipMax, true);
        var line = ImGui.GetTextLineHeight();
        if (item == null)
        {
            dl.AddText(new Vector2(x, origin.Y + (size - line) / 2), Theme.U32(Theme.Muted), label);
        }
        else
        {
            var top = origin.Y + (size - 2 * line - 7 * s) / 2;
            dl.AddText(new Vector2(x, top), Theme.U32(Theme.Rarity(item.Rarity)), item.Name);
            var info = $"{item.ItemLevel}" + (item.Materia.Count > 0 ? $"  -  {item.Materia.Count} materia" : "");
            dl.AddText(new Vector2(x, top + line + s), Theme.U32(Theme.Muted), info);
            // Barre d'usure
            var y = top + 2 * line + 4 * s;
            var end = clipMax.X;
            var fill = Math.Clamp(item.Condition / 100f, 0, 1);
            dl.AddRectFilled(new Vector2(x, y), new Vector2(end, y + 3 * s), Theme.U32(Theme.Border), 2);
            dl.AddRectFilled(new Vector2(x, y), new Vector2(x + (end - x) * fill, y + 3 * s),
                Theme.U32(item.Condition < 30 ? Theme.Warning : Theme.Cfg.Accent), 2);
        }

        dl.PopClipRect();
        ImGui.SetCursorPos(start + new Vector2(0, size + 9 * s));
        ImGui.Dummy(Vector2.Zero);
        ImGui.SetCursorPos(start + new Vector2(0, size + 9 * s));
    }

    private void DrawStats(ClassJob? job)
    {
        if (job is { } current)
        {
            var side = 44 * Theme.Scale;
            var corner = ImGui.GetCursorScreenPos() + new Vector2(ImGui.GetContentRegionAvail().X - side, 0);
            art.DrawJob(ImGui.GetWindowDrawList(), current.RowId, corner, corner + new Vector2(side));
        }

        ImGui.TextColored(Theme.Muted, "Average Item Level");
        ImGui.SetWindowFontScale(1.7f);
        ImGui.TextUnformatted(AverageItemLevel().ToString());
        ImGui.SetWindowFontScale(1f);
        ImGui.Dummy(new Vector2(0, 4 * Theme.Scale));

        // Artisans : jobs 8 à 15. Récolteurs : 16 à 18.
        switch (job?.RowId)
        {
            case >= 8 and <= 15:
                StatGroup("Crafting", Crafter);
                break;
            case >= 16 and <= 18:
                StatGroup("Gathering", Gatherer);
                break;
            default:
                StatGroup("Attributes", Main);
                StatGroup("Offensive", Offensive);
                StatGroup("Defensive", Defensive);
                break;
        }
    }

    private static void StatGroup(string label, PlayerAttribute[] stats)
    {
        Theme.Section(label);
        foreach (var stat in stats)
        {
            var name = Services.Data.GetExcelSheet<BaseParam>().GetRowOrDefault((uint)stat)?.Name.ExtractText() ?? stat.ToString();
            var value = Services.Player.GetAttribute(stat).ToString("N0", CultureInfo.InvariantCulture);
            ImGui.TextColored(Theme.Muted, name);
            ImGui.SameLine();
            var offset = ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(value).X;
            if (offset > 0) ImGui.SetCursorPosX(ImGui.GetCursorPosX() + offset);
            ImGui.TextUnformatted(value);
        }

        ImGui.Dummy(new Vector2(0, 4 * Theme.Scale));
    }
}
