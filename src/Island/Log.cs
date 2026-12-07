using System;
using System.IO;

namespace Island;

/// Journal minuscule dans %APPDATA%\Island\island.log (tourne à 512 Ko). Ne lève jamais d'exception.
internal static class Log
{
    static readonly object Gate = new();
    public static string FilePath => Path.Combine(Settings.Dir, "island.log");

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Settings.Dir);
                var f = FilePath;
                var fi = new FileInfo(f);
                if (fi.Exists && fi.Length > 512 * 1024) File.Move(f, f + ".old", true);
                File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine);
            }
        }
        catch { }
    }
}
