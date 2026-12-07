using System;

namespace Island;

/// Rendu du « verre liquide » sur des pixels BGRA : flou du fond, réfraction et dispersion au bord, teinte.
/// Aucune dépendance à WPF : se teste seul.
public static class GlassMath
{
    /// src = capture du fond (sw × sh) dont la pilule occupe le rectangle (margin, margin, w, h).
    /// radius = rayon des coins en pixels, scale = échelle d'écran (1 à 100 %), warp = déformer le bord.
    /// Retourne w × h pixels BGRA opaques.
    public static byte[] Render(byte[] src, int sw, int sh, int margin, int w, int h, double radius, double scale,
                                bool warp, byte tintR, byte tintG, byte tintB, double tintAmount)
    {
        int r = Math.Max(2, (int)Math.Round(5 * scale));
        var blur = Blur(Blur(src, sw, sh, r), sw, sh, r);
        var o = new byte[w * h * 4];
        double hx = w / 2.0, hy = h / 2.0;
        double rr = Math.Min(radius, Math.Min(hx, hy));
        double bw = Math.Max(3, Math.Min(14 * scale, Math.Min(hx, hy) * 0.7));
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                double px = x + 0.5 - hx, py = y + 0.5 - hy;
                double qx = Math.Abs(px) - (hx - rr), qy = Math.Abs(py) - (hy - rr);
                double ox = Math.Max(qx, 0), oy = Math.Max(qy, 0);
                double len = Math.Sqrt(ox * ox + oy * oy);
                double depth = -(len + Math.Min(Math.Max(qx, qy), 0) - rr);       // > 0 à l'intérieur
                double nx, ny;
                if (len > 0) { nx = Math.Sign(px) * ox / len; ny = Math.Sign(py) * oy / len; }
                else if (qx > qy) { nx = Math.Sign(px); ny = 0; }
                else { nx = 0; ny = Math.Sign(py); }

                double t = 0;
                if (warp && depth < bw) t = Math.Min(1, Math.Max(0, 1 - depth / bw));
                double d = t * t * 10 * scale;
                byte cr = Sample(blur, sw, sh, x + margin + nx * d * 1.18, y + margin + ny * d * 1.18, 2);
                byte cg = Sample(blur, sw, sh, x + margin + nx * d, y + margin + ny * d, 1);
                byte cb = Sample(blur, sw, sh, x + margin + nx * d * 0.82, y + margin + ny * d * 0.82, 0);

                // un peu plus vif et lumineux, puis teinte sombre pour garder le texte lisible
                double l = 0.299 * cr + 0.587 * cg + 0.114 * cb;
                double rim = t * t * t * 30;
                double fr = Mix(Clamp(l + (cr - l) * 1.25 + 4 + rim), tintR, tintAmount);
                double fg = Mix(Clamp(l + (cg - l) * 1.25 + 4 + rim), tintG, tintAmount);
                double fb = Mix(Clamp(l + (cb - l) * 1.25 + 4 + rim), tintB, tintAmount);
                int i = (y * w + x) * 4;
                o[i] = (byte)fb; o[i + 1] = (byte)fg; o[i + 2] = (byte)fr; o[i + 3] = 255;
            }
        }
        return o;
    }

    static double Mix(double c, double tint, double a) => c * (1 - a) + tint * a;
    static double Clamp(double v) => v < 0 ? 0 : v > 255 ? 255 : v;

    /// canal : 0 = bleu, 1 = vert, 2 = rouge (ordre BGRA).
    static byte Sample(byte[] a, int w, int h, double fx, double fy, int channel)
    {
        int x = (int)Math.Round(fx - 0.5), y = (int)Math.Round(fy - 0.5);
        if (x < 0) x = 0; else if (x > w - 1) x = w - 1;
        if (y < 0) y = 0; else if (y > h - 1) y = h - 1;
        return a[(y * w + x) * 4 + channel];
    }

    static byte[] Blur(byte[] a, int w, int h, int r)
    {
        var tmp = new byte[a.Length];
        var dst = new byte[a.Length];
        Pass(a, tmp, w, h, r, true);
        Pass(tmp, dst, w, h, r, false);
        for (int i = 3; i < dst.Length; i += 4) dst[i] = 255;
        return dst;
    }

    static void Pass(byte[] s, byte[] d, int w, int h, int r, bool horizontal)
    {
        int len = horizontal ? w : h, lines = horizontal ? h : w;
        int along = horizontal ? 4 : w * 4, across = horizontal ? w * 4 : 4;
        int win = 2 * r + 1;
        for (int line = 0; line < lines; line++)
        {
            for (int c = 0; c < 3; c++)
            {
                int b = line * across + c;
                int sum = 0;
                for (int k = -r; k <= r; k++) sum += s[b + Math.Min(Math.Max(k, 0), len - 1) * along];
                for (int i = 0; i < len; i++)
                {
                    d[b + i * along] = (byte)(sum / win);
                    int add = Math.Min(i + r + 1, len - 1), sub = Math.Max(i - r, 0);
                    sum += s[b + add * along] - s[b + sub * along];
                }
            }
        }
    }
}
