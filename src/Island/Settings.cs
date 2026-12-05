using System;
using System.IO;
using System.Text.Json;

namespace Island;

public sealed class Settings
{
    public string Style { get; set; } = "noir";          // "noir" ; "glass" arrive en v0.3
    public double Size { get; set; } = 1.0;              // 0.8 à 1.3
    public double TopOffset { get; set; } = 12;          // 4 à 28 (DIP)
    public double Speed { get; set; } = 1.0;             // 0.5 à 2
    public double Bounce { get; set; } = 1.0;            // 0.4 discret, 1 normal, 1.7 marqué
    public bool DropEffect { get; set; } = true;
    public bool ShowOnTrackChange { get; set; } = true;
    public int ShowSeconds { get; set; } = 4;
    public bool ShowOnTopEdge { get; set; } = true;
    public bool HideInFullscreen { get; set; } = true;

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Island");
    public static string FilePath => Path.Combine(Dir, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
                s.Size = Math.Clamp(s.Size, 0.8, 1.3); s.TopOffset = Math.Clamp(s.TopOffset, 4, 28);
                s.Speed = Math.Clamp(s.Speed, 0.5, 2); s.Bounce = Math.Clamp(s.Bounce, 0.3, 2);
                s.ShowSeconds = Math.Clamp(s.ShowSeconds, 2, 15);
                return s;
            }
        }
        catch { }
        var d = new Settings(); d.Save(); return d;
    }

    public void Save()
    {
        try { Directory.CreateDirectory(Dir); File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
        catch { }
    }
}
