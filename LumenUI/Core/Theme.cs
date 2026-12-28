using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace LumenUI.Core;

/// <summary>Couleurs et briques de dessin communes à tous les modules.</summary>
public static class Theme
{
    public static Config Cfg = null!;
    /// <summary>Ouvre le menu de LumenUI à cet endroit ; posé par Plugin.</summary>
    public static Action<Vector2>? OpenMenu;

    public static readonly Vector4 Text = new(0.92f, 0.94f, 0.97f, 1f);
    public static readonly Vector4 Muted = new(0.58f, 0.63f, 0.71f, 1f);
    public static readonly Vector4 Warning = new(0.98f, 0.66f, 0.30f, 1f);

    public static float Scale => ImGuiHelpers.GlobalScale;
    public static Vector4 Panel => Lighten(Cfg.Background, 0.045f);
    public static Vector4 Border => Lighten(Cfg.Background, 0.12f);
    /// <summary>Contour d'une fenêtre du jeu au repos.</summary>
    public static Vector4 Frame => Lighten(Cfg.Background, 0.175f);
    /// <summary>Contour de la fenêtre du jeu active.</summary>
    public static Vector4 ActiveFrame => Cfg.ActiveFrame switch
    {
        ActiveFrameMode.Custom => Cfg.ActiveFrameColor,
        ActiveFrameMode.None => Frame,
        _ => Cfg.Accent,
    };

    public static uint U32(Vector4 c) => ImGui.ColorConvertFloat4ToU32(c);
    public static Vector4 Alpha(Vector4 c, float a) => c with { W = a };

    public static Vector4 Lighten(Vector4 c, float by) => new(
        Math.Min(1, c.X + by), Math.Min(1, c.Y + by), Math.Min(1, c.Z + by), c.W);

    public static Vector4 Rarity(byte rarity) => rarity switch
    {
        2 => new(0.45f, 0.86f, 0.48f, 1f),
        3 => new(0.36f, 0.62f, 0.98f, 1f),
        4 => new(0.70f, 0.48f, 0.95f, 1f),
        7 => new(0.95f, 0.55f, 0.75f, 1f),
        _ => new(0.62f, 0.66f, 0.73f, 1f),
    };

    private const int Colors = 17;
    private const int Vars = 7;

    public static void Push()
    {
        var s = Scale;
        var a = Cfg.Accent;
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Cfg.Background);
        ImGui.PushStyleColor(ImGuiCol.PopupBg, Alpha(Panel, 0.98f));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.Border, Border);
        ImGui.PushStyleColor(ImGuiCol.Text, Text);
        ImGui.PushStyleColor(ImGuiCol.TextDisabled, Muted);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, Panel);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Lighten(Panel, 0.05f));
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, Lighten(Panel, 0.08f));
        ImGui.PushStyleColor(ImGuiCol.Button, Panel);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Alpha(a, 0.35f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Alpha(a, 0.55f));
        ImGui.PushStyleColor(ImGuiCol.Header, Alpha(a, 0.25f));
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, Alpha(a, 0.35f));
        ImGui.PushStyleColor(ImGuiCol.CheckMark, a);
        ImGui.PushStyleColor(ImGuiCol.SliderGrab, a);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarBg, Vector4.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, Cfg.Rounding * s);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, Cfg.Rounding * s * 0.75f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, Cfg.Rounding * s * 0.5f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 1f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14, 12) * s);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(8, 5) * s);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, 9f * s);
    }

    public static void Pop()
    {
        ImGui.PopStyleVar(Vars);
        ImGui.PopStyleColor(Colors);
    }

    /// <summary>Titre de fenêtre maison, avec les boutons du menu et de fermeture.</summary>
    public static void Header(string title, string? detail, ref bool open)
    {
        var s = Scale;
        var dl = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var h = ImGui.GetFrameHeight();
        dl.AddRectFilled(pos + new Vector2(0, h * 0.18f), pos + new Vector2(3 * s, h * 0.82f), U32(Cfg.Accent), 2 * s);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 12 * s);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(title);
        if (!string.IsNullOrEmpty(detail))
        {
            ImGui.SameLine();
            ImGui.TextColored(Muted, detail);
        }

        var gap = 4 * s;
        ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - (OpenMenu == null ? h : 2 * h + gap));
        if (OpenMenu != null)
        {
            var at = ImGui.GetCursorScreenPos() + new Vector2(0, h + gap);
            if (IconButton("##menu", FontAwesomeIcon.Bars, "LumenUI menu")) OpenMenu(at);
            ImGui.SameLine(0, gap);
        }

        if (IconButton("##close", FontAwesomeIcon.Times, "Close")) open = false;
        ImGui.Dummy(new Vector2(0, 2 * s));
    }

    public static bool IconButton(string id, FontAwesomeIcon icon, string tooltip)
    {
        var size = new Vector2(ImGui.GetFrameHeight());
        var pos = ImGui.GetCursorScreenPos();
        var clicked = ImGui.Button(id, size);
        var hovered = ImGui.IsItemHovered();
        Glyph(icon, pos + size / 2, hovered ? Text : Muted);
        if (hovered) ImGui.SetTooltip(tooltip);
        return clicked;
    }

    private static void Glyph(FontAwesomeIcon icon, Vector2 center, Vector4 color)
    {
        ImGui.PushFont(UiBuilder.IconFont);
        var text = icon.ToIconString();
        ImGui.GetWindowDrawList().AddText(center - ImGui.CalcTextSize(text) / 2, U32(color), text);
        ImGui.PopFont();
    }

    /// <summary>Ligne de menu : icône, nom et précision à droite. Active : la page ou la fenêtre est ouverte.</summary>
    public static bool NavItem(string label, FontAwesomeIcon icon, bool active, string? detail = null, bool dim = false, float width = 0)
    {
        var s = Scale;
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(Math.Max(1, width > 0 ? width : ImGui.GetContentRegionAvail().X), ImGui.GetTextLineHeight() + 11 * s);
        var clicked = ImGui.InvisibleButton($"##nav_{label}", size);
        var hovered = ImGui.IsItemHovered();
        var max = min + size;
        var dl = ImGui.GetWindowDrawList();
        if (active || hovered) dl.AddRectFilled(min, max, U32(Alpha(Cfg.Accent, active ? 0.22f : 0.12f)));
        if (active) dl.AddRectFilled(min, new Vector2(min.X + 3 * s, max.Y), U32(Cfg.Accent));
        var middle = (min.Y + max.Y) / 2;
        var top = middle - ImGui.GetTextLineHeight() / 2;
        Glyph(icon, new Vector2(min.X + 19 * s, middle), active ? Cfg.Accent : dim ? Alpha(Muted, 0.5f) : Muted);
        dl.AddText(new Vector2(min.X + 36 * s, top), U32(dim ? Alpha(Muted, 0.6f) : Text), label);
        if (detail != null) dl.AddText(new Vector2(max.X - ImGui.CalcTextSize(detail).X - 8 * s, top), U32(Alpha(Muted, 0.7f)), detail);
        return clicked;
    }

    /// <summary>Bouton d'onglet, en couleur quand il est choisi.</summary>
    public static bool Tab(string label, bool active)
    {
        if (active) ImGui.PushStyleColor(ImGuiCol.Button, Alpha(Cfg.Accent, 0.4f));
        var clicked = ImGui.Button(label);
        if (active) ImGui.PopStyleColor();
        return clicked;
    }

    public static void Line(float width)
    {
        ImGui.Dummy(new Vector2(0, 2 * Scale));
        var p = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddLine(p, p + new Vector2(width, 0), U32(Border));
        ImGui.Dummy(new Vector2(0, 3 * Scale));
    }

    /// <summary>Texte d'explication, atténué et replié à la largeur disponible.</summary>
    public static void Hint(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, Muted);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }

    public static void Section(string label, string? detail = null)
    {
        ImGui.TextColored(Cfg.Accent, label);
        if (detail != null)
        {
            ImGui.SameLine();
            ImGui.TextColored(Muted, detail);
        }

        var p = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddLine(p, p + new Vector2(ImGui.GetContentRegionAvail().X, 0), U32(Border));
        ImGui.Dummy(new Vector2(0, 3 * Scale));
    }

    public static void ShadowText(ImDrawListPtr dl, Vector2 pos, Vector4 color, string text)
    {
        var shadow = U32(new Vector4(0, 0, 0, 0.9f * color.W));
        dl.AddText(pos + new Vector2(1, 1), shadow, text);
        dl.AddText(pos + new Vector2(-1, 1), shadow, text);
        dl.AddText(pos, U32(color), text);
    }

    public static void Icon(ImDrawListPtr dl, uint iconId, bool hq, Vector2 min, Vector2 max, float rounding = 0, float alpha = 1)
    {
        if (iconId == 0 || !Services.Textures.TryGetFromGameIcon(new GameIconLookup(iconId, hq), out var tex)) return;
        if (!tex.TryGetWrap(out var wrap, out _)) return;
        dl.AddImageRounded(wrap.Handle, min, max, Vector2.Zero, Vector2.One, U32(new Vector4(1, 1, 1, alpha)), rounding);
    }
}
