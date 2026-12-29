using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using LumenUI.Core;
using LuminaMap = Lumina.Excel.Sheets.Map;
using LuminaMarker = Lumina.Excel.Sheets.MapMarker;

namespace LumenUI.Modules;

public sealed class Minimap(GameArt art, MainMenu menu, Action openOptions) : HudElement("minimap", "Minimap", new Vector2(0.92f, 0.16f))
{
    private const float TextureSize = 2048f;

    private uint mapId;
    private string texturePath = "";
    private string placeName = "";
    private float mapScale = 1;
    private Vector2 mapOffset;
    private readonly List<(uint Icon, Vector2 Pixel, string Name)> staticMarkers = [];

    public override bool Enabled => Cfg.MinimapEnabled;
    protected override Vector2 Size => new(Cfg.MinimapSize * Theme.Scale);
    private static float ButtonSize => MathF.Round(24 * Theme.Scale);
    private static bool ButtonsLeft => Cfg.MinimapButtonCorner is Corner.TopLeft or Corner.BottomLeft;
    private static bool ButtonsTop => Cfg.MinimapButtonCorner is Corner.TopLeft or Corner.TopRight;

    /// <summary>Repliée, la carte garde le bord où sont ses boutons : ils restent sous la souris.</summary>
    protected override (Vector2 Min, Vector2 Max) Shown(Vector2 min, Vector2 max)
    {
        if (!Cfg.MinimapCollapsed) return (min, max);
        return ButtonsTop ? (min, new Vector2(max.X, min.Y + ButtonSize)) : (new Vector2(min.X, max.Y - ButtonSize), max);
    }

    /// <summary>Position du monde (x, z) vers pixel de la texture de carte.</summary>
    internal static Vector2 WorldToPixel(Vector2 world, Vector2 offset, float scale) => (world + offset) * scale + new Vector2(TextureSize / 2);

    /// <summary>Coordonnées affichées par le jeu.</summary>
    internal static Vector2 PixelToCoord(Vector2 pixel, float scale) => new Vector2(41f / scale) * (pixel / TextureSize) + Vector2.One;

    private void LoadMap(uint id)
    {
        mapId = id;
        texturePath = "";
        staticMarkers.Clear();
        if (!Services.Data.GetExcelSheet<LuminaMap>().TryGetRow(id, out var map)) return;
        var key = map.Id.ExtractText();
        if (key.Length == 0) return;
        texturePath = $"ui/map/{key}/{key.Replace("/", "")}_m.tex";
        mapScale = map.SizeFactor / 100f;
        if (mapScale <= 0) mapScale = 1;
        mapOffset = new Vector2(map.OffsetX, map.OffsetY);
        placeName = map.PlaceName.ValueNullable?.Name.ExtractText() ?? "";

        if (!Services.Data.GetSubrowExcelSheet<LuminaMarker>().TryGetRow(map.MapMarkerRange, out var markers)) return;
        foreach (var m in markers)
            if (m.Icon != 0)
                staticMarkers.Add((m.Icon, new Vector2(m.X, m.Y), m.PlaceNameSubtext.ValueNullable?.Name.ExtractText() ?? ""));
    }

    protected override void DrawContent(ImDrawListPtr dl, Vector2 min, Vector2 max, bool interactive)
    {
        // En mode édition la carte est toujours dépliée, pour la placer à sa vraie taille.
        var collapsed = Cfg.MinimapCollapsed && interactive;
        var side = new Vector2(ButtonSize);
        var y = ButtonsTop ? min.Y : max.Y - side.Y;
        var (left, right) = (new Vector2(min.X, y), new Vector2(max.X - side.X, y));
        var (menuAt, foldAt) = ButtonsLeft ? (left, right) : (right, left);

        // Les boutons sont posés avant la carte pour recevoir le clic, et dessinés après elle.
        var (menuHovered, menuClicked) = Cfg.MinimapButton && interactive ? Button("##lumen", menuAt, side) : (false, false);
        if (menuHovered && ImGui.IsMouseClicked(ImGuiMouseButton.Right)) openOptions();
        var (foldHovered, foldClicked) = interactive ? Button("##fold", foldAt, side) : (false, false);

        if (collapsed) DrawBar(dl, min, max);
        else DrawMap(dl, min, max, interactive);

        if (Cfg.MinimapButton) DrawMenuButton(dl, menuAt, menuAt + side, menuHovered);
        DrawFoldButton(dl, foldAt, foldAt + side, foldHovered, collapsed);
        if (menuClicked) menu.ToggleBeside(min, max);
        if (menuHovered) ImGui.SetTooltip("LumenUI\nLeft-click: menu\nRight-click: options");
        if (foldHovered) ImGui.SetTooltip(collapsed ? "Show the minimap" : "Minimize the minimap");
        if (!foldClicked) return;
        Cfg.MinimapCollapsed = !Cfg.MinimapCollapsed;
        Cfg.Save();
    }

    private static (bool Hovered, bool Clicked) Button(string id, Vector2 at, Vector2 side)
    {
        ImGui.SetCursorScreenPos(at);
        var clicked = ImGui.InvisibleButton(id, side);
        return (ImGui.IsItemHovered(), clicked);
    }

    private static void DrawPlate(ImDrawListPtr dl, Vector2 min, Vector2 max, bool hovered)
    {
        dl.AddRectFilled(min, max, Theme.U32(Theme.Alpha(hovered ? Theme.Lighten(Theme.Panel, 0.08f) : Cfg.Background, 0.95f)));
        dl.AddRect(min, max, Theme.U32(Theme.Alpha(Cfg.Accent, 0.85f)), 0, ImDrawFlags.None, 1.5f);
    }

    /// <summary>Un moins pour replier la carte, un plus pour la rouvrir.</summary>
    private static void DrawFoldButton(ImDrawListPtr dl, Vector2 min, Vector2 max, bool hovered, bool collapsed)
    {
        DrawPlate(dl, min, max, hovered);
        var center = (min + max) / 2;
        var arm = MathF.Round((max.X - min.X) * 0.22f);
        var thick = Math.Max(1f, MathF.Round(Theme.Scale));
        var color = Theme.U32(hovered ? Theme.Text : Cfg.Accent);
        dl.AddRectFilled(center - new Vector2(arm, thick), center + new Vector2(arm, thick), color);
        if (collapsed) dl.AddRectFilled(center - new Vector2(thick, arm), center + new Vector2(thick, arm), color);
    }

    /// <summary>Carte repliée : une barre avec les coordonnées. Un clic ouvre la grande carte, comme sur la mini-carte.</summary>
    private void DrawBar(ImDrawListPtr dl, Vector2 min, Vector2 max)
    {
        dl.AddRectFilled(min, max, Theme.U32(Theme.Alpha(Cfg.Background, Cfg.Background.W * Cfg.MinimapOpacity)));
        Border(dl, min, max, 0);
        var id = Services.Client.MapId;
        if (id != mapId) LoadMap(id);
        if (Services.Objects.LocalPlayer is { } player && texturePath.Length > 0)
        {
            var text = CoordText(WorldToPixel(new Vector2(player.Position.X, player.Position.Z), mapOffset, mapScale));
            Theme.ShadowText(dl, (min + max - ImGui.CalcTextSize(text)) / 2, Theme.Text, text);
        }

        ImGui.SetCursorScreenPos(min);
        if (ImGui.InvisibleButton("##map", max - min)) OpenFullMap();
        if (ImGui.IsItemHovered() && placeName.Length > 0) ImGui.SetTooltip(placeName);
    }

    private string CoordText(Vector2 pixel)
    {
        var coord = PixelToCoord(pixel, mapScale);
        return FormattableString.Invariant($"{coord.X:0.0}  {coord.Y:0.0}");
    }

    /// <summary>Petit éclat de lumière sur une case plate, aux couleurs du thème.</summary>
    private static void DrawMenuButton(ImDrawListPtr dl, Vector2 min, Vector2 max, bool hovered)
    {
        DrawPlate(dl, min, max, hovered);
        var center = (min + max) / 2;
        var arm = (max.X - min.X) * 0.33f;
        Star(arm * 1.35f, 0.42f, Theme.Alpha(Cfg.Accent, hovered ? 0.45f : 0.28f));
        Star(arm, 0.26f, hovered ? Theme.Text : Cfg.Accent);

        void Star(float radius, float waist, Vector4 color)
        {
            var c = Theme.U32(color);
            var thin = radius * waist;
            dl.AddQuadFilled(center - new Vector2(0, radius), center + new Vector2(thin, 0), center + new Vector2(0, radius), center - new Vector2(thin, 0), c);
            dl.AddQuadFilled(center - new Vector2(radius, 0), center - new Vector2(0, thin), center + new Vector2(radius, 0), center + new Vector2(0, thin), c);
        }
    }

    private void DrawMap(ImDrawListPtr dl, Vector2 min, Vector2 max, bool interactive)
    {
        var s = Theme.Scale;
        var size = max.X - min.X;
        const float rounding = 0; // toujours carrée, à la manière d'ElvUI
        var alpha = Cfg.MinimapOpacity;
        dl.AddRectFilled(min, max, Theme.U32(Theme.Alpha(Cfg.Background, Cfg.Background.W * alpha)), rounding);

        var player = Services.Objects.LocalPlayer;
        var id = Services.Client.MapId;
        if (id != mapId) LoadMap(id);
        if (player == null || texturePath.Length == 0)
        {
            Border(dl, min, max, rounding);
            return;
        }

        var playerPixel = WorldToPixel(new Vector2(player.Position.X, player.Position.Z), mapOffset, mapScale);
        // Portion de texture visible. Aux bords de la carte, la vue s'arrête et la flèche se décale.
        var half = Math.Min(TextureSize / 2, size / s / 2 * 1.6f / Cfg.MinimapZoom);
        var center = Vector2.Clamp(playerPixel, new Vector2(half), new Vector2(TextureSize - half));
        var ratio = size / (half * 2);
        var middle = (min + max) / 2;
        Vector2 ToScreen(Vector2 pixel) => middle + (pixel - center) * ratio;

        if (Services.Textures.GetFromGame(texturePath).TryGetWrap(out var wrap, out _))
        {
            dl.AddImageRounded(wrap.Handle, min, max, (center - new Vector2(half)) / TextureSize, (center + new Vector2(half)) / TextureSize,
                Theme.U32(new Vector4(1, 1, 1, alpha)), rounding);
        }

        var mouse = ImGui.GetMousePos();
        string? hoverText = null;
        var iconHalf = 11 * s;

        bool Visible(Vector2 p, float margin) =>
            p.X >= min.X + margin && p.X <= max.X - margin && p.Y >= min.Y + margin && p.Y <= max.Y - margin;

        void Marker(uint icon, Vector2 p, float h, string name)
        {
            Theme.Icon(dl, icon, false, p - new Vector2(h), p + new Vector2(h));
            if (name.Length > 0 && Math.Abs(mouse.X - p.X) < h && Math.Abs(mouse.Y - p.Y) < h) hoverText = name;
        }

        if (Cfg.MinimapStaticIcons)
        {
            foreach (var (icon, pixel, name) in staticMarkers)
            {
                var p = ToScreen(pixel);
                if (Visible(p, iconHalf)) Marker(icon, p, iconHalf, name);
            }
        }

        if (Cfg.MinimapQuestIcons)
        {
            foreach (var (icon, world, radius) in EventMarkers(id))
            {
                var p = ToScreen(WorldToPixel(world, mapOffset, mapScale));
                if (!Visible(p, iconHalf)) continue;
                if (radius > 1)
                {
                    dl.PushClipRect(min, max, true);
                    dl.AddCircleFilled(p, Math.Min(radius * mapScale * ratio, size), Theme.U32(Theme.Alpha(Cfg.Accent, 0.16f)));
                    dl.PopClipRect();
                }

                Marker(icon, p, iconHalf, "");
            }
        }

        if (Cfg.MinimapParty) DrawParty(dl, player.EntityId, ToScreen, Visible, mouse, s, ref hoverText);
        DrawPlayer(dl, ToScreen(playerPixel), player.Rotation, s);
        Border(dl, min, max, rounding);

        var text = CoordText(playerPixel);
        var ts = ImGui.CalcTextSize(text);
        Theme.ShadowText(dl, new Vector2(middle.X - ts.X / 2, max.Y - ts.Y - 7 * s), Theme.Text, text);
        if (placeName.Length > 0)
        {
            var ns = ImGui.CalcTextSize(placeName);
            Theme.ShadowText(dl, new Vector2(middle.X - ns.X / 2, min.Y + 6 * s), Theme.Text, placeName);
        }

        if (!interactive) return;
        ImGui.SetCursorScreenPos(min);
        if (ImGui.InvisibleButton("##map", max - min)) OpenFullMap();
        if (!ImGui.IsItemHovered()) return;
        var wheel = ImGui.GetIO().MouseWheel;
        if (wheel != 0)
        {
            Cfg.MinimapZoom = Math.Clamp(Cfg.MinimapZoom * MathF.Pow(1.15f, wheel), 0.4f, 6f);
            Cfg.Save();
        }

        if (hoverText != null) ImGui.SetTooltip(hoverText);
    }

    private static void Border(ImDrawListPtr dl, Vector2 min, Vector2 max, float rounding)
    {
        dl.AddRect(min, max, Theme.U32(new Vector4(0, 0, 0, 0.6f)), rounding, ImDrawFlags.None, 4);
        dl.AddRect(min, max, Theme.U32(Theme.Alpha(Cfg.Accent, 0.85f)), rounding, ImDrawFlags.None, 1.5f);
    }

    private static void DrawPlayer(ImDrawListPtr dl, Vector2 p, float rotation, float s)
    {
        // Rotation 0 = sud ; l'axe z du jeu descend à l'écran.
        var f = new Vector2(MathF.Sin(rotation), MathF.Cos(rotation));
        var side = new Vector2(-f.Y, f.X);
        void Arrow(float k, Vector4 color)
        {
            var tip = p + f * 10 * k * s;
            var back = p - f * 3 * k * s;
            var l = p - f * 7 * k * s + side * 7 * k * s;
            var r = p - f * 7 * k * s - side * 7 * k * s;
            dl.AddTriangleFilled(tip, l, back, Theme.U32(color));
            dl.AddTriangleFilled(tip, back, r, Theme.U32(color));
        }

        Arrow(1.35f, new Vector4(0, 0, 0, 0.85f));
        Arrow(1f, Theme.Text);
    }

    private void DrawParty(ImDrawListPtr dl, uint self, Func<Vector2, Vector2> toScreen, Func<Vector2, float, bool> visible, Vector2 mouse, float s, ref string? hover)
    {
        var map = Services.Data.GetExcelSheet<LuminaMap>().GetRowOrDefault(Services.Client.MapId);
        if (map is not { } m) return;
        var scale = Math.Max(0.01f, m.SizeFactor / 100f);
        foreach (var member in Services.Party)
        {
            if (member.EntityId == self || member.Territory.RowId != Services.Client.TerritoryType) continue;
            var pos = member.GameObject?.Position ?? member.Position;
            var p = toScreen(WorldToPixel(new Vector2(pos.X, pos.Z), new Vector2(m.OffsetX, m.OffsetY), scale));
            var half = 8 * s;
            if (!visible(p, half)) continue;
            if (!art.DrawJob(dl, member.ClassJob.RowId, p - new Vector2(half), p + new Vector2(half)))
            {
                dl.AddCircleFilled(p, 6 * s, Theme.U32(new Vector4(0, 0, 0, 0.85f)));
                dl.AddCircleFilled(p, 4.5f * s, Theme.U32(Cfg.Accent));
            }

            if (Vector2.Distance(mouse, p) < half) hover = member.Name.TextValue;
        }
    }

    /// <summary>Quêtes et événements déjà affichés par la carte du jeu.</summary>
    private static unsafe List<(uint Icon, Vector2 World, float Radius)> EventMarkers(uint currentMap)
    {
        var result = new List<(uint, Vector2, float)>();
        var agent = AgentMap.Instance();
        if (agent == null) return result;
        foreach (ref readonly var m in agent->EventMarkers.AsSpan())
        {
            if (m.IconId == 0 || m.MapId != currentMap) continue;
            // Ne pas lire m.TooltipString : le jeu peut avoir déjà libéré ce texte, et le lire ferme le jeu.
            result.Add((m.IconId, new Vector2(m.Position.X, m.Position.Z), m.Radius));
        }

        return result;
    }

    private static unsafe void OpenFullMap()
    {
        var agent = AgentMap.Instance();
        if (agent != null) agent->OpenMapByMapId(Services.Client.MapId, Services.Client.TerritoryType);
    }
}
