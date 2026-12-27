using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace LumenUI.Core;

/// <summary>Aimantation commune aux éléments de LumenUI et aux fenêtres du jeu.</summary>
public static class Snapping
{
    private const float Reach = 9f;

    /// <summary>Colle un rectangle aux bords et centres de l'écran et des autres éléments, et trace les repères.</summary>
    public static Vector2 Snap(Vector2 min, Vector2 size, Vector2 vpPos, Vector2 vpSize, IEnumerable<(Vector2 Min, Vector2 Max)> others)
    {
        var xs = new List<float> { vpPos.X, vpPos.X + vpSize.X / 2, vpPos.X + vpSize.X };
        var ys = new List<float> { vpPos.Y, vpPos.Y + vpSize.Y / 2, vpPos.Y + vpSize.Y };
        foreach (var (a, b) in others)
        {
            xs.AddRange([a.X, (a.X + b.X) / 2, b.X]);
            ys.AddRange([a.Y, (a.Y + b.Y) / 2, b.Y]);
        }

        var fg = ImGui.GetForegroundDrawList();
        var color = Theme.U32(Theme.Alpha(Theme.Cfg.Accent, 0.8f));
        var (x, gx) = SnapAxis(min.X, size.X, xs);
        var (y, gy) = SnapAxis(min.Y, size.Y, ys);
        if (gx is { } lx) fg.AddLine(new Vector2(lx, vpPos.Y), new Vector2(lx, vpPos.Y + vpSize.Y), color);
        if (gy is { } ly) fg.AddLine(new Vector2(vpPos.X, ly), new Vector2(vpPos.X + vpSize.X, ly), color);
        return new Vector2(x, y);
    }

    private static (float Position, float? Guide) SnapAxis(float min, float size, List<float> guides)
    {
        var best = Reach;
        float? guide = null;
        var result = min;
        foreach (var g in guides)
        {
            foreach (var part in (ReadOnlySpan<float>)[0f, 0.5f, 1f])
            {
                var candidate = g - size * part;
                var distance = MathF.Abs(candidate - min);
                if (distance >= best) continue;
                (best, guide, result) = (distance, g, candidate);
            }
        }

        return (result, guide);
    }
}
