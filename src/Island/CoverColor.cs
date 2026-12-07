using System;

namespace Island;

/// Couleur dominante d'une pochette (petite image BGRA), en favorisant les teintes vives.
public static class CoverColor
{
    public static bool Dominant(byte[] bgra, int w, int h, out byte r, out byte g, out byte b)
    {
        r = g = b = 255;
        double wr = 0, wg = 0, wb = 0, total = 0;
        int n = Math.Min(w * h, bgra.Length / 4);
        for (int i = 0; i < n; i++)
        {
            int pb = bgra[i * 4], pg = bgra[i * 4 + 1], pr = bgra[i * 4 + 2], pa = bgra[i * 4 + 3];
            if (pa < 128) continue;
            int max = Math.Max(pr, Math.Max(pg, pb)), min = Math.Min(pr, Math.Min(pg, pb));
            if (max < 40) continue;
            double sat = (max - min) / (double)max, val = max / 255.0;
            double wgt = sat * sat * val;
            wr += pr * wgt; wg += pg * wgt; wb += pb * wgt; total += wgt;
        }
        if (total < n * 0.02) return false;                 // pochette quasi grise : on garde la couleur par défaut
        double cr = wr / total, cg = wg / total, cb = wb / total;
        double luma = (0.2126 * cr + 0.7152 * cg + 0.0722 * cb) / 255.0;
        if (luma < 0.55)                                    // doit rester visible sur un fond noir
        {
            // d'abord on éclaircit en gardant la teinte (multiplication), puis on complète avec du blanc si le canal le plus fort plafonne
            double max = Math.Max(cr, Math.Max(cg, cb));
            double k = Math.Min(0.55 / Math.Max(luma, 0.01), 255 / Math.Max(max, 1));
            cr *= k; cg *= k; cb *= k;
            luma = (0.2126 * cr + 0.7152 * cg + 0.0722 * cb) / 255.0;
            if (luma < 0.55)
            {
                double f = (0.55 - luma) / (1 - luma);
                cr += (255 - cr) * f; cg += (255 - cg) * f; cb += (255 - cb) * f;
            }
        }
        r = (byte)Math.Round(cr); g = (byte)Math.Round(cg); b = (byte)Math.Round(cb);
        return true;
    }
}
