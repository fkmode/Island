using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Island;

/// Icône de l'application qui joue. Meilleur effort : on retrouve son exécutable à partir de l'identifiant
/// donné par Windows (SMTC). Les applications du Store ou inconnues n'ont simplement pas d'icône.
internal static class AppIcons
{
    static readonly Dictionary<string, ImageSource> Cache = new();

    public static ImageSource? Get(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        if (Cache.TryGetValue(id, out var c)) return c;
        ImageSource? r = null;
        try { r = Load(id); }
        catch (Exception ex) { Log.Write("Icône de " + id + " : " + ex.Message); }
        if (r != null) Cache[id] = r;
        return r;
    }

    static ImageSource? Load(string id)
    {
        foreach (var name in Candidates(id))
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                try
                {
                    string? path = p.MainModule?.FileName;
                    if (path == null) continue;
                    using var ic = System.Drawing.Icon.ExtractAssociatedIcon(path);
                    if (ic == null) continue;
                    var bs = Imaging.CreateBitmapSourceFromHIcon(ic.Handle, Int32Rect.Empty,
                        System.Windows.Media.Imaging.BitmapSizeOptions.FromWidthAndHeight(32, 32));
                    bs.Freeze();
                    return bs;
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        return null;
    }

    static IEnumerable<string> Candidates(string id)
    {
        string t = id;
        int i = t.IndexOf('!');
        if (i >= 0 && i < t.Length - 1) t = t.Substring(i + 1);
        if (t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) t = t.Substring(0, t.Length - 4);
        yield return t;
        int dot = t.LastIndexOf('.');
        if (dot >= 0 && dot < t.Length - 1) yield return t.Substring(dot + 1);
        string low = id.ToLowerInvariant();
        if (low.Contains("msedge")) yield return "msedge";
        if (low.Contains("zunemusic")) yield return "Microsoft.Media.Player";
    }
}
