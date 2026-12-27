using System;

namespace LumenUI.Core;

/// <summary>Couleur d'une image, en octets.</summary>
public struct Ink
{
    public byte R, G, B, A;

    public Ink(float r, float g, float b, float a = 1f)
    {
        R = Byte(r);
        G = Byte(g);
        B = Byte(b);
        A = Byte(a);
    }

    private static byte Byte(float v)
    {
        return (byte)(Math.Max(0f, Math.Min(1f, v)) * 255f + 0.5f);
    }

    /// <summary>Mélange vers une autre couleur : 0 garde celle-ci, 1 donne l'autre.</summary>
    public Ink Mix(Ink other, float t)
    {
        return new Ink((R + (other.R - R) * t) / 255f, (G + (other.G - G) * t) / 255f, (B + (other.B - B) * t) / 255f, A / 255f);
    }
}

/// <summary>Petite image BGRA sur laquelle dessiner, exportable au format .tex du jeu.</summary>
public sealed class Canvas
{
    private const int HeaderSize = 80;

    public readonly int Width;
    public readonly int Height;
    public readonly byte[] Pixels;

    public Canvas(int width, int height, byte[] pixels = null!)
    {
        Width = width;
        Height = height;
        Pixels = pixels ?? new byte[width * height * 4];
        if (Pixels.Length < width * height * 4) throw new ArgumentException("Image incomplète");
    }

    /// <summary>Pose une couleur par-dessus le pixel, selon sa transparence et la couverture donnée.</summary>
    public void Blend(int x, int y, Ink c, float cover)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height || cover <= 0f) return;
        var i = (y * Width + x) * 4;
        var a = Math.Min(1f, cover) * c.A / 255f;
        var under = Pixels[i + 3] / 255f * (1f - a);
        var total = a + under;
        if (total <= 0f) return;
        Pixels[i] = (byte)((c.B * a + Pixels[i] * under) / total + 0.5f);
        Pixels[i + 1] = (byte)((c.G * a + Pixels[i + 1] * under) / total + 0.5f);
        Pixels[i + 2] = (byte)((c.R * a + Pixels[i + 2] * under) / total + 0.5f);
        Pixels[i + 3] = (byte)(total * 255f + 0.5f);
    }

    public void Fill(int x0, int y0, int x1, int y1, Ink c)
    {
        for (var y = y0; y < y1; y++)
            for (var x = x0; x < x1; x++)
                Blend(x, y, c, 1f);
    }

    /// <summary>Remplace les pixels d'un rectangle, transparence comprise.</summary>
    public void Put(int x0, int y0, int x1, int y1, Ink c)
    {
        for (var y = Math.Max(0, y0); y < Math.Min(Height, y1); y++)
        {
            for (var x = Math.Max(0, x0); x < Math.Min(Width, x1); x++)
            {
                var i = (y * Width + x) * 4;
                Pixels[i] = c.B;
                Pixels[i + 1] = c.G;
                Pixels[i + 2] = c.R;
                Pixels[i + 3] = c.A;
            }
        }
    }

    /// <summary>Contour tracé vers l'intérieur du rectangle.</summary>
    public void Frame(int x0, int y0, int x1, int y1, int t, Ink c)
    {
        Fill(x0, y0, x1, y0 + t, c);
        Fill(x0, y1 - t, x1, y1, c);
        Fill(x0, y0 + t, x0 + t, y1 - t, c);
        Fill(x1 - t, y0 + t, x1, y1 - t, c);
    }

    public void Disc(float cx, float cy, float radius, Ink c)
    {
        for (var y = (int)(cy - radius) - 1; y <= cy + radius + 1; y++)
            for (var x = (int)(cx - radius) - 1; x <= cx + radius + 1; x++)
                Blend(x, y, c, radius + 0.5f - Length(x + 0.5f - cx, y + 0.5f - cy));
    }

    public void Line(float ax, float ay, float bx, float by, float width, Ink c)
    {
        var dx = bx - ax;
        var dy = by - ay;
        var norm = Math.Max(0.001f, dx * dx + dy * dy);
        for (var y = (int)(Math.Min(ay, by) - width); y <= Math.Max(ay, by) + width; y++)
        {
            for (var x = (int)(Math.Min(ax, bx) - width); x <= Math.Max(ax, bx) + width; x++)
            {
                var px = x + 0.5f - ax;
                var py = y + 0.5f - ay;
                var t = Math.Max(0f, Math.Min(1f, (px * dx + py * dy) / norm));
                Blend(x, y, c, width / 2 + 0.5f - Length(px - dx * t, py - dy * t));
            }
        }
    }

    /// <summary>Copie une zone d'une autre image, sans mélange.</summary>
    public void Copy(Canvas source, int x0, int y0, int x1, int y1)
    {
        for (var y = y0; y < y1; y++)
            Array.Copy(source.Pixels, (y * source.Width + x0) * 4, Pixels, (y * Width + x0) * 4, (x1 - x0) * 4);
    }

    /// <summary>Version deux fois plus petite, pour l'interface en basse définition.</summary>
    public Canvas Half()
    {
        var half = new Canvas(Width / 2, Height / 2);
        for (var y = 0; y < half.Height; y++)
        {
            for (var x = 0; x < half.Width; x++)
            {
                int r = 0, g = 0, b = 0, a = 0;
                for (var k = 0; k < 4; k++)
                {
                    var i = ((y * 2 + k / 2) * Width + x * 2 + k % 2) * 4;
                    int alpha = Pixels[i + 3];
                    b += Pixels[i] * alpha;
                    g += Pixels[i + 1] * alpha;
                    r += Pixels[i + 2] * alpha;
                    a += alpha;
                }

                if (a == 0) continue;
                var o = (y * half.Width + x) * 4;
                half.Pixels[o] = (byte)(b / a);
                half.Pixels[o + 1] = (byte)(g / a);
                half.Pixels[o + 2] = (byte)(r / a);
                half.Pixels[o + 3] = (byte)(a / 4);
            }
        }

        return half;
    }

    /// <summary>Fichier .tex non compressé : 2D, B8G8R8A8, un seul niveau.</summary>
    public byte[] ToTex()
    {
        var size = Width * Height * 4;
        var file = new byte[HeaderSize + size];
        file[2] = 0x80; // texture 2D
        file[4] = 0x50; // B8G8R8A8 = 0x1450
        file[5] = 0x14;
        file[8] = (byte)Width;
        file[9] = (byte)(Width >> 8);
        file[10] = (byte)Height;
        file[11] = (byte)(Height >> 8);
        file[12] = 1; // profondeur
        file[14] = 1; // niveaux
        file[28] = HeaderSize; // début de l'image
        Array.Copy(Pixels, 0, file, HeaderSize, size);
        return file;
    }

    private static float Length(float x, float y)
    {
        return (float)Math.Sqrt(x * x + y * y);
    }
}
