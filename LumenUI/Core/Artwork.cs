using System;

namespace LumenUI.Core;

/// <summary>Symbole d'un job, en niveaux de couverture, tiré de l'icône 0628xx du jeu (sombre sur fond clair).</summary>
public sealed class Glyph
{
    private const int Margin = 5; // cadre arrondi de l'icône d'origine
    private readonly int size;
    private readonly float[] cover;

    public Glyph(Canvas source)
    {
        size = source.Width;
        cover = new float[size * size];
        for (var y = Margin; y < size - Margin; y++)
        {
            for (var x = Margin; x < size - Margin; x++)
            {
                // Mesuré sur les icônes du jeu : le fond ne descend pas sous 150, le symbole reste sous 120.
                cover[y * size + x] = Math.Max(0f, Math.Min(1f, (145f - Luma(source, x, y)) / 25f));
            }
        }
    }

    private static float Luma(Canvas c, int x, int y)
    {
        var i = (y * c.Width + x) * 4;
        return c.Pixels[i] * 0.114f + c.Pixels[i + 1] * 0.587f + c.Pixels[i + 2] * 0.299f;
    }

    /// <summary>Couverture moyenne d'une zone, en fraction de l'icône.</summary>
    public float Sample(float u, float v, float step)
    {
        var total = 0f;
        const int n = 4;
        for (var k = 0; k < n * n; k++)
        {
            var x = (int)((u + (k % n + 0.5f) / n * step) * size);
            var y = (int)((v + (k / n + 0.5f) / n * step) * size);
            if (x >= 0 && y >= 0 && x < size && y < size) total += cover[y * size + x];
        }

        return total / (n * n);
    }
}

/// <summary>Couleurs utilisées pour redessiner les boutons du jeu.</summary>
public sealed class Palette
{
    public Ink Panel;
    public Ink Field;
    public Ink Line;
    public Ink Accent;
    public Ink Text;
}

/// <summary>
/// Dessins de LumenUI qui remplacent ceux du jeu : icônes de job carrées et boutons plats.
/// Les coordonnées sont celles des textures haute définition du jeu.
/// </summary>
public static class Artwork
{
    private static readonly Ink Black = new Ink(0.02f, 0.02f, 0.03f);
    private static readonly Ink White = new Ink(0.97f, 0.98f, 1f);

    public static readonly string[] Buttons =
    {
        "buttona", "buttonb", "buttona_custom", "buttona_link", "windowa_button", "tabbuttona", "radiobuttona",
        "checkboxa", "dropdowna", "togglebuttonswitch", "longpressbuttona", "numericstepperb",
    };

    /// <summary>Icône carrée : liseré noir, bord et fond à la couleur du rôle, symbole clair.</summary>
    public static Canvas JobTile(int size, int from, int to, Glyph glyph, Ink role, bool dark)
    {
        var c = new Canvas(size, size);
        var t = Math.Max(1, (to - from) / 28);
        var fill = dark ? new Ink(0.075f, 0.085f, 0.11f) : role.Mix(Black, 0.38f);
        c.Fill(from, from, to, to, Black);
        c.Fill(from + t, from + t, to - t, to - t, role);
        c.Fill(from + 2 * t, from + 2 * t, to - 2 * t, to - 2 * t, fill);
        var symbol = dark ? role.Mix(White, 0.30f) : White;
        if (!dark) DrawGlyph(c, glyph, from, to, t, new Ink(0, 0, 0, 0.45f));
        DrawGlyph(c, glyph, from, to, 0, symbol);
        return c;
    }

    /// <summary>Symbole seul, cerné à la couleur du rôle.</summary>
    public static Canvas JobSymbol(int size, int from, int to, Glyph glyph, Ink role)
    {
        var c = new Canvas(size, size);
        var step = 1f / (to - from);
        const int reach = 3;
        var cover = new float[size * size];
        for (var i = 0; i < cover.Length; i++) cover[i] = glyph.Sample((i % size - from) * step, (i / size - from) * step, step);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var halo = 0f;
                for (var dy = -reach; dy <= reach; dy++)
                {
                    for (var dx = -reach; dx <= reach; dx++)
                    {
                        var fade = Math.Min(1f, reach + 0.5f - (float)Math.Sqrt(dx * dx + dy * dy));
                        var sx = x + dx;
                        var sy = y + dy;
                        if (fade > 0f && sx >= 0 && sy >= 0 && sx < size && sy < size) halo = Math.Max(halo, fade * cover[sy * size + sx]);
                    }
                }

                c.Blend(x, y, role.Mix(Black, 0.25f), halo);
            }
        }

        DrawGlyph(c, glyph, from, to, 0, White);
        return c;
    }

    private static void DrawGlyph(Canvas c, Glyph glyph, int from, int to, int offset, Ink ink)
    {
        var step = 1f / (to - from);
        for (var y = from; y < to; y++)
            for (var x = from; x < to; x++)
                c.Blend(x, y, ink, glyph.Sample((x - offset - from) * step, (y - offset - from) * step, step));
    }

    /// <summary>Redessine une texture de boutons, ou renvoie null si elle n'a pas les dimensions attendues.</summary>
    public static Canvas? Button(string name, Canvas source, Palette p)
    {
        var c = new Canvas(source.Width, source.Height);
        var strong = p.Panel.Mix(p.Accent, 0.45f);
        switch (name + " " + source.Width + "x" + source.Height)
        {
            case "buttona 200x56":
                Box(c, 5, 4, 195, 45, p.Panel, p.Line);
                break;
            case "buttonb 160x72":
                Box(c, 5, 6, 155, 61, strong, p.Accent);
                break;
            case "buttona_custom 104x56":
                Box(c, 3, 4, 100, 45, strong, p.Accent);
                break;
            case "buttona_link 128x56":
                Box(c, 5, 4, 123, 45, p.Panel, p.Accent);
                break;
            case "windowa_button 120x56":
                // Le point d'interrogation et l'engrenage du jeu sont déjà plats : on ne refait que la croix.
                c.Copy(source, 54, 0, 120, 56);
                c.Line(19, 19, 37, 37, 7, Black);
                c.Line(37, 19, 19, 37, 7, Black);
                c.Line(19, 19, 37, 37, 4, p.Text);
                c.Line(37, 19, 19, 37, 4, p.Text);
                break;
            case "tabbuttona 176x104":
                Box(c, 5, 4, 171, 47, p.Panel, p.Line);
                Box(c, 5, 56, 171, 99, strong, p.Line);
                c.Fill(7, 58, 12, 97, p.Accent);
                break;
            case "radiobuttona 64x32":
                c.Disc(16, 16, 12, p.Line);
                c.Disc(16, 16, 10, p.Field);
                c.Disc(48, 16, 6.5f, p.Accent);
                break;
            case "checkboxa 64x32":
                Box(c, 4, 4, 28, 28, p.Field, p.Line);
                c.Fill(41, 9, 55, 23, p.Accent);
                break;
            case "dropdowna 112x48":
                Box(c, 3, 1, 83, 43, p.Panel, p.Line);
                for (var y = 0; y < 10; y++) c.Fill(91 + y, 7 + y, 109 - y, 8 + y, p.Accent);
                break;
            case "togglebuttonswitch 256x128":
                Box(c, 5, 6, 251, 59, p.Panel, p.Line);
                Box(c, 5, 70, 251, 123, strong, p.Accent);
                break;
            case "longpressbuttona 200x216":
                Box(c, 13, 14, 187, 55, p.Panel, p.Line);
                c.Fill(14, 86, 186, 128, p.Panel.Mix(p.Accent, 0.75f));
                c.Frame(5, 153, 195, 203, 4, p.Line);
                break;
            case "numericstepperb 160x56":
                Box(c, 7, 6, 49, 50, p.Panel, p.Line);
                c.Fill(19, 26, 37, 30, p.Text);
                Box(c, 63, 6, 105, 50, p.Panel, p.Line);
                c.Fill(75, 26, 93, 30, p.Text);
                c.Fill(82, 19, 86, 37, p.Text);
                Box(c, 116, 4, 156, 44, p.Field, p.Line);
                break;
            default:
                return null;
        }

        return c;
    }

    /// <summary>Boutons ronds du menu principal, refaits en carrés. Les symboles viennent des rubriques du même menu.</summary>
    public static Canvas? MainMenu(Canvas source, Canvas categories, Palette p)
    {
        if (source.Width != 544 || source.Height != 64 || !IsCategories(categories)) return null;
        var c = new Canvas(source.Width, source.Height);
        c.Fill(4, 4, 60, 60, new Ink(0, 0, 0, 0.35f)); // ombre commune
        for (var i = 0; i < 7; i++) Emblem(c, (i + 1) * 64, 0, categories, i % 3 * 64, i / 3 * 64, p);
        c.Copy(source, 512, 0, 544, 64); // point vert des nouveautés
        return c;
    }

    /// <summary>Rubriques du menu principal, dans le même style.</summary>
    public static Canvas? MenuCategories(Canvas source, Palette p)
    {
        if (!IsCategories(source)) return null;
        var c = new Canvas(source.Width, source.Height);
        for (var i = 0; i < 10; i++) Emblem(c, i % 3 * 64, i / 3 * 64, source, i % 3 * 64, i / 3 * 64, p);
        return c;
    }

    private static bool IsCategories(Canvas c)
    {
        return c.Width == 192 && c.Height == 256;
    }

    /// <summary>Le symbole doré se distingue du fond rouge par sa composante verte, qui garde aussi son relief.</summary>
    private static void Emblem(Canvas c, int x0, int y0, Canvas source, int sx, int sy, Palette p)
    {
        Box(c, x0 + 6, y0 + 6, x0 + 58, y0 + 58, p.Panel, p.Line);
        for (var y = 10; y < 54; y++)
        {
            for (var x = 10; x < 54; x++)
            {
                var green = source.Pixels[((sy + y) * source.Width + sx + x) * 4 + 1];
                c.Blend(x0 + x, y0 + y, p.Text, (green - 65f) / 85f);
            }
        }
    }

    private static void Box(
Canvas c, int x0, int y0, int x1, int y1, Ink fill, Ink line)
    {
        c.Fill(x0, y0, x1, y1, Black);
        c.Fill(x0 + 2, y0 + 2, x1 - 2, y1 - 2, line);
        c.Fill(x0 + 4, y0 + 4, x1 - 4, y1 - 4, fill);
    }
}
