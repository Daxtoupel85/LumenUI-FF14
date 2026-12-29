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
    public Ink Active; // contour de la fenêtre active
    public Ink Text;
    public Ink Window; // fond des fenêtres, avec sa transparence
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
        "togglebutton", "charactergearset", "circlebuttons", "radiobuttonc", "radiobuttond", "listitemb",
        "togglebuttonswitchicon", "textinputa", "windowa_line",
        "lista", "listb", "listitema", "scrollbara", "scrollbarb", "windowb", "bgparts", "inventory",
        "armouryboard", "journal", "dragtargeta", "icona_frame", "chatlog",
    };

    // Boutons ronds : gauche, haut, droite, bas. Les deux derniers sont l'état actif.
    private static readonly int[] Circles =
    {
        8, 8, 48, 48, 64, 8, 104, 48, 120, 8, 160, 48, 176, 8, 216, 48, 232, 8, 272, 48, 288, 8, 328, 48, 340, 4, 386, 50, 400, 8, 440, 48, 456, 8, 496, 48,
        8, 64, 48, 104, 64, 64, 104, 104, 120, 64, 160, 104, 177, 64, 215, 102, 232, 64, 272, 104, 288, 64, 328, 104, 340, 60, 386, 106, 400, 64, 440, 104, 456, 64, 496, 104,
        8, 120, 48, 160, 64, 120, 104, 160, 120, 120, 160, 160, 176, 120, 216, 160, 232, 120, 270, 158, 288, 121, 328, 161, 344, 120, 384, 160,
        120, 176, 160, 216, 344, 176, 384, 216, 400, 176, 440, 216,
        8, 232, 40, 264, 56, 232, 88, 264, 104, 232, 136, 264, 152, 232, 184, 264, 200, 232, 232, 264, 248, 232, 280, 264, 296, 232, 328, 264,
        8, 280, 40, 312, 56, 280, 88, 312, 104, 280, 136, 312, 152, 280, 184, 312, 200, 280, 232, 312,
        8, 176, 48, 216, 64, 176, 104, 216,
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
            case "togglebutton 640x272":
                c.Copy(source, 0, 0, 640, 272);
                Gild(c, 100, 80, 640, 272, p);
                Gild(c, 0, 150, 100, 272, p);
                Gild(c, 260, 0, 340, 80, p);
                Gild(c, 500, 0, 640, 40, p);
                c.Put(0, 0, 100, 124, new Ink(0, 0, 0, 0));
                c.Put(341, 0, 467, 60, new Ink(0, 0, 0, 0));
                c.Put(246, 80, 346, 140, new Ink(0, 0, 0, 0));
                Box(c, 4, 4, 49, 56, p.Panel, p.Line);
                Box(c, 51, 4, 96, 56, p.Panel, p.Line);
                Box(c, 4, 68, 49, 120, strong, p.Accent);
                Box(c, 51, 68, 96, 120, strong, p.Accent);
                Box(c, 344, 4, 400, 56, p.Panel, p.Line);
                Box(c, 408, 4, 464, 56, strong, p.Accent);
                c.Frame(250, 84, 292, 128, 3, p.Accent);
                c.Fill(302, 84, 318, 136, strong);
                c.Fill(326, 84, 342, 136, p.Panel);
                break;
            case "charactergearset 192x128":
                Badge(c, source, 6, 4, 58, 56, false, false, p);
                Badge(c, source, 70, 4, 122, 56, false, false, p);
                Badge(c, source, 134, 4, 186, 56, false, false, p);
                Badge(c, source, 6, 68, 58, 120, false, false, p);
                break;
            case "circlebuttons 504x320":
                for (var i = 0; i < Circles.Length; i += 4)
                    Badge(c, source, Circles[i], Circles[i + 1], Circles[i + 2], Circles[i + 3], true, i >= Circles.Length - 8, p);
                c.Copy(source, 400, 120, 440, 160); // ballon doré
                c.Frame(172, 172, 220, 220, 4, p.Accent);
                c.Copy(source, 228, 170, 334, 222); // rappels lumineux
                Gild(c, 228, 170, 334, 222, p);
                break;
            case "radiobuttonc 48x48":
                Box(c, 4, 4, 46, 44, p.Panel, p.Line);
                break;
            case "radiobuttond 64x128":
                c.Frame(4, 4, 60, 60, 4, p.Accent);
                Box(c, 8, 72, 56, 120, p.Panel, p.Line);
                break;
            case "listitemb 96x104":
                Badge(c, source, 8, 8, 40, 40, true, false, p);
                Badge(c, source, 56, 8, 88, 40, true, false, p);
                Box(c, 6, 52, 90, 96, p.Panel, p.Line);
                break;
            case "togglebuttonswitchicon 112x48":
                c.Copy(source, 0, 0, 112, 48);
                Gild(c, 0, 0, 112, 48, p);
                break;
            case "textinputa 144x48":
                c.Copy(source, 0, 0, 144, 48);
                Gild(c, 0, 0, 52, 48, p);
                c.Put(52, 0, 92, 48, new Ink(0, 0, 0, 0));
                Box(c, 56, 8, 88, 40, p.Field, p.Line);
                break;
            case "lista 64x96":
                c.Copy(source, 0, 0, 64, 40);
                c.Put(0, 84, 64, 94, p.Field);
                c.Put(0, 92, 64, 94, p.Line);
                break;
            case "listb 64x128":
                Box(c, 7, 3, 57, 55, p.Panel, p.Line);
                c.Put(0, 120, 64, 122, p.Line);
                break;
            case "listitema 128x88":
                // Ligne choisie, puis fond d'une ligne sur deux : un fondu vers la droite, comme le jeu.
                FadeRow(c, 6, 5, 122, 39, p.Accent, 0.42f);
                c.Fill(6, 5, 10, 39, p.Accent);
                FadeRow(c, 6, 49, 122, 83, Black, 0.38f);
                break;
            case "scrollbara 16x32":
                c.Fill(3, 2, 11, 30, p.Panel.Mix(p.Accent, 0.65f));
                break;
            case "scrollbarb 48x48":
                c.Copy(source, 0, 0, 48, 48);
                Gild(c, 0, 0, 48, 48, p);
                break;
            case "windowb 64x64":
                Box(c, 4, 4, 60, 60, p.Window, p.Line);
                break;
            case "bgparts 356x196":
                c.Copy(source, 66, 2, 138, 74); // fenêtre découpée : le jeu s'en sert de masque
                c.Frame(6, 6, 62, 62, 3, p.Accent);
                c.Frame(143, 6, 205, 70, 3, p.Accent);
                Box(c, 220, 12, 273, 66, p.Panel, p.Line);
                c.Frame(291, 11, 345, 65, 2, Black);
                c.Frame(293, 13, 343, 63, 2, p.Line);
                // La case en 2,66 (64 x 64) reste vide : elle ne sert que de fond aux logos de job, qui n'en ont plus.
                Slot(c, 70, 76, 118, 124, p);
                Slot(c, 124, 76, 152, 104, p);
                c.Fill(156, 78, 280, 92, new Ink(0, 0, 0, 0.35f));
                c.Fill(284, 76, 312, 102, p.Panel.Mix(p.Text, 0.45f));
                Slot(c, 241, 103, 276, 140, p);
                Box(c, 178, 106, 226, 154, p.Field, p.Line);
                Box(c, 134, 132, 166, 190, p.Field, p.Line);
                Box(c, 72, 136, 125, 190, p.Panel, p.Line);
                Box(c, 10, 138, 58, 186, p.Field, p.Line);
                break;
            case "inventory 288x480":
                c.Copy(source, 0, 0, 288, 480);
                c.Put(178, 114, 286, 174, new Ink(0, 0, 0, 0));
                Box(c, 182, 118, 282, 170, p.Panel, p.Line);
                Badge(c, source, 86, 292, 146, 352, false, false, p);
                Badge(c, source, 182, 180, 242, 240, false, false, p);
                Badge(c, source, 182, 252, 242, 312, false, false, p);
                c.Put(178, 320, 222, 370, new Ink(0, 0, 0, 0));
                Slot(c, 182, 324, 218, 356, p);
                c.Put(0, 384, 200, 434, new Ink(0, 0, 0, 0));
                Badge(c, source, 6, 388, 94, 428, false, false, p);
                Badge(c, source, 106, 388, 194, 428, false, false, p);
                break;
            case "armouryboard 320x344":
                c.Copy(source, 0, 0, 320, 344);
                Gild(c, 0, 0, 320, 240, p, 4);
                Gild(c, 0, 240, 160, 344, p, 4);
                c.Put(200, 242, 320, 340, new Ink(0, 0, 0, 0));
                Box(c, 206, 246, 314, 335, p.Field, p.Accent);
                break;
            case "journal 432x216":
                c.Copy(source, 0, 0, 432, 216);
                c.Put(0, 0, 73, 73, new Ink(0, 0, 0, 0));
                c.Frame(4, 4, 68, 68, 3, p.Accent);
                break;
            case "dragtargeta 88x88":
                c.Fill(6, 4, 82, 80, new Ink(p.Line.R / 255f, p.Line.G / 255f, p.Line.B / 255f, 0.45f));
                c.Frame(6, 4, 82, 80, 2, p.Line);
                break;
            case "icona_frame 852x288":
                IconFrames(c, source, p);
                break;
            case "chatlog 312x224":
                Chat(c, source, p);
                break;
            case "windowa_line 64x8":
                c.Fill(2, 3, 62, 5, p.Line);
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

    /// <summary>
    /// Tout le chat du jeu : fond, onglets, champ de saisie et liste des canaux. La transparence du fond reste celle
    /// que le joueur a réglée dans le jeu ; il est donc dessiné plein.
    /// </summary>
    private static void Chat(Canvas c, Canvas source, Palette p)
    {
        var clear = new Ink(0, 0, 0, 0);
        var back = new Ink(p.Window.R / 255f, p.Window.G / 255f, p.Window.B / 255f);
        c.Copy(source, 0, 0, 312, 224); // garde la poignée discrète, le curseur de saisie et les coches
        Gild(c, 0, 56, 168, 112, p);

        // Boutons barrés : canal ou réseau indisponible.
        foreach (var x in new[] { 0, 56, 112, 256 })
        {
            c.Put(x, 0, x + 56, 56, clear);
            Badge(c, source, x + 8, 8, x + 48, 48, true, false, p);
            c.Line(x + 17, 17, x + 39, 39, 8, Black);
            c.Line(x + 39, 17, x + 17, 39, 8, Black);
            c.Line(x + 17, 17, x + 39, 39, 4, p.Text.Mix(p.Panel, 0.35f));
            c.Line(x + 39, 17, x + 17, 39, 4, p.Text.Mix(p.Panel, 0.35f));
        }

        // Barre des onglets : bout gauche (retourné par le jeu pour le bout droit), onglet, bout droit avec la croix.
        c.Put(0, 112, 168, 168, clear);
        Strip(c, 18, 56, p);
        c.Fill(18, 120, 20, 160, Black);
        c.Fill(20, 122, 22, 158, p.Line);
        Strip(c, 56, 112, p);
        c.Fill(110, 122, 112, 158, p.Line);
        Strip(c, 112, 154, p);
        c.Fill(152, 120, 154, 160, Black);
        c.Fill(150, 122, 152, 158, p.Line);
        c.Line(124, 133, 138, 147, 4, p.Text);
        c.Line(138, 133, 124, 147, 4, p.Text);

        // Point lumineux d'un onglet, puis champs de saisie : deux états translucides et l'état normal.
        c.Put(0, 168, 168, 224, clear);
        Box(c, 19, 188, 35, 204, p.Accent, p.Accent);
        foreach (var x in new[] { 56, 112 })
        {
            c.Fill(x + 12, 172, x + 44, 218, new Ink(p.Field.R / 255f, p.Field.G / 255f, p.Field.B / 255f, 0.45f));
            c.Frame(x + 12, 172, x + 44, 218, 2, new Ink(p.Line.R / 255f, p.Line.G / 255f, p.Line.B / 255f, 0.6f));
        }

        c.Put(256, 168, 312, 224, clear);
        Box(c, 268, 172, 300, 218, p.Field, p.Line);

        // Fond des messages, puis de la liste des canaux.
        c.Put(168, 0, 252, 168, clear);
        Box(c, 180, 12, 240, 72, back, p.Line);
        Box(c, 180, 100, 240, 164, p.Window, p.Line);
    }

    /// <summary>Tronçon de la barre des onglets du chat, sans bord sur les côtés.</summary>
    private static void Strip(Canvas c, int x0, int x1, Palette p)
    {
        c.Fill(x0, 120, x1, 160, Black);
        c.Fill(x0, 122, x1, 158, p.Line);
        c.Fill(x0, 124, x1, 156, p.Panel);
    }

    /// <summary>Morceaux d'un cadre de fenêtre : coins, bords horizontaux, bords verticaux et centre.</summary>
    public static readonly string[] FrameParts = { "corner", "h", "v", "hv" };

    public static readonly string[] Frames = { "windowa_bgnormal", "windowa_bgselected", "windowf_bgnormal", "windowh_bg" };

    /// <summary>
    /// Fond plat et bord fin. Les limites viennent des coins du cadre inactif, pour que la fenêtre garde sa taille
    /// quand elle devient active.
    /// </summary>
    public static Canvas WindowPart(string part, bool active, int width, int height, Canvas corner, Palette p)
    {
        int x0 = corner.Width, y0 = corner.Height, x1 = 0, y1 = 0;
        for (var i = 0; i < corner.Width * corner.Height; i++)
        {
            if (corner.Pixels[i * 4 + 3] < 190) continue;
            x0 = Math.Min(x0, i % corner.Width);
            x1 = Math.Max(x1, i % corner.Width + 1);
            y0 = Math.Min(y0, i / corner.Width);
            y1 = Math.Max(y1, i / corner.Width + 1);
        }

        // Un morceau répété n'a pas de bord dans le sens où il se répète.
        if (part == "h" || part == "hv") { x0 = -8; x1 = width + 8; }
        if (part == "v" || part == "hv") { y0 = -8; y1 = height + 8; }
        var c = new Canvas(width, height);
        c.Put(x0, y0, x1, y1, Black);
        c.Put(x0 + 2, y0 + 2, x1 - 2, y1 - 2, active ? p.Active : p.Line);
        c.Put(x0 + 4, y0 + 4, x1 - 4, y1 - 4, p.Window);
        return c;
    }

    private static void FadeRow(Canvas c, int x0, int y0, int x1, int y1, Ink ink, float strength)
    {
        for (var x = x0; x < x1; x++)
            for (var y = y0; y < y1; y++)
                c.Blend(x, y, ink, strength * (x1 - x) / (x1 - x0));
    }

    /// <summary>Emplacement vide : creux sombre et translucide.</summary>
    private static void Slot(Canvas c, int x0, int y0, int x1, int y1, Palette p)
    {
        c.Fill(x0, y0, x1, y1, new Ink(0, 0, 0, 0.30f));
        c.Frame(x0, y0, x1, y1, 2, p.Line);
    }

    /// <summary>
    /// Cadres posés sur les objets et les actions, barres d'action comprises. Les contours animés, les voiles de
    /// recharge et les marques (croix, S) gardent leur dessin : ils donnent une information pendant le jeu.
    /// </summary>
    private static void IconFrames(Canvas c, Canvas source, Palette p)
    {
        c.Copy(source, 0, 0, source.Width, source.Height);
        int[] columns = { 5, 101, 629, 725 };
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 4; column++)
            {
                // Troisième ligne : la lueur et les petits symboles ne sont pas des cadres.
                if (row == 2 && (column == 1 || column == 3)) continue;
                var x0 = columns[column];
                var y0 = 4 + row * 96;
                var veil = column == 3 || (column == 1 && row == 0) || (column == 2 && row == 1);
                c.Put(x0 - 1, y0 - 2, x0 + 88, Math.Min(source.Height, y0 + 91), new Ink(0, 0, 0, 0));
                if (veil) c.Fill(x0 + 1, y0, x0 + 85, y0 + 84, new Ink(0, 0, 0, 0.55f));
                c.Frame(x0 + 1, y0, x0 + 85, y0 + 84, 2, Black);
                c.Frame(x0 + 3, y0 + 2, x0 + 83, y0 + 82, 2, p.Line);
                KeepMark(c, source, x0 - 1, y0 + 50, x0 + 34, Math.Min(source.Height, y0 + 91));
            }
        }
    }

    /// <summary>Recopie un symbole coloré et son contour, sans le cadre qui l'entoure.</summary>
    private static void KeepMark(Canvas c, Canvas source, int x0, int y0, int x1, int y1)
    {
        const int outline = 3;
        for (var y = y0; y < y1; y++)
        {
            for (var x = x0; x < x1; x++)
            {
                var near = false;
                for (var dy = -outline; dy <= outline && !near; dy++)
                {
                    for (var dx = -outline; dx <= outline && !near; dx++)
                    {
                        var sx = x + dx;
                        var sy = y + dy;
                        if (sx < x0 || sy < y0 || sx >= x1 || sy >= y1) continue;
                        var k = (sy * source.Width + sx) * 4;
                        int b = source.Pixels[k], g = source.Pixels[k + 1], r = source.Pixels[k + 2];
                        near = source.Pixels[k + 3] > 120 && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) > 40;
                    }
                }

                if (!near) continue;
                var i = (y * source.Width + x) * 4;
                c.Blend(x, y, new Ink(source.Pixels[i + 2] / 255f, source.Pixels[i + 1] / 255f, source.Pixels[i] / 255f), source.Pixels[i + 3] / 255f);
            }
        }
    }

    /// <summary>Bouton à icône : fond carré, puis le symbole d'origine, plus clair que son fond.</summary>
    private static void Badge(Canvas c, Canvas source, int x0, int y0, int x1, int y1, bool round, bool active, Palette p)
    {
        Box(c, x0, y0, x1, y1, active ? p.Panel.Mix(p.Accent, 0.45f) : p.Panel, active ? p.Accent : p.Line);
        var cx = (x0 + x1) / 2f;
        var cy = (y0 + y1) / 2f;
        var radius = (x1 - x0) / 2f * (active ? 0.72f : 0.84f);
        for (var y = y0 + 5; y < y1 - 5; y++)
        {
            for (var x = x0 + 5; x < x1 - 5; x++)
            {
                var dx = x + 0.5f - cx;
                var dy = y + 0.5f - cy;
                if (round && dx * dx + dy * dy > radius * radius) continue;
                var i = (y * source.Width + x) * 4;
                int b = source.Pixels[i], g = source.Pixels[i + 1], r = source.Pixels[i + 2];
                var light = Math.Max(r, Math.Max(g, b));
                // Gris, beige et jaune deviennent la couleur du texte ; les autres teintes ont un sens, on les garde.
                var plain = active || (r >= g - 12 && g >= b - 12 && r - g < 60);
                c.Blend(x, y, plain ? p.Text : new Ink(r / 255f, g / 255f, b / 255f), (light - 128f) / 52f);
            }
        }
    }

    /// <summary>Remplace le doré du jeu par la couleur d'accent, en gardant la lumière et la transparence.</summary>
    private static void Gild(Canvas c, int x0, int y0, int x1, int y1, Palette p, int warmth = 40)
    {
        for (var y = y0; y < y1; y++)
        {
            for (var x = x0; x < x1; x++)
            {
                var i = (y * c.Width + x) * 4;
                int b = c.Pixels[i], g = c.Pixels[i + 1], r = c.Pixels[i + 2];
                if (r - b < warmth || r - g > 110) continue;
                var light = r / 255f;
                c.Pixels[i] = (byte)(p.Accent.B * light);
                c.Pixels[i + 1] = (byte)(p.Accent.G * light);
                c.Pixels[i + 2] = (byte)(p.Accent.R * light);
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
