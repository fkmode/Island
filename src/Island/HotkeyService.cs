using System;
using System.Collections.Generic;
using System.Windows.Interop;

namespace Island;

/// Raccourcis globaux (RegisterHotKey) sur une fenêtre invisible de type « message seulement ».
public sealed class HotkeyService : IDisposable
{
    const int WM_HOTKEY = 0x0312, MOD_NOREPEAT = 0x4000;
    readonly HwndSource _src;
    readonly HashSet<int> _ids = new();
    public event Action<int>? Pressed;

    public HotkeyService()
    {
        _src = new HwndSource(0, 0, 0, 0, 0, "IslandHotkeys", new IntPtr(-3));   // HWND_MESSAGE
        _src.AddHook(Hook);
    }

    IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == WM_HOTKEY) { handled = true; Pressed?.Invoke(w.ToInt32()); }
        return IntPtr.Zero;
    }

    /// Remplace le raccourci d'identifiant id. Faux si le texte est invalide ou si Windows refuse (déjà pris).
    public bool Set(int id, string? combo)
    {
        if (_ids.Remove(id)) Native.UnregisterHotKey(_src.Handle, id);
        if (string.IsNullOrWhiteSpace(combo)) return true;
        if (!HotkeyCombo.TryParse(combo, out uint mods, out uint vk)) return false;
        if (!Native.RegisterHotKey(_src.Handle, id, mods | MOD_NOREPEAT, vk)) return false;
        _ids.Add(id);
        return true;
    }

    public void Dispose()
    {
        foreach (int id in _ids) Native.UnregisterHotKey(_src.Handle, id);
        _ids.Clear();
        _src.RemoveHook(Hook);
        _src.Dispose();
    }
}
