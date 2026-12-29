using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace LumenUI.Core;

/// <summary>Élément fixe du HUD. Le mode édition permet de le déplacer, avec aimantation.</summary>
public abstract class HudElement(string id, string label, Vector2 defaultPosition)
{
    internal const ImGuiWindowFlags OverlayFlags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBackground
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus
        | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoScrollWithMouse;

    private Vector2 dragOffset;
    private bool dragging;
    private bool hovered; // état de la dernière image dessinée

    public string Label => label;
    public Vector2 Min { get; private set; }
    public Vector2 Max { get; private set; }
    public abstract bool Enabled { get; }
    protected abstract Vector2 Size { get; }

    /// <summary>Partie réellement affichée hors du mode édition, pour un élément qui se replie sans changer de place.</summary>
    protected virtual (Vector2 Min, Vector2 Max) Shown(Vector2 min, Vector2 max) => (min, max);
    protected static Config Cfg => Theme.Cfg;

    protected abstract void DrawContent(ImDrawListPtr dl, Vector2 min, Vector2 max, bool interactive);

    public void ResetPosition() => Cfg.Positions.Remove(id);

    public void Draw(bool editing, IReadOnlyList<HudElement> all)
    {
        if (!Enabled) return;
        var vp = ImGuiHelpers.MainViewport;
        var size = Size;
        var center = Cfg.Positions.TryGetValue(id, out var saved) ? saved : defaultPosition;
        var min = vp.Pos + center * vp.Size - size / 2;

        if (editing) min = Drag(min, size, vp.Pos, vp.Size, all);
        else dragging = false;

        min = Vector2.Clamp(min, vp.Pos, Vector2.Max(vp.Pos, vp.Pos + vp.Size - size));
        min = new Vector2(MathF.Round(min.X), MathF.Round(min.Y));
        (Min, Max) = editing ? (min, min + size) : Shown(min, min + size);

        ImGui.SetNextWindowPos(Min);
        ImGui.SetNextWindowSize(Max - Min);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        if (ImGui.Begin($"##lumen_{id}", OverlayFlags))
        {
            hovered = ImGui.IsWindowHovered();
            var dl = ImGui.GetWindowDrawList();
            DrawContent(dl, Min, Max, !editing);
            if (editing)
            {
                dl.AddRectFilled(Min, Max, Theme.U32(Theme.Alpha(Cfg.Accent, dragging ? 0.30f : 0.16f)), 4);
                dl.AddRect(Min, Max, Theme.U32(Cfg.Accent), 4, ImDrawFlags.None, 2);
                Theme.ShadowText(dl, Min + new Vector2(8, 6) * Theme.Scale, Theme.Text, label);
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(3);
    }

    private Vector2 Drag(Vector2 min, Vector2 size, Vector2 vpPos, Vector2 vpSize, IReadOnlyList<HudElement> all)
    {
        var mouse = ImGui.GetMousePos();
        if (!dragging)
        {
            var over = mouse.X >= Min.X && mouse.X <= Max.X && mouse.Y >= Min.Y && mouse.Y <= Max.Y;
            var busy = false;
            foreach (var e in all) busy |= e.dragging;
            // Une autre fenêtre peut recouvrir l'élément : on ne saisit que ce qui est au premier plan.
            if (over && !busy && hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                dragging = true;
                dragOffset = mouse - min;
            }

            return min;
        }

        var target = mouse - dragOffset;
        if (!ImGui.GetIO().KeyShift) target = Snapping.Snap(target, size, vpPos, vpSize, all.Where(e => e != this && e.Enabled).Select(e => (e.Min, e.Max)));
        target = Vector2.Clamp(target, vpPos, Vector2.Max(vpPos, vpPos + vpSize - size));
        Cfg.Positions[id] = (target + size / 2 - vpPos) / vpSize;
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            dragging = false;
            Cfg.Save();
        }

        return target;
    }
}
