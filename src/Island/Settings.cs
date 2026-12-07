using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Island;

/// Réglages d'un écran (clé = nom de l'écran Windows, ex. \\.\DISPLAY1).
public sealed class ScreenCfg
{
    public bool Enabled { get; set; } = true;
    public string Align { get; set; } = "center";        // "left" | "center" | "right"
}

public sealed class Settings
{
    public string Style { get; set; } = "noir";          // "noir" | "glass" (verre liquide)
    public bool Warp { get; set; } = true;               // déformation du fond (style verre, qualité Équilibré ou Fidèle)
    public string Position { get; set; } = "top";        // "top" | "bottom"
    public string PillColor { get; set; } = "#000000";   // couleur de la pilule (teinte du verre en style verre)
    public double Corner { get; set; } = 1.0;            // 0.35 (peu arrondi) à 1 (capsule)
    public double Size { get; set; } = 1.0;              // 0.8 à 1.3
    public double TopOffset { get; set; } = 12;          // distance au bord, 4 à 80 (DIP)
    public double Speed { get; set; } = 1.0;             // 0.5 à 2
    public double Bounce { get; set; } = 1.0;            // 0.4 discret, 1 normal, 1.7 marqué
    public bool DropEffect { get; set; } = true;
    public bool ReduceMotion { get; set; }               // en plus du réglage Windows « Effets d'animation »
    public bool ShowOnTrackChange { get; set; } = true;
    public int ShowSeconds { get; set; } = 4;
    public bool ShowOnTopEdge { get; set; } = true;
    public bool HideInFullscreen { get; set; } = true;
    public bool PauseWhenLocked { get; set; } = true;
    public bool FollowAccent { get; set; } = true;
    public bool CoverAccent { get; set; } = true;        // la progression prend la couleur de la pochette
    public bool ShowSourceIcon { get; set; } = true;     // icône de l'application source dans la pilule
    public bool WheelVolume { get; set; } = true;        // molette sur la pilule = volume
    public string PreferredApp { get; set; } = "";       // source prioritaire ("" = automatique)
    public string Language { get; set; } = "auto";       // "auto" | "fr" | "en"
    public string Quality { get; set; } = "mid";         // "eco" (30 images/s) | "mid" | "hi"
    public string HotkeyToggle { get; set; } = "Ctrl+Alt+I";
    public string HotkeyPlay { get; set; } = "Ctrl+Alt+Space";
    public string HotkeyNext { get; set; } = "Ctrl+Alt+Right";
    public string HotkeyPrev { get; set; } = "Ctrl+Alt+Left";
    public bool Prerelease { get; set; }
    public DateTime? LastUpdateCheck { get; set; }
    public List<string> DisabledApps { get; set; } = new();
    public Dictionary<string, ScreenCfg> Screens { get; set; } = new();

    /// Vrai au tout premier lancement (pas de fichier de réglages avant).
    [JsonIgnore] public bool IsNew { get; private set; }

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Island");
    public static string FilePath => Path.Combine(Dir, "settings.json");

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        bool existed = File.Exists(FilePath);
        if (existed)
        {
            try
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
                s.Normalize();
                return s;
            }
            catch (Exception ex)
            {
                // Fichier illisible : on le garde de côté au lieu de l'écraser sans prévenir.
                Log.Write("Réglages illisibles, valeurs par défaut utilisées : " + ex.Message);
                try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
            }
        }
        var d = new Settings { IsNew = !existed };
        d.Save();
        return d;
    }

    /// Ramène toute valeur hors limites (fichier modifié à la main) dans les bornes permises.
    void Normalize()
    {
        Size = Math.Clamp(Size, 0.8, 1.3);
        TopOffset = Math.Clamp(TopOffset, 4, 80);
        Corner = Math.Clamp(Corner, 0.35, 1);
        Speed = Math.Clamp(Speed, 0.5, 2);
        Bounce = Math.Clamp(Bounce, 0.3, 2);
        ShowSeconds = Math.Clamp(ShowSeconds, 2, 15);
        if (Style is not ("noir" or "glass")) Style = "noir";
        if (Position is not ("top" or "bottom")) Position = "top";
        if (Language is not ("auto" or "fr" or "en")) Language = "auto";
        if (PillColor == null || !Regex.IsMatch(PillColor, "^#[0-9A-Fa-f]{6}$")) PillColor = "#000000";
        PreferredApp ??= "";
        HotkeyNext ??= "";
        HotkeyPrev ??= "";
        if (Quality is not ("eco" or "mid" or "hi")) Quality = "mid";
        HotkeyToggle ??= "";
        HotkeyPlay ??= "";
        DisabledApps ??= new List<string>();
        Screens ??= new Dictionary<string, ScreenCfg>();
        foreach (var key in new List<string>(Screens.Keys))
        {
            var c = Screens[key] ?? new ScreenCfg();
            if (c.Align is not ("left" or "center" or "right")) c.Align = "center";
            Screens[key] = c;
        }
    }

    /// Réglages de l'écran donné (créés avec les valeurs par défaut s'ils n'existent pas encore).
    public ScreenCfg ForScreen(string device)
    {
        if (!Screens.TryGetValue(device, out var c) || c == null) { c = new ScreenCfg(); Screens[device] = c; }
        return c;
    }

    /// Écriture atomique : fichier temporaire puis remplacement, pour ne jamais laisser un JSON à moitié écrit.
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception ex) { Log.Write("Écriture des réglages impossible : " + ex.Message); }
    }
}
