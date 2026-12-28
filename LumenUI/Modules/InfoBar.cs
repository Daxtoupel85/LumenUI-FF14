using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using LumenUI.Core;

namespace LumenUI.Modules;

public sealed class InfoBar(Checklist checklist) : HudElement("infobar", "Info Bar", new Vector2(0.5f, 0.985f))
{
    private readonly List<(string Label, string Value, bool Warn)> cells = [];
    private const string ChecklistCell = "To do";
    private long nextRefresh;

    public override bool Enabled => Cfg.InfoBarEnabled && Refresh();

    private static float Gap => 22 * Theme.Scale;
    private static float Space => 6 * Theme.Scale;

    protected override Vector2 Size
    {
        get
        {
            var width = 28 * Theme.Scale - Gap;
            foreach (var (label, value, _) in cells)
                width += ImGui.CalcTextSize(label).X + Space + ImGui.CalcTextSize(value).X + Gap;
            return new Vector2(MathF.Ceiling(width), MathF.Ceiling(ImGui.GetTextLineHeight() + 12 * Theme.Scale));
        }
    }

    public void Invalidate() => nextRefresh = 0;

    private bool Refresh()
    {
        var now = Environment.TickCount64;
        if (now < nextRefresh) return cells.Count > 0;
        nextRefresh = now + 500;
        cells.Clear();
        if (Cfg.BarClock) cells.Add(("Time", DateTime.Now.ToString("HH:mm"), false));
        if (Cfg.BarEorzea) cells.Add(("Eorzea", GameData.EorzeaTime(), false));
        if (Cfg.BarGil) cells.Add(("Gil", GameData.Gil.ToString("N0", CultureInfo.InvariantCulture), false));
        if (Cfg.BarSlots)
        {
            var (used, total) = GameData.BagSlots();
            cells.Add(("Bags", $"{used}/{total}", total > 0 && total - used <= 5));
        }

        if (Cfg.BarDurability && GameData.LowestCondition() is { } low) cells.Add(("Gear", $"{low:0}%", low < 30));
        if (Cfg.BarChecklist && Cfg.ChecklistEnabled) cells.Add((ChecklistCell, checklist.Remaining.ToString(), false));
        if (Cfg.BarFps) cells.Add(("FPS", $"{ImGui.GetIO().Framerate:0}", false));
        return cells.Count > 0;
    }

    private void ChecklistButton(float left, float right, float top, float bottom)
    {
        var mouse = ImGui.GetMousePos();
        if (!ImGui.IsWindowHovered() || mouse.X < left || mouse.X > right || mouse.Y < top || mouse.Y > bottom) return;
        ImGui.SetTooltip("Open or close the checklist");
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left)) checklist.Toggle();
    }

    protected override void DrawContent(
ImDrawListPtr dl, Vector2 min, Vector2 max, bool interactive)
    {
        var rounding = Math.Min(Cfg.Rounding * Theme.Scale, (max.Y - min.Y) / 2);
        dl.AddRectFilled(min, max, Theme.U32(Cfg.Background), rounding);
        dl.AddRect(min, max, Theme.U32(Theme.Border), rounding);
        var p = min + new Vector2(14, 6) * Theme.Scale;
        foreach (var (label, value, warn) in cells)
        {
            if (interactive && label == ChecklistCell) ChecklistButton(p.X, p.X + ImGui.CalcTextSize(label).X + Space + ImGui.CalcTextSize(value).X, min.Y, max.Y);
            dl.AddText(p, Theme.U32(Theme.Muted), label);
            p.X += ImGui.CalcTextSize(label).X + Space;
            dl.AddText(p, Theme.U32(warn ? Theme.Warning : Theme.Text), value);
            p.X += ImGui.CalcTextSize(value).X + Gap;
        }
    }
}
