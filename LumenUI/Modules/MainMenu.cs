using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using LumenUI.Core;

namespace LumenUI.Modules;

/// <summary>Réglage qui active un module.</summary>
public delegate ref bool ModuleFlag(Config config);

/// <summary>Une fenêtre ou un mode de LumenUI. Enabled : null si l'entrée n'a pas de module à désactiver.</summary>
public sealed record MenuEntry(string Label, FontAwesomeIcon Icon, string Command, string Hint, ModuleFlag? Enabled, Func<bool> IsOpen, Action Toggle)
{
    public bool Available => Enabled == null || Enabled(Theme.Cfg);
}

/// <summary>Menu commun : bouton de la mini-carte et en-tête de chaque fenêtre. Seul endroit où les fenêtres sont listées.</summary>
public sealed class MainMenu
{
    private const float Width = 250;

    private bool open;
    private bool closedByPress; // fermé par l'appui en cours : le bouton ne doit pas rouvrir au relâchement
    private Vector2 anchor;
    private Vector2 size = new(Width, 330);

    public IReadOnlyList<MenuEntry> Windows { get; }
    public IReadOnlyList<MenuEntry> Tools { get; }

    public MainMenu(Plugin plugin, Action toggleSettings, Func<bool> settingsOpen)
    {
        Windows =
        [
            new("Inventory", FontAwesomeIcon.ShoppingBag, "/lumen inv", "Bags, Armoury Chest, saddlebag and crystals in one sorted window.",
                c => ref c.InventoryEnabled, () => plugin.Inventory.Open, () => plugin.Inventory.Open = !plugin.Inventory.Open),
            new("Character", FontAwesomeIcon.User, "/lumen char", "Your gear, its condition and materia, and your attributes.",
                c => ref c.CharacterEnabled, () => plugin.Character.Open, () => plugin.Character.Open = !plugin.Character.Open),
            new("Checklist", FontAwesomeIcon.Tasks, "/lumen todo", "What is left to do today and this week, your retainers and your wish list.",
                c => ref c.ChecklistEnabled, () => Theme.Cfg.ChecklistOpen, plugin.Checklist.Toggle),
            new("Collections", FontAwesomeIcon.Tshirt, "/lumen col", "Outfits, gear, mounts, minions and more: what is missing and where to get it.",
                c => ref c.CollectionsEnabled, () => plugin.Collections.Open, () => plugin.Collections.Open = !plugin.Collections.Open),
            new("Item Finder", FontAwesomeIcon.Search, "/lumen find", "Finds an item in every storage, retainers included, and suggests what to tidy up.",
                c => ref c.FinderEnabled, () => plugin.Finder.Open, () => plugin.Finder.Open = !plugin.Finder.Open),
        ];
        Tools =
        [
            new("Set Keybinds", FontAwesomeIcon.Keyboard, "/lumen bind", "Hover a hotbar slot and press a key. Esc removes its keybind.",
                null, () => plugin.Keybinds.Active, plugin.ToggleKeybinds),
            new("Move Elements", FontAwesomeIcon.ArrowsAlt, "/lumen edit", "Drag the minimap, the info bar and the game windows.",
                null, () => plugin.Editing, plugin.ToggleEditing),
            new("Options", FontAwesomeIcon.Cog, "/lumen", "", null, settingsOpen, toggleSettings),
        ];
    }

    /// <summary>Ouvre ou ferme le menu, son coin haut gauche à cet endroit de l'écran.</summary>
    public void Toggle(Vector2 at)
    {
        var again = closedByPress && Vector2.Distance(at, anchor) < 4;
        closedByPress = false;
        if (again) return;
        (open, anchor) = (!open || Vector2.Distance(at, anchor) >= 4, at);
    }

    /// <summary>Ouvre ou ferme le menu à côté d'un élément, sans le recouvrir : à droite s'il y a la place, sinon à gauche.</summary>
    public void ToggleBeside(Vector2 min, Vector2 max)
    {
        var s = Theme.Scale;
        var vp = ImGuiHelpers.MainViewport;
        var gap = 6 * s;
        var width = (Width + 2 * 14) * s; // marges de Theme.Push comprises : elles sont nulles quand la mini-carte se dessine
        var right = max.X + gap + width <= vp.Pos.X + vp.Size.X - 8 * s;
        Toggle(new Vector2(right ? max.X + gap : min.X - gap - width, min.Y));
    }

    public void Draw()
    {
        var pressed = ImGui.IsMouseClicked(ImGuiMouseButton.Left) || ImGui.IsMouseClicked(ImGuiMouseButton.Right);
        if (pressed) closedByPress = false;
        if (!open) return;
        var s = Theme.Scale;
        var vp = ImGuiHelpers.MainViewport;
        var margin = new Vector2(8 * s);
        ImGui.SetNextWindowPos(Vector2.Clamp(anchor, vp.Pos + margin, Vector2.Max(vp.Pos + margin, vp.Pos + vp.Size - size - margin)));
        if (ImGui.Begin("Menu##lumen_menu", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav))
        {
            size = ImGui.GetWindowSize();
            ImGui.TextColored(Theme.Cfg.Accent, "LumenUI");
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(0, 2 * s));
            foreach (var entry in Windows.Where(w => w.Available)) Row(entry);
            Theme.Line(Width * s);
            foreach (var entry in Tools) Row(entry);
            ImGui.PopStyleVar();
            if (pressed && !ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem)) (open, closedByPress) = (false, true);
        }

        ImGui.End();
    }

    private void Row(MenuEntry entry)
    {
        if (!Theme.NavItem(entry.Label, entry.Icon, entry.IsOpen(), entry.Command, false, Width * Theme.Scale)) return;
        open = false;
        entry.Toggle();
    }
}
