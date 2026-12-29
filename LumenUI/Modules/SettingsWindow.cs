using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using LumenUI.Core;

namespace LumenUI.Modules;

/// <summary>Options, une page par module : la liste des fenêtres vient de MainMenu.</summary>
public sealed class SettingsWindow(Plugin plugin)
{
    private sealed record Page(string Group, string Label, FontAwesomeIcon Icon, string Hint, Action Draw, ModuleFlag? Flag = null, MenuEntry? Window = null);

    // Dans l'ordre de Corner.
    private static readonly string[] CornerLabels = ["Top left", "Top right", "Bottom left", "Bottom right"];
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
    private Page[]? pages;
    private Page? current;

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
        Mode("Theme", ActiveFrameMode.Theme);
        Mode("Custom", ActiveFrameMode.Custom);
        Mode("None", ActiveFrameMode.None);
        ImGui.NewLine();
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
            var clicked = ImGui.RadioButton(label, cfg.ActiveFrame == mode);
            ImGui.SameLine();
            if (!clicked) return;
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

    private Page[] Build()
    {
        var pages = new List<Page>
        {
            new("", "Overview", FontAwesomeIcon.Home, "Turn on what you use, open it from here, from the minimap button or with its command.", Overview),
            new("", "Theme", FontAwesomeIcon.Palette, "Colors shared by every LumenUI window.", ThemePage),
        };
        foreach (var window in plugin.Menu.Windows)
            pages.Add(new Page("WINDOWS", window.Label, window.Icon, window.Hint, WindowPage(window.Label), window.Enabled, window));
        pages.Add(new Page("ON SCREEN", "Minimap", FontAwesomeIcon.Map, "Click it to open the full map, scroll to zoom.", MinimapPage, c => ref c.MinimapEnabled));
        pages.Add(new Page("ON SCREEN", "Info Bar", FontAwesomeIcon.InfoCircle, "Choose what the bar shows.", InfoBarPage, c => ref c.InfoBarEnabled));
        pages.Add(new Page("GAME", "Game Windows", FontAwesomeIcon.WindowRestore, "Move the game's own windows and match them to your theme.", GameWindowsPage));
        pages.Add(new Page("GAME", "Icons and Buttons", FontAwesomeIcon.Shapes, "Goes through Penumbra. Restart the game after a change to see everything.", IconsPage));
        pages.Add(new Page("GAME", "Keybinds", FontAwesomeIcon.Keyboard, "Hover a hotbar slot and press a key. Esc removes its keybind.", KeybindsPage));
        return pages.ToArray();
    }

    private Action WindowPage(string label) => label switch
    {
        "Inventory" => InventoryPage,
        "Character" => CharacterPage,
        "Checklist" => ChecklistPage,
        "Collections" => CollectionsPage,
        _ => FinderPage,
    };

    public void Draw()
    {
        if (!Open) return;
        pages ??= Build();
        current ??= pages[0];
        var cfg = Theme.Cfg;
        var s = Theme.Scale;
        ImGui.SetNextWindowSize(new Vector2(740, 560) * s, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(640, 420) * s, new Vector2(1600, 2000) * s);
        if (ImGui.Begin("Options##lumen_settings", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            Theme.Header("LumenUI", "options", ref Open);
            if (ImGui.BeginChild("##pages", new Vector2(180 * s, 0))) DrawPages(pages);
            ImGui.EndChild();
            ImGui.SameLine(0, 14 * s);
            if (ImGui.BeginChild($"##page_{current.Label}", Vector2.Zero)) DrawPage(current, cfg);
            ImGui.EndChild();
        }

        ImGui.End();
        if (!dirty) return;
        dirty = false;
        cfg.Save();
        plugin.Bar.Invalidate();
        plugin.Art.Refresh();
    }

    private void DrawPages(Page[] list)
    {
        var s = Theme.Scale;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(0, 2 * s));
        var group = "";
        foreach (var page in list)
        {
            if (page.Group != group)
            {
                group = page.Group;
                ImGui.Dummy(new Vector2(0, 6 * s));
                ImGui.TextColored(Theme.Alpha(Theme.Muted, 0.7f), group);
            }

            if (Theme.NavItem(page.Label, page.Icon, page == current, null, page.Flag != null && !page.Flag(Theme.Cfg))) current = page;
        }

        ImGui.PopStyleVar();
    }

    private void DrawPage(Page page, Config cfg)
    {
        var s = Theme.Scale;
        Theme.Section(page.Label);
        Theme.Hint(page.Hint);
        ImGui.Dummy(new Vector2(0, 2 * s));
        var on = page.Flag == null || page.Flag(cfg);
        if (page.Flag != null) Check("Enabled", ref page.Flag(cfg));
        if (page.Window is { } window && on)
        {
            ImGui.SameLine(0, 14 * s);
            if (ImGui.Button(window.IsOpen() ? "Close" : "Open")) window.Toggle();
            ImGui.SameLine();
            ImGui.TextColored(Theme.Muted, window.Command);
        }

        if (page.Flag != null) ImGui.Dummy(new Vector2(0, 6 * s));
        ImGui.BeginDisabled(!on);
        page.Draw();
        ImGui.EndDisabled();
    }

    private static void Space() => ImGui.Dummy(new Vector2(0, 6 * Theme.Scale));

    private void Overview()
    {
        var cfg = Theme.Cfg;
        var s = Theme.Scale;
        Theme.Section("Windows");
        foreach (var window in plugin.Menu.Windows)
        {
            if (window.Enabled == null) continue;
            Check($"{window.Label}##overview", ref window.Enabled(cfg));
            ImGui.SameLine(170 * s);
            ImGui.TextColored(Theme.Muted, window.Command);
            if (!window.Available) continue;
            ImGui.SameLine(300 * s);
            if (ImGui.Button($"{(window.IsOpen() ? "Close" : "Open")}##{window.Label}")) window.Toggle();
        }

        Space();
        Theme.Section("On screen");
        Check("Minimap##overview", ref cfg.MinimapEnabled);
        Check("Info bar##overview", ref cfg.InfoBarEnabled);
        Space();
        Theme.Section("Layout");
        if (ImGui.Button(plugin.Editing ? "Stop moving" : "Move elements")) plugin.ToggleEditing();
        ImGui.SameLine();
        if (ImGui.Button("Reset positions")) plugin.ResetPositions();
        Theme.Hint("Drag an element or a game window. Shift turns snapping off, right-click puts a game window back.");
    }

    private void ThemePage()
    {
        var cfg = Theme.Cfg;
        Theme.Section("Presets");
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
        Space();
        Theme.Section("Custom");
        ImGui.ColorEdit4("Accent color", ref cfg.Accent, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha);
        dirty |= ImGui.IsItemDeactivatedAfterEdit();
        ImGui.ColorEdit4("Background", ref cfg.Background, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar);
        dirty |= ImGui.IsItemDeactivatedAfterEdit();
        Slider("Rounding", ref cfg.Rounding, 0, 16, "%.0f");
    }

    private void InventoryPage()
    {
        var cfg = Theme.Cfg;
        Check("Open along with the game inventory", ref cfg.InventoryFollowsGame);
        Check("Show item level", ref cfg.ShowItemLevel);
        Slider("Slot size", ref cfg.SlotSize, 30, 72, "%.0f");
    }

    private void CharacterPage() => Check("Open along with the game character window", ref Theme.Cfg.CharacterFollowsGame);

    private void ChecklistPage()
    {
        var cfg = Theme.Cfg;
        Check("Notify me when a retainer returns, an alert appears or a wish is affordable", ref cfg.ChecklistNotify);
        Check("Hide completed", ref cfg.ChecklistHideDone);
        if (cfg.ChecklistHidden.Count == 0) return;
        Space();
        if (!ImGui.Button($"Show hidden lines again ({cfg.ChecklistHidden.Count})")) return;
        cfg.ChecklistHidden.Clear();
        dirty = true;
    }

    private void CollectionsPage()
    {
        Slider("Fitting room size", ref Theme.Cfg.FittingRoomSize, 1, 2.5f, "x %.1f");
        Theme.Hint("Never larger than the screen.");
    }

    private static void FinderPage() =>
        Theme.Hint("Open your saddlebag, Glamour Dresser, Armoire and each retainer's inventory once: LumenUI remembers what they hold.");

    private void MinimapPage()
    {
        var cfg = Theme.Cfg;
        Check("Hide the game minimap", ref cfg.MinimapHideNative);
        Check("Minimize to a thin bar", ref cfg.MinimapCollapsed);
        Slider("Size", ref cfg.MinimapSize, 140, 450, "%.0f");
        Slider("Zoom", ref cfg.MinimapZoom, 0.4f, 6, "%.1f");
        Slider("Opacity", ref cfg.MinimapOpacity, 0.2f, 1, "%.2f");
        Space();
        Theme.Section("LumenUI button");
        Check("Show the menu button on the minimap", ref cfg.MinimapButton);
        if (cfg.MinimapButton)
        {
            ImGui.SetNextItemWidth(220 * Theme.Scale);
            var corner = (int)cfg.MinimapButtonCorner;
            if (ImGui.Combo("Corner", ref corner, CornerLabels, CornerLabels.Length))
            {
                cfg.MinimapButtonCorner = (Corner)corner;
                dirty = true;
            }
        }

        Space();
        Theme.Section("Shown on the map");
        Check("Location icons", ref cfg.MinimapStaticIcons);
        Check("Quests and events", ref cfg.MinimapQuestIcons);
        Check("Party", ref cfg.MinimapParty);
    }

    private void InfoBarPage()
    {
        var cfg = Theme.Cfg;
        Check("Local time", ref cfg.BarClock);
        Check("Eorzea time", ref cfg.BarEorzea);
        Check("Gil", ref cfg.BarGil);
        Check("Bag space", ref cfg.BarSlots);
        Check("Gear condition", ref cfg.BarDurability);
        Check("Checklist (click to open)", ref cfg.BarChecklist);
        Check("FPS", ref cfg.BarFps);
    }

    private void GameWindowsPage()
    {
        var cfg = Theme.Cfg;
        Check("Let me move them", ref cfg.GameWindowsMove);
        Check("Restyle their frames and backgrounds", ref cfg.GameWindowsSkin);
        if (!cfg.GameWindowsSkin) return;
        if (!plugin.Art.FramesLive)
        {
            Slider("Tint strength", ref cfg.GameSkinStrength, 0, 1, "%.2f");
            Theme.Hint("Plain tint for now: the real backgrounds come with the next game start, through Penumbra.");
        }

        Theme.Hint("Made for the dark game theme: text may be hard to read on a light one.");
        Space();
        Theme.Section("Active window outline");
        ActiveFrame(cfg);
    }

    private void IconsPage()
    {
        var cfg = Theme.Cfg;
        ImGui.TextColored(Theme.Muted, $"Status: {plugin.Art.Status}");
        Check("Replace job icons", ref cfg.JobIconsReplace);
        Check("Replace buttons and the main menu", ref cfg.ButtonsReplace);
        Check("Restyle the chat", ref cfg.ChatReplace);
        Space();
        Theme.Section("Role colors");
        RoleColor("Tank", ref cfg.RoleTank);
        RoleColor("Healer", ref cfg.RoleHealer);
        RoleColor("DPS", ref cfg.RoleDamage);
        RoleColor("Crafter", ref cfg.RoleCrafter);
        RoleColor("Gatherer", ref cfg.RoleGatherer);
    }

    private void KeybindsPage()
    {
        if (ImGui.Button(plugin.Keybinds.Active ? "Stop setting keybinds" : "Set keybinds")) plugin.ToggleKeybinds();
        ImGui.SameLine();
        ImGui.TextColored(Theme.Muted, "/lumen bind");
        Theme.Hint("These are the game's own keybinds: they stay even without LumenUI. Shift, Ctrl, Alt and mouse buttons work too.");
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
