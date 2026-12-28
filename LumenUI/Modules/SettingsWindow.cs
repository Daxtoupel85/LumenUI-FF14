using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using LumenUI.Core;

namespace LumenUI.Modules;

public sealed class SettingsWindow(Plugin plugin)
{
    private static readonly (string Name, Vector4 Accent, Vector4 Background)[] Presets =
    [
        ("Frost", new(0.36f, 0.72f, 0.96f, 1), new(0.055f, 0.065f, 0.085f, 0.95f)),
        ("Ember", new(0.97f, 0.52f, 0.30f, 1), new(0.080f, 0.062f, 0.060f, 0.95f)),
        ("Forest", new(0.42f, 0.82f, 0.56f, 1), new(0.050f, 0.072f, 0.062f, 0.95f)),
        ("Amethyst", new(0.72f, 0.55f, 0.97f, 1), new(0.068f, 0.058f, 0.090f, 0.95f)),
        ("Gold", new(0.93f, 0.77f, 0.42f, 1), new(0.070f, 0.068f, 0.064f, 0.95f)),
    ];

    public bool Open;
    private bool dirty;

    private void Check(string label, ref bool value) => dirty |= ImGui.Checkbox(label, ref value);

    private void Slider(string label, ref float value, float min, float max, string format)
    {
        ImGui.SetNextItemWidth(220 * Theme.Scale);
        ImGui.SliderFloat(label, ref value, min, max, format);
        dirty |= ImGui.IsItemDeactivatedAfterEdit();
    }

    private void RoleColor(string label, ref Vector4 color)
    {
        ImGui.ColorEdit4(label, ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha);
        dirty |= ImGui.IsItemDeactivatedAfterEdit();
    }

    /// <summary>Contour de la fenêtre active, avec un aperçu : le jeu ne recharge ses cadres qu'à son lancement.</summary>
    private void ActiveFrame(Config cfg)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Active window outline:");
        Mode("Theme", ActiveFrameMode.Theme);
        Mode("Custom", ActiveFrameMode.Custom);
        Mode("None", ActiveFrameMode.None);
        if (cfg.ActiveFrame == ActiveFrameMode.Custom)
        {
            ImGui.ColorEdit4("Outline color", ref cfg.ActiveFrameColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha);
            dirty |= ImGui.IsItemDeactivatedAfterEdit();
        }

        var s = Theme.Scale;
        var size = new Vector2(120, 46) * s;
        var min = ImGui.GetCursorScreenPos();
        Sample(min, size, Theme.ActiveFrame, "Active");
        Sample(min + new Vector2(size.X + 10 * s, 0), size, Theme.Frame, "Inactive");
        ImGui.Dummy(new Vector2(size.X * 2 + 10 * s, size.Y));
        ImGui.TextColored(Theme.Muted, "The new outline shows up in game after a full restart.");

        void Mode(string label, ActiveFrameMode mode)
        {
            ImGui.SameLine();
            if (!ImGui.RadioButton(label, cfg.ActiveFrame == mode)) return;
            cfg.ActiveFrame = mode;
            // Premier choix : on part de la couleur du thème.
            if (cfg.ActiveFrameColor.W == 0) cfg.ActiveFrameColor = Theme.Alpha(cfg.Accent, 1);
            dirty = true;
        }
    }

    private static void Sample(Vector2 min, Vector2 size, Vector4 frame, string label)
    {
        var dl = ImGui.GetWindowDrawList();
        var line = MathF.Max(1, MathF.Round(Theme.Scale));
        var step = new Vector2(line, line);
        dl.AddRectFilled(min, min + size, 0xFF000000);
        dl.AddRectFilled(min + step, min + size - step, Theme.U32(Theme.Alpha(frame, 1)));
        dl.AddRectFilled(min + step * 2, min + size - step * 2, Theme.U32(Theme.Alpha(Theme.Cfg.Background, 1)));
        dl.AddText(min + (size - ImGui.CalcTextSize(label)) / 2, Theme.U32(Theme.Text), label);
    }

    public void Draw()
    {
        if (!Open) return;
        var cfg = Theme.Cfg;
        var s = Theme.Scale;
        ImGui.SetNextWindowSize(new Vector2(520, 600) * s, ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Options##lumen_settings", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse))
        {
            Theme.Header("LumenUI", "options", ref Open);
            if (ImGui.Button(plugin.Editing ? "Stop moving" : "Move elements")) plugin.Editing = !plugin.Editing;
            ImGui.SameLine();
            if (ImGui.Button("Reset positions")) plugin.ResetPositions();
            ImGui.SameLine();
            if (ImGui.Button("Set keybinds")) plugin.ToggleKeybinds();
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Hover a hotbar slot and press a key");
            if (plugin.Editing) ImGui.TextColored(Theme.Muted, "Drag an element or a game window. Shift turns snapping off, right-click puts a game window back.");
            ImGui.Spacing();

            Theme.Section("Modules");
            Check("Inventory", ref cfg.InventoryEnabled);
            ImGui.SameLine(220 * s);
            if (ImGui.Button("Open##inv")) plugin.Inventory.Open = true;
            Check("Character sheet", ref cfg.CharacterEnabled);
            ImGui.SameLine(220 * s);
            if (ImGui.Button("Open##chara")) plugin.Character.Open = true;
            Check("Checklist", ref cfg.ChecklistEnabled);
            ImGui.SameLine(220 * s);
            if (ImGui.Button("Open##todo")) plugin.Checklist.Toggle();
            Check("Collections", ref cfg.CollectionsEnabled);
            ImGui.SameLine(220 * s);
            if (ImGui.Button("Open##collec")) plugin.Collections.Open = true;
            Check("Item finder", ref cfg.FinderEnabled);
            ImGui.SameLine(220 * s);
            if (ImGui.Button("Open##finder")) plugin.Finder.Open = true;
            Check("Minimap", ref cfg.MinimapEnabled);
            Check("Info bar", ref cfg.InfoBarEnabled);
            ImGui.Spacing();

            Theme.Section("Theme");
            foreach (var (name, accent, background) in Presets)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, accent);
                if (ImGui.Button(name))
                {
                    (cfg.Accent, cfg.Background) = (accent, background);
                    dirty = true;
                }

                ImGui.PopStyleColor();
                ImGui.SameLine();
            }

            ImGui.NewLine();
            ImGui.ColorEdit4("Accent color", ref cfg.Accent, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha);
            dirty |= ImGui.IsItemDeactivatedAfterEdit();
            ImGui.ColorEdit4("Background", ref cfg.Background, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar);
            dirty |= ImGui.IsItemDeactivatedAfterEdit();
            Slider("Rounding", ref cfg.Rounding, 0, 16, "%.0f");
            ImGui.Spacing();

            Theme.Section("Inventory and character");
            Slider("Slot size", ref cfg.SlotSize, 30, 72, "%.0f");
            Check("Show item level", ref cfg.ShowItemLevel);
            Check("Open along with the game inventory", ref cfg.InventoryFollowsGame);
            Check("Open along with the game character window", ref cfg.CharacterFollowsGame);
            ImGui.Spacing();

            Theme.Section("Checklist");
            Check("Notify me when a retainer returns or an alert appears", ref cfg.ChecklistNotify);
            Check("Hide completed", ref cfg.ChecklistHideDone);
            ImGui.Spacing();

            Theme.Section("Collections");
            Slider("Fitting room size", ref cfg.FittingRoomSize, 1, 2.5f, "x %.1f");
            ImGui.TextColored(Theme.Muted, "Never larger than the screen.");
            ImGui.Spacing();

            Theme.Section("Game windows");
            Check("Let me move them", ref cfg.GameWindowsMove);
            Check("Restyle their frames and backgrounds", ref cfg.GameWindowsSkin);
            if (cfg.GameWindowsSkin) ActiveFrame(cfg);
            if (cfg.GameWindowsSkin && !plugin.Art.FramesLive)
            {
                Slider("Tint strength", ref cfg.GameSkinStrength, 0, 1, "%.2f");
                ImGui.TextColored(Theme.Muted, "Plain tint for now: the real backgrounds come with the next game start, through Penumbra.");
            }

            ImGui.TextColored(Theme.Muted, "Made for the dark game theme: text may be hard to read on a light one.");
            ImGui.Spacing();

            Theme.Section("Game icons and buttons");
            Check("Replace job icons", ref cfg.JobIconsReplace);
            Check("Replace buttons and the main menu", ref cfg.ButtonsReplace);
            RoleColor("Tank", ref cfg.RoleTank);
            ImGui.SameLine();
            RoleColor("Healer", ref cfg.RoleHealer);
            ImGui.SameLine();
            RoleColor("DPS", ref cfg.RoleDamage);
            ImGui.SameLine();
            RoleColor("Crafter", ref cfg.RoleCrafter);
            ImGui.SameLine();
            RoleColor("Gatherer", ref cfg.RoleGatherer);
            ImGui.TextColored(Theme.Muted, $"Status: {plugin.Art.Status}");
            ImGui.TextColored(Theme.Muted, "Goes through Penumbra. Restart the game after a change to see everything.");
            ImGui.Spacing();

            Theme.Section("Minimap");
            Slider("Size", ref cfg.MinimapSize, 140, 450, "%.0f");
            Slider("Zoom", ref cfg.MinimapZoom, 0.4f, 6, "%.1f");
            Slider("Opacity", ref cfg.MinimapOpacity, 0.2f, 1, "%.2f");
            Check("Hide the game minimap", ref cfg.MinimapHideNative);
            Check("Location icons", ref cfg.MinimapStaticIcons);
            Check("Quests and events", ref cfg.MinimapQuestIcons);
            Check("Party", ref cfg.MinimapParty);
            ImGui.Spacing();

            Theme.Section("Info bar");
            Check("Local time", ref cfg.BarClock);
            Check("Eorzea time", ref cfg.BarEorzea);
            Check("Gil", ref cfg.BarGil);
            Check("Bag space", ref cfg.BarSlots);
            Check("Gear condition", ref cfg.BarDurability);
            Check("Checklist (click to open)", ref cfg.BarChecklist);
            Check("FPS", ref cfg.BarFps);
        }

        ImGui.End();
        if (!dirty) return;
        dirty = false;
        cfg.Save();
        plugin.Bar.Invalidate();
        plugin.Art.Refresh();
    }

    /// <summary>Rappel en haut de l'écran pendant le mode déplacement, pour pouvoir en sortir options fermées.</summary>
    public void DrawEditBar()
    {
        if (!plugin.Editing) return;
        var vp = ImGuiHelpers.MainViewport;
        ImGui.SetNextWindowPos(vp.Pos + new Vector2(vp.Size.X / 2, 40 * Theme.Scale), ImGuiCond.Appearing, new Vector2(0.5f, 0));
        if (ImGui.Begin("Moving##lumen_edit", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Move mode");
            ImGui.SameLine();
            if (ImGui.Button("Done")) plugin.Editing = false;
            ImGui.TextColored(Theme.Muted, "Shift: no snapping  -  Right-click: original place (game windows)");
        }

        ImGui.End();
    }
}
