using System;

namespace Island;

/// Transforme l'identifiant d'une application (AppUserModelId) en nom lisible.
internal static class MediaNames
{
    public static string Friendly(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return Loc.T("Application inconnue");
        string s = id.ToLowerInvariant();
        if (s.Contains("spotify")) return "Spotify";
        if (s.Contains("msedge")) return "Microsoft Edge";
        if (s.Contains("chrome")) return "Google Chrome";
        if (s.Contains("firefox")) return "Firefox";
        if (s.Contains("brave")) return "Brave";
        if (s.Contains("opera")) return "Opera";
        if (s.Contains("vlc")) return "VLC media player";
        if (s.Contains("foobar")) return "foobar2000";
        if (s.Contains("musicbee")) return "MusicBee";
        if (s.Contains("applemusic")) return "Apple Music";
        if (s.Contains("itunes")) return "iTunes";
        if (s.Contains("zunemusic")) return Loc.T("Lecteur multimédia");

        string t = id;
        int i = t.IndexOf('!'); if (i > 0) t = t.Substring(0, i);
        i = t.IndexOf('_'); if (i > 0) t = t.Substring(0, i);
        if (t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) t = t.Substring(0, t.Length - 4);
        i = t.LastIndexOf('.'); if (i >= 0 && i < t.Length - 1) t = t.Substring(i + 1);
        return t.Length == 0 ? id : char.ToUpperInvariant(t[0]) + t.Substring(1);
    }
}
