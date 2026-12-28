using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Interface.Utility;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using LumenUI.Core;
using Bounds = FFXIVClientStructs.FFXIV.Common.Math.Bounds;

namespace LumenUI.Modules;

/// <summary>
/// Raccourcis au survol, à la manière d'ElvUI : souris sur une case, puis la touche ; Échap l'enlève.
/// Ce sont les vrais raccourcis du jeu, changés par sa propre fonction : ils restent sans LumenUI.
/// </summary>
public sealed class KeybindMode
{
    private readonly record struct Cell(int Input, string Name, Vector2 Min, Vector2 Max);

    private const int SlotsPerBar = 12;
    private const int FirstSlot = (int)InputId.HOTBAR_1_1;
    private const int PetBar = (int)InputId.HOTBAR_EX_1;
    private const int LastSlot = (int)InputId.HOTBAR_EX_B;
    // Commandes où une même touche ne peut servir deux fois : ni la navigation dans les menus, ni le mode musicien.
    private const int FirstCommand = (int)InputId.HIDE_GUI;
    private const int LastCommand = (int)InputId.PERFORMANCE_MODE_OCTAVE_HIGHER - 1;
    // Codes du jeu pour les boutons de la souris.
    private const int MouseMiddle = 161, Mouse4 = 163, Mouse5 = 164;
    private const int HoverMs = 250;
    private static readonly string[] GameEditor = ["ConfigKeybind"];

    private readonly List<List<Cell>> bars = [];
    private readonly Dictionary<int, Keybind> before = []; // raccourcis d'avant, pour tout annuler
    private readonly HashSet<int> held = []; // touches déjà vues enfoncées
    private readonly Dictionary<int, string> names = []; // code du jeu, nom de la touche
    private Dictionary<string, string>? commands;
    private Cell? hovered;
    private long hoveredAt;
    private int mouse;
    private (int Input, KeySetting Key)? pending; // touche déjà prise, à confirmer
    private string message = "";
    private bool warning;

    public bool Active { get; private set; }

    public void Toggle()
    {
        Active = !Active;
        (hovered, pending, mouse) = (null, null, 0);
        Say("");
        held.Clear();
        if (Active) before.Clear();
    }

    private void Say(string text, bool warn = false) => (message, warning) = (text, warn);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint MapVirtualKeyW(uint code, uint type);

    private static bool IsHeld(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    /// <summary>Lit les touches avant le jeu. Au survol d'une case, il ne les reçoit pas : aucun sort ne part.</summary>
    public unsafe void Update()
    {
        if (!Active || !LateServices.Ready) return;
        if (Services.Objects.LocalPlayer is not { } player || player.StatusFlags.HasFlag(StatusFlags.InCombat))
        {
            Active = false;
            return;
        }

        var module = RaptureAtkModule.Instance();
        var listening = hovered != null && Environment.TickCount64 - hoveredAt < HoverMs && !GameEditorOpen()
            && module != null && !module->IsTextInputActive();
        var keys = LateServices.Keys;
        held.RemoveWhere(k => !IsHeld(k));
        foreach (var key in keys.GetValidVirtualKeys())
        {
            if (key is VirtualKey.SHIFT or VirtualKey.CONTROL or VirtualKey.MENU or VirtualKey.LBUTTON or VirtualKey.RBUTTON
                or VirtualKey.MBUTTON or VirtualKey.XBUTTON1 or VirtualKey.XBUTTON2 or VirtualKey.LWIN or VirtualKey.RWIN) continue;
            if (!keys[key]) continue;
            // Une touche gardée enfoncée, en marchant par exemple, ne compte pas : il faut un nouvel appui.
            var pressed = held.Add((int)key);
            if (!listening) continue;
            keys[key] = false;
            if (!pressed) continue;
            if (key == VirtualKey.ESCAPE) Clear(hovered!.Value);
            else if (keys.TryGetSeVirtualKey(key, out var code) && code != 0) Assign(hovered!.Value, code);
        }

        if (mouse != 0 && listening) Assign(hovered!.Value, mouse);
        mouse = 0;
    }

    private static bool GameEditorOpen()
    {
        foreach (var name in GameEditor)
        {
            var addon = Services.Gui.GetAddonByName(name);
            if (!addon.IsNull && addon.IsVisible) return true;
        }

        return false;
    }

    private static KeyModifierFlag Modifiers()
    {
        var flags = KeyModifierFlag.None;
        if (IsHeld((int)VirtualKey.SHIFT)) flags |= KeyModifierFlag.Shift;
        if (IsHeld((int)VirtualKey.CONTROL)) flags |= KeyModifierFlag.Ctrl;
        if (IsHeld((int)VirtualKey.MENU)) flags |= KeyModifierFlag.Alt;
        return flags;
    }

    private static bool Same(KeySetting a, KeySetting b) => a.Key == b.Key && a.KeyModifier == b.KeyModifier;

    private static bool IsSlot(int input) => input is >= FirstSlot and <= LastSlot;

    private static unsafe Span<Keybind> Keybinds()
    {
        var input = UIInputData.Instance();
        return input == null || input->Keybinds == null ? [] : input->GetKeybindSpan();
    }

    /// <summary>Change un raccourci comme le fait le jeu : sa fonction, puis la demande d'enregistrement.</summary>
    private unsafe void Set(int id, Keybind value)
    {
        var input = UIInputData.Instance();
        if (input == null) return;
        input->SetKeybind((InputId)id, &value);
        input->HasChanges = true;
    }

    private void Change(int id, Keybind value)
    {
        before.TryAdd(id, Keybinds()[id]);
        Set(id, value);
    }

    private void Assign(Cell cell, int code)
    {
        var binds = Keybinds();
        if (cell.Input >= binds.Length) return;
        var key = new KeySetting { Key = (SeVirtualKey)code, KeyModifier = Modifiers() };
        var text = NameOf(key, false);
        var target = binds[cell.Input];
        if (Same(target.KeySettings[0], key))
        {
            pending = null;
            Say($"{cell.Name} already uses {text}.");
            return;
        }

        var users = new List<int>();
        for (var i = FirstCommand; i <= LastCommand && i < binds.Length; i++)
            if (i != cell.Input && (Same(binds[i].KeySettings[0], key) || Same(binds[i].KeySettings[1], key)))
                users.Add(i);

        // Une autre case cède sa touche ; une commande du jeu (carte, chat, déplacement) demande un second appui.
        var others = string.Join(", ", users.Where(i => !IsSlot(i)).Select(CommandName).Distinct());
        if (others.Length > 0 && !(pending is { } p && p.Input == cell.Input && Same(p.Key, key)))
        {
            pending = (cell.Input, key);
            Say($"{text} is already used by: {others}. Press it again to replace.", true);
            return;
        }

        pending = null;
        foreach (var i in users)
        {
            var other = binds[i];
            for (var k = 0; k < 2; k++)
                if (Same(other.KeySettings[k], key))
                    other.KeySettings[k] = default;
            Change(i, other);
        }

        target.KeySettings[0] = key;
        if (Same(target.KeySettings[1], key)) target.KeySettings[1] = default;
        Change(cell.Input, target);
        Say(users.Count == 0 ? $"{cell.Name}: {text}" : $"{cell.Name}: {text}  (removed from {string.Join(", ", users.Select(CommandName).Distinct())})");
    }

    private void Clear(Cell cell)
    {
        var binds = Keybinds();
        if (cell.Input >= binds.Length) return;
        pending = null;
        var target = binds[cell.Input];
        if (target.KeySettings[0].Key == 0 && target.KeySettings[1].Key == 0) return;
        target.KeySettings[0] = default;
        target.KeySettings[1] = default;
        Change(cell.Input, target);
        Say($"{cell.Name}: keybind removed");
    }

    private void UndoAll()
    {
        foreach (var (id, value) in before) Set(id, value);
        before.Clear();
        pending = null;
        Say("All changes undone.");
    }

    /// <summary>Nom d'une commande, tel que la fenêtre des raccourcis du jeu l'affiche.</summary>
    private string CommandName(int id)
    {
        if (id is >= FirstSlot and < PetBar) return SlotName((id - FirstSlot) / SlotsPerBar, (id - FirstSlot) % SlotsPerBar);
        if (IsSlot(id)) return $"Pet Hotbar - Slot {id - PetBar + 1}";
        commands ??= Services.Data.GetExcelSheet<ConfigKey>().Where(r => !r.Label.IsEmpty && !r.Text.IsEmpty)
            .GroupBy(r => r.Label.ExtractText()).ToDictionary(g => g.Key, g => g.First().Text.ExtractText());
        var name = ((InputId)id).ToString();
        return commands.GetValueOrDefault(name, name);
    }

    private static string SlotName(int bar, int slot) => $"Hotbar {bar + 1} - Slot {slot + 1}";

    private string NameOf(KeySetting key, bool brief)
    {
        if (key.Key == 0) return "";
        var text = "";
        if ((key.KeyModifier & KeyModifierFlag.Ctrl) != 0) text += brief ? "C-" : "Ctrl+";
        if ((key.KeyModifier & KeyModifierFlag.Shift) != 0) text += brief ? "S-" : "Shift+";
        if ((key.KeyModifier & KeyModifierFlag.Alt) != 0) text += brief ? "A-" : "Alt+";
        var code = (int)key.Key;
        return text + code switch
        {
            MouseMiddle => brief ? "M3" : "Mouse 3",
            MouseMiddle + 1 => brief ? "M2" : "Mouse 2",
            Mouse4 => brief ? "M4" : "Mouse 4",
            Mouse5 => brief ? "M5" : "Mouse 5",
            _ => KeyName(code),
        };
    }

    private string KeyName(int code)
    {
        if (names.Count == 0)
        {
            foreach (var key in LateServices.Keys.GetValidVirtualKeys())
            {
                if (!LateServices.Keys.TryGetSeVirtualKey(key, out var game) || game == 0) continue;
                var vk = (int)key;
                // Lettres, chiffres et ponctuation : ce que porte la touche sur ce clavier (AZERTY, QWERTY...).
                var letter = vk is >= 48 and <= 90 or >= 186 and <= 226 ? (char)(MapVirtualKeyW((uint)vk, 2) & 0x7FFF) : '\0';
                names.TryAdd(game, vk is >= 96 and <= 105 ? $"N{vk - 96}" : letter > ' ' ? char.ToUpperInvariant(letter).ToString() : key.GetFancyName());
            }
        }

        return names.GetValueOrDefault(code, $"key {code}");
    }

    private unsafe void ReadBars()
    {
        bars.Clear();
        var origin = ImGuiHelpers.MainViewport.Pos;
        for (var bar = 0; bar <= 10; bar++)
        {
            var addon = Services.Gui.GetAddonByName<AddonActionBarBase>(bar switch { 0 => "_ActionBar", 10 => "_ActionBarEx", _ => $"_ActionBar0{bar}" });
            if (addon == null || !addon->IsReady || !addon->IsVisible || addon->RootNode == null) continue;
            var cells = new List<Cell>();
            var count = Math.Min(SlotsPerBar, addon->ActionBarSlotVector.Count);
            for (var slot = 0; slot < count; slot++)
            {
                var node = (AtkResNode*)addon->ActionBarSlotVector[slot].Icon;
                if (node == null) continue;
                Bounds bounds;
                node->GetBounds(&bounds);
                var min = origin + new Vector2(bounds.Pos1.X, bounds.Pos1.Y);
                var max = origin + new Vector2(bounds.Pos2.X, bounds.Pos2.Y);
                if (max.X - min.X < 8 || max.Y - min.Y < 8) continue;
                cells.Add(bar == 10
                    ? new Cell(PetBar + slot, $"Pet Hotbar - Slot {slot + 1}", min, max)
                    : new Cell(FirstSlot + bar * SlotsPerBar + slot, SlotName(bar, slot), min, max));
            }

            if (cells.Count > 0) bars.Add(cells);
        }
    }

    public void Draw()
    {
        if (!Active || !LateServices.Ready) return;
        ReadBars();
        Cell? over = null;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        foreach (var cells in bars)
        {
            var min = cells.Aggregate(cells[0].Min, (a, c) => Vector2.Min(a, c.Min));
            var max = cells.Aggregate(cells[0].Max, (a, c) => Vector2.Max(a, c.Max));
            ImGui.SetNextWindowPos(min);
            ImGui.SetNextWindowSize(max - min);
            // La fenêtre posée sur la barre retient aussi les clics : aucun sort ne part par erreur.
            if (ImGui.Begin($"##lumen_bind{cells[0].Input}", HudElement.OverlayFlags))
                foreach (var cell in cells)
                    if (DrawCell(cell))
                        over = cell;
            ImGui.End();
        }

        ImGui.PopStyleVar(3);
        if (over?.Input != hovered?.Input) pending = null;
        hovered = over;
        hoveredAt = Environment.TickCount64;
        if (over != null)
        {
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Middle)) mouse = MouseMiddle;
            else if (ImGui.IsMouseClicked((ImGuiMouseButton)3)) mouse = Mouse4;
            else if (ImGui.IsMouseClicked((ImGuiMouseButton)4)) mouse = Mouse5;
        }

        DrawPanel();
    }

    private bool DrawCell(Cell cell)
    {
        var binds = Keybinds();
        if (cell.Input >= binds.Length) return false;
        ImGui.SetCursorScreenPos(cell.Min);
        ImGui.InvisibleButton($"##bind{cell.Input}", cell.Max - cell.Min);
        var over = ImGui.IsItemHovered();
        var dl = ImGui.GetWindowDrawList();
        var changed = before.ContainsKey(cell.Input);
        dl.AddRectFilled(cell.Min, cell.Max, Theme.U32(over ? Theme.Alpha(Theme.Cfg.Accent, 0.45f) : Theme.Alpha(Theme.Cfg.Background, 0.72f)));
        dl.AddRect(cell.Min, cell.Max, Theme.U32(over || changed ? Theme.Cfg.Accent : Theme.Border), 0, ImDrawFlags.None, over ? 2f : 1f);
        var first = NameOf(binds[cell.Input].KeySettings[0], true);
        var second = NameOf(binds[cell.Input].KeySettings[1], true);
        var lines = second.Length == 0 ? 1 : 2;
        var height = ImGui.GetTextLineHeight();
        var center = (cell.Min + cell.Max) / 2;
        dl.PushClipRect(cell.Min, cell.Max, true);
        Line(first, 0);
        if (lines == 2) Line(second, 1);
        dl.PopClipRect();
        return over;

        void Line(string text, int index) =>
            Theme.ShadowText(dl, new Vector2(MathF.Round(center.X - ImGui.CalcTextSize(text).X / 2), MathF.Round(center.Y - height * lines / 2 + index * height)), Theme.Text, text);
    }

    private void DrawPanel()
    {
        var vp = ImGuiHelpers.MainViewport;
        ImGui.SetNextWindowPos(vp.Pos + new Vector2(vp.Size.X / 2, 40 * Theme.Scale), ImGuiCond.Appearing, new Vector2(0.5f, 0));
        if (ImGui.Begin("Keybinds##lumen_keybinds", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing))
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Keybind mode");
            ImGui.SameLine();
            if (ImGui.Button("Done")) Active = false;
            if (before.Count > 0)
            {
                ImGui.SameLine();
                if (ImGui.Button("Undo all")) UndoAll();
            }

            ImGui.TextColored(Theme.Muted, "Hover a hotbar slot and press a key  -  Esc: remove its keybind");
            if (GameEditorOpen()) ImGui.TextColored(Theme.Warning, "Close the game's Keybind window first.");
            else if (bars.Count == 0) ImGui.TextColored(Theme.Warning, "No hotbar on screen.");
            else if (message.Length > 0) ImGui.TextColored(warning ? Theme.Warning : Theme.Cfg.Accent, message);
        }

        ImGui.End();
    }
}
