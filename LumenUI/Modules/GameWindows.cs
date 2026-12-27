using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using LumenUI.Core;

namespace LumenUI.Modules;

/// <summary>
/// Fenêtres et éléments du HUD du jeu : déplacement en mode édition et teinte aux couleurs du thème.
/// Le jeu est modifié dans <see cref="Update"/> ; <see cref="Draw"/> ne travaille que sur des copies.
/// </summary>
public sealed class GameWindows(GameArt art)
{
    private readonly record struct Target(string Name, string Label, Vector2 Position, Vector2 Size, bool Visible);

    // Images laissées au jeu pour placer une fenêtre qui s'ouvre, avant de suivre les déplacements du joueur.
    private const int SettleFrames = 5;
    private const int SaveDelay = 1000;

    private static readonly Dictionary<string, string> Labels = new()
    {
        ["_ActionCross"] = "Barre croisée",
        ["_ActionDoubleCrossL"] = "Barre croisée gauche",
        ["_ActionDoubleCrossR"] = "Barre croisée droite",
        ["_ParameterWidget"] = "PV et PM",
        ["_PartyList"] = "Équipe",
        ["_AllianceList1"] = "Alliance 1",
        ["_AllianceList2"] = "Alliance 2",
        ["_EnemyList"] = "Ennemis",
        ["_TargetInfo"] = "Cible",
        ["_TargetInfoMainTarget"] = "Cible : vie",
        ["_TargetInfoBuffDebuff"] = "Cible : effets",
        ["_TargetInfoCastBar"] = "Cible : incantation",
        ["_FocusTargetInfo"] = "Cible de focalisation",
        ["_CastBar"] = "Incantation",
        ["_LimitBreak"] = "Transcendance",
        ["_Exp"] = "Expérience",
        ["_Status"] = "Effets",
        ["_NaviMap"] = "Mini-carte du jeu",
        ["_DTR"] = "Infos serveur",
        ["_Money"] = "Gils",
        ["_BagWidget"] = "Place dans les sacs",
        ["_MainCommand"] = "Menu principal",
        ["_ToDoList"] = "Suivi des quêtes",
        ["_Notification"] = "Notifications",
        ["ScenarioTree"] = "Épopée",
        ["ChatLog"] = "Discussion",
        ["Talk"] = "Dialogues",
        ["Character"] = "Personnage",
        ["Inventory"] = "Inventaire",
        ["InventoryLarge"] = "Inventaire",
        ["InventoryExpansion"] = "Inventaire",
        ["ArmouryBoard"] = "Arsenal",
        ["AreaMap"] = "Carte",
        ["Currency"] = "Monnaies",
        ["Teleport"] = "Téléportation",
        ["Social"] = "Contacts",
        ["ContentsFinder"] = "Outil de mission",
        ["RecipeNote"] = "Carnet d'artisanat",
        ["ActionMenu"] = "Actions",
        ["Macro"] = "Macros",
        ["GearSetList"] = "Tenues",
    };

    // Affichés en mode édition même quand ils sont vides, pour pouvoir les placer hors combat.
    private static readonly HashSet<string> Transient =
        ["_CastBar", "_TargetInfo", "_FocusTargetInfo", "_EnemyList", "_PartyList", "_LimitBreak"];

    // Éléments techniques, ou placés par le jeu selon la souris ou un personnage.
    private static readonly string[] Ignored =
        ["_Image", "_HudLayout", "_QTE", "_MiniTalk", "_CharaSelect", "_TargetCursor", "ContextMenu", "ContextIconMenu", "AddonContextSub", "Tooltip"];

    private readonly Dictionary<string, (short X, short Y)> native = []; // position voulue par le jeu
    private readonly Dictionary<string, (short X, short Y)> applied = []; // dernière position posée par LumenUI
    private readonly Dictionary<string, int> openFrames = [];
    private readonly HashSet<string> moved = []; // déplacés à la souris depuis la dernière mise à jour
    private readonly Dictionary<(string Window, uint Node), (byte R, byte G, byte B)> colors = [];
    private List<Target> targets = [];
    private Vector2 screen;
    private Vector2 dragOffset;
    private long saveAt;

    private static Config Cfg => Theme.Cfg;

    public void Enable() => Services.Addons.RegisterListener(AddonEvent.PreDraw, OnPreDraw);

    public void Disable() => Services.Addons.UnregisterListener(AddonEvent.PreDraw, OnPreDraw);

    /// <summary>
    /// Teinte posée juste avant l'affichage : pendant une animation (déplacement, changement de fenêtre active),
    /// le jeu remet ses couleurs à chaque image, après Framework.Update.
    /// </summary>
    private unsafe void OnPreDraw(AddonEvent type, AddonArgs args)
    {
        if (!Cfg.GameWindowsSkin || art.FramesLive) return;
        var addon = (AtkUnitBase*)(nint)args.Addon;
        if (addon == null || !addon->IsReady || addon->WindowNode == null) return;
        Tint(addon, args.AddonName);
    }

    public unsafe void Update(bool editing)
    {
        if (!Cfg.GameWindowsMove && applied.Count > 0) RestorePositions();
        if ((!Cfg.GameWindowsSkin || art.FramesLive) && colors.Count > 0) RestoreColors();
        if (saveAt != 0 && Environment.TickCount64 >= saveAt) SaveNow();

        var found = new List<Target>();
        var seen = new HashSet<string>();
        var manager = RaptureAtkUnitManager.Instance();
        // L'éditeur de HUD du jeu garde la main tant qu'il est ouvert.
        var layout = Services.Gui.GetAddonByName("_HudLayoutScreen");
        var move = Cfg.GameWindowsMove && screen.X > 0 && screen.Y > 0 && (layout.IsNull || !layout.IsVisible);
        if (manager != null && move)
        {
            var entries = manager->AllLoadedUnitsList.Entries;
            var count = Math.Min(manager->AllLoadedUnitsList.Count, entries.Length);
            for (var i = 0; i < count; i++)
            {
                var addon = entries[i].Value;
                // HostId : morceau d'une autre fenêtre, qui se déplace avec elle.
                if (addon == null || !addon->IsReady || addon->RootNode == null || addon->HostId != 0) continue;
                var isWindow = addon->WindowNode != null;
                var visible = addon->IsVisible && addon->RootNode->IsVisible();
                if (isWindow && !visible) continue;
                var name = addon->NameString;
                if (!IsMovable(name, isWindow)) continue;
                var size = new Vector2(addon->GetScaledWidth(true), addon->GetScaledHeight(true));
                if (size.X < 8 || size.Y < 8 || (size.X >= screen.X * 0.95f && size.Y >= screen.Y * 0.95f)) continue;
                if (!seen.Add(name)) continue;
                Place(addon, name, size, isWindow);
                if (editing && (visible || Transient.Contains(name)))
                    found.Add(new Target(name, LabelOf(name), new Vector2(addon->X, addon->Y), size, visible));
            }
        }

        foreach (var name in openFrames.Keys.Where(n => !seen.Contains(n)).ToList()) openFrames.Remove(name);
        moved.Clear();
        // ImGui met les nouveaux calques derrière : les petits d'abord, pour qu'un grand ne les recouvre pas.
        found.Sort((a, b) => (a.Size.X * a.Size.Y).CompareTo(b.Size.X * b.Size.Y));
        targets = found;
    }

    /// <summary>Rend au jeu ses positions et ses couleurs. À appeler dans le fil du jeu.</summary>
    public void Restore()
    {
        if (saveAt != 0) SaveNow();
        RestorePositions();
        RestoreColors();
    }

    public void ResetPositions() => Cfg.GamePositions.Clear();

    private void SaveNow()
    {
        saveAt = 0;
        Cfg.Save();
    }

    private void SaveSoon() => saveAt = Environment.TickCount64 + SaveDelay;

    private static bool IsMovable(string name, bool isWindow)
    {
        foreach (var prefix in Ignored)
            if (name.StartsWith(prefix, StringComparison.Ordinal))
                return false;
        return isWindow || name.StartsWith('_') || name.StartsWith("JobHud", StringComparison.Ordinal) || Labels.ContainsKey(name);
    }

    private static string LabelOf(string name)
    {
        if (Labels.TryGetValue(name, out var label)) return label;
        if (name == "_ActionBar") return "Barre d'actions 1";
        if (name.StartsWith("_ActionBar", StringComparison.Ordinal) && int.TryParse(name.AsSpan(10), out var bar)) return $"Barre d'actions {bar + 1}";
        if (name.StartsWith("_StatusCustom", StringComparison.Ordinal)) return "Effets " + name[13..];
        return name.StartsWith("JobHud", StringComparison.Ordinal) ? "Jauge de job" : name.TrimStart('_');
    }

    /// <summary>Le centre reste à l'écran : l'élément peut toucher un bord malgré ses marges, sans jamais être perdu.</summary>
    private static Vector2 KeepReachable(Vector2 position, Vector2 size, Vector2 area) => Vector2.Clamp(position, -size / 2, area - size / 2);

    private unsafe void Place(AtkUnitBase* addon, string name, Vector2 size, bool isWindow)
    {
        (short X, short Y) current = (addon->X, addon->Y);
        var ours = applied.TryGetValue(name, out var last) && last == current;
        var frames = openFrames.GetValueOrDefault(name);
        if (isWindow) openFrames[name] = Math.Min(frames + 1, SettleFrames);

        if (!Cfg.GamePositions.TryGetValue(name, out var saved))
        {
            if (ours && native.TryGetValue(name, out var original)) addon->SetPosition(original.X, original.Y);
            applied.Remove(name);
            native.Remove(name);
            return;
        }

        if (isWindow && frames >= SettleFrames && !moved.Contains(name))
        {
            // Fenêtre déjà ouverte : si le joueur la déplace par sa barre de titre, on retient sa nouvelle place.
            if (ours) return;
            Cfg.GamePositions[name] = new Vector2(current.X, current.Y) / screen;
            applied[name] = native[name] = current;
            SaveSoon();
            return;
        }

        var p = KeepReachable(saved * screen, size, screen);
        var target = ((short)MathF.Round(p.X), (short)MathF.Round(p.Y));
        if (!ours) native[name] = current;
        if (current != target) addon->SetPosition(target.Item1, target.Item2);
        applied[name] = target;
    }

    private unsafe void RestorePositions()
    {
        foreach (var (name, position) in applied)
        {
            var addon = Services.Gui.GetAddonByName<AtkUnitBase>(name);
            if (addon == null || !addon->IsReady || !native.TryGetValue(name, out var original)) continue;
            if ((addon->X, addon->Y) == position) addon->SetPosition(original.X, original.Y);
        }

        applied.Clear();
        native.Clear();
        openFrames.Clear();
    }

    /// <summary>Teinte le cadre et le fond d'une fenêtre. Le texte et le contenu gardent leurs couleurs.</summary>
    private unsafe void Tint(AtkUnitBase* addon, string name)
    {
        var component = addon->WindowNode->Component;
        if (component == null || component->UldManager.NodeList == null) return;
        // Le fond du thème sombre du jeu est un gris d'environ 20 % : ce rapport l'amène à la couleur du thème.
        var frame = Multiplier(Cfg.Background * 5);
        var ornament = Multiplier(Cfg.Accent);
        for (var i = 0; i < component->UldManager.NodeListCount; i++)
        {
            var node = component->UldManager.NodeList[i];
            if (node == null || node->Type is not (NodeType.NineGrid or NodeType.Image)) continue;
            var color = node->Type == NodeType.NineGrid ? frame : ornament;
            var current = (node->MultiplyRed, node->MultiplyGreen, node->MultiplyBlue);
            if (current == color) continue;
            colors.TryAdd((name, node->NodeId), current);
            SetColor(node, color);
        }
    }

    /// <summary>100 laisse la couleur du jeu intacte.</summary>
    private static (byte R, byte G, byte B) Multiplier(Vector4 color)
    {
        static byte Channel(float c) => (byte)Math.Clamp(100 + (c * 100 - 100) * Cfg.GameSkinStrength, 10, 100);
        return (Channel(color.X), Channel(color.Y), Channel(color.Z));
    }

    private static unsafe void SetColor(AtkResNode* node, (byte R, byte G, byte B) color)
    {
        (node->MultiplyRed, node->MultiplyGreen, node->MultiplyBlue) = color;
        node->IsDirty = true;
    }

    private unsafe void RestoreColors()
    {
        foreach (var window in colors.Keys.Select(k => k.Window).Distinct())
        {
            var addon = Services.Gui.GetAddonByName<AtkUnitBase>(window);
            if (addon == null || !addon->IsReady || addon->WindowNode == null) continue;
            var component = addon->WindowNode->Component;
            if (component == null || component->UldManager.NodeList == null) continue;
            for (var i = 0; i < component->UldManager.NodeListCount; i++)
            {
                var node = component->UldManager.NodeList[i];
                if (node != null && colors.TryGetValue((window, node->NodeId), out var color)) SetColor(node, color);
            }
        }

        colors.Clear();
    }

    public void Draw(bool editing, IReadOnlyList<HudElement> hud)
    {
        var vp = ImGuiHelpers.MainViewport;
        screen = vp.Size;
        if (!editing || !Cfg.GameWindowsMove) return;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        foreach (var t in targets) DrawMover(t, vp.Pos, vp.Size, hud);
        ImGui.PopStyleVar(3);
    }

    private void DrawMover(Target t, Vector2 vpPos, Vector2 vpSize, IReadOnlyList<HudElement> hud)
    {
        var min = vpPos + t.Position;
        var max = min + t.Size;
        ImGui.SetNextWindowPos(min);
        ImGui.SetNextWindowSize(t.Size);
        if (ImGui.Begin($"##lumen_mover_{t.Name}", HudElement.OverlayFlags))
        {
            ImGui.InvisibleButton("##drag", t.Size);
            var hovered = ImGui.IsItemHovered();
            var active = ImGui.IsItemActive();
            if (ImGui.IsItemActivated()) dragOffset = ImGui.GetMousePos() - min;
            if (active && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            {
                var target = ImGui.GetMousePos() - dragOffset;
                if (!ImGui.GetIO().KeyShift) target = Snapping.Snap(target, t.Size, vpPos, vpSize, Others(t.Name, vpPos, hud));
                Cfg.GamePositions[t.Name] = KeepReachable(target - vpPos, t.Size, vpSize) / vpSize;
                moved.Add(t.Name);
                SaveSoon();
            }
            else if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Right) && Cfg.GamePositions.Remove(t.Name))
            {
                SaveSoon();
            }

            var dl = ImGui.GetWindowDrawList();
            var color = Cfg.GamePositions.ContainsKey(t.Name) ? Cfg.Accent : Theme.Muted;
            var fill = active ? 0.40f : hovered ? 0.30f : t.Visible ? 0.16f : 0.08f;
            dl.AddRectFilled(min, max, Theme.U32(Theme.Alpha(color, fill)));
            dl.AddRect(min, max, Theme.U32(color), 0, ImDrawFlags.None, 1);
            Theme.ShadowText(dl, min + new Vector2(5, 3) * Theme.Scale, Theme.Text, t.Label);
            if (hovered && !active) ImGui.SetTooltip($"{t.Label}\nGlisser : déplacer\nClic droit : rendre sa place d'origine");
        }

        ImGui.End();
    }

    private IEnumerable<(Vector2 Min, Vector2 Max)> Others(string name, Vector2 vpPos, IReadOnlyList<HudElement> hud)
    {
        foreach (var e in hud)
            if (e.Enabled)
                yield return (e.Min, e.Max);
        foreach (var t in targets)
            if (t.Name != name)
                yield return (vpPos + t.Position, vpPos + t.Position + t.Size);
    }
}
