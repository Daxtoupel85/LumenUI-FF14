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
/// Dessins de LumenUI qui remplacent ceux du jeu : icônes de job néon et boutons plats.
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

    /// <summary>Icône de job sans fond : symbole blanc et halo néon à la couleur du rôle.</summary>
    public static Canvas JobNeon(int size, int from, int to, Glyph glyph, Ink role)
    {
        var c = new Canvas(size, size);
        var step = 1f / (to - from);
        var cover = new float[size * size];
        for (var i = 0; i < cover.Length; i++) cover[i] = glyph.Sample((i % size - from) * step, (i / size - from) * step, step);

        // Halo plein contre le symbole, puis fondu jusqu'à la transparence.
        var solid = size / 27f;
        var radius = size / 7f;
        var reach = (int)Math.Ceiling(radius);
        var fade = new float[(2 * reach + 1) * (2 * reach + 1)];
        for (var k = 0; k < fade.Length; k++)
        {
            var dx = k % (2 * reach + 1) - reach;
            var dy = k / (2 * reach + 1) - reach;
            var d = ((float)Math.Sqrt(dx * dx + dy * dy) - solid) / (radius - solid);
            fade[k] = d <= 0f ? 1f : d >= 1f ? 0f : (1f - d) * (1f - d) * 0.85f;
        }

        var bright = role.Mix(White, 0.18f);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var halo = 0f;
                for (var sy = Math.Max(0, y - reach); sy <= Math.Min(size - 1, y + reach); sy++)
                {
                    var row = (sy - y + reach) * (2 * reach + 1) + reach - x;
                    for (var sx = Math.Max(0, x - reach); sx <= Math.Min(size - 1, x + reach); sx++)
                    {
                        var light = cover[sy * size + sx] * fade[row + sx];
                        if (light > halo) halo = light;
                    }
                }

                c.Blend(x, y, role.Mix(bright, halo), halo);
                c.Blend(x, y, White, cover[y * size + x]);
            }
        }

        return c;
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
