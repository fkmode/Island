using System;
using System.Windows.Input;
using System.Windows.Interop;

namespace Island;

public static class HotkeyId
{
    public const int Toggle = 1, Play = 2, Next = 3, Prev = 4;
}

/// Raccourci stocké sous forme de texte (« Ctrl+Alt+I »). Pas de dépendance à la fenêtre : testable seul.
public static class HotkeyCombo
{
    public const uint Alt = 1, Ctrl = 2, Shift = 4, Win = 8;

    public static string Format(ModifierKeys m, Key k)
    {
        string s = "";
        if ((m & ModifierKeys.Control) != 0) s += "Ctrl+";
        if ((m & ModifierKeys.Alt) != 0) s += "Alt+";
        if ((m & ModifierKeys.Shift) != 0) s += "Shift+";
        if ((m & ModifierKeys.Windows) != 0) s += "Win+";
        return s + k.ToString();
    }

    /// Décode le texte en modificateurs + touche virtuelle. Exige au moins Ctrl, Alt ou Win.
    public static bool TryParse(string? combo, out uint mods, out uint vk)
    {
        mods = 0; vk = 0;
        if (string.IsNullOrWhiteSpace(combo)) return false;
        var parts = combo.Split('+');
        for (int i = 0; i < parts.Length; i++)
        {
            string p = parts[i].Trim();
            if (i < parts.Length - 1)
            {
                switch (p.ToLowerInvariant())
                {
                    case "ctrl": mods |= Ctrl; break;
                    case "alt": mods |= Alt; break;
                    case "shift": mods |= Shift; break;
                    case "win": mods |= Win; break;
                    default: return false;
                }
            }
            else
            {
                if (!Enum.TryParse(p, true, out Key key) || key == Key.None) return false;
                vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            }
        }
        return vk != 0 && (mods & (Alt | Ctrl | Win)) != 0;
    }

    /// Morceaux à afficher dans les pastilles, en français.
    public static string[] Parts(string combo)
    {
        var parts = combo.Split('+');
        for (int i = 0; i < parts.Length; i++) parts[i] = Name(parts[i].Trim());
        return parts;
    }

    static string Name(string p) => Loc.T(NameFr(p));

    static string NameFr(string p) => p switch
    {
        "Shift" => "Maj",
        "Space" => "Espace",
        "Return" => "Entrée",
        "Back" => "Retour",
        "Prior" => "Page haut",
        "Next" => "Page bas",
        "Left" => "Flèche gauche",
        "Right" => "Flèche droite",
        "Up" => "Flèche haut",
        "Down" => "Flèche bas",
        "OemPlus" => "+",
        "OemMinus" => "-",
        "OemComma" => ",",
        "OemPeriod" => ".",
        _ => p.Length == 2 && p[0] == 'D' && char.IsDigit(p[1]) ? p.Substring(1) : p
    };
}
