using System;
using System.Runtime.InteropServices;

namespace Island;

/// Détecte la souris touchant le bord haut (ou bas, selon Bottom) d'un écran. Hook bas niveau : appelé seulement quand la souris bouge,
/// et ne fait aucune allocation (le callback doit rester très court).
public sealed class TopEdgeHook : IDisposable
{
    readonly Native.HookProc _proc;                 // conservé en champ pour éviter le ramasse-miettes
    readonly IntPtr _h;
    System.Drawing.Rectangle[] _b = Array.Empty<System.Drawing.Rectangle>();
    int _inside = -1;
    public event Action<int>? Touched;

    /// Surveille le bord bas au lieu du bord haut.
    public bool Bottom { get; set; }

    public TopEdgeHook()
    {
        _proc = Callback; Refresh();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Refresh();
        _h = Native.SetWindowsHookEx(14 /* WH_MOUSE_LL */, _proc, Native.GetModuleHandle(null), 0);
    }

    void Refresh() => _b = Array.ConvertAll(System.Windows.Forms.Screen.AllScreens, s => s.Bounds);

    IntPtr Callback(int n, IntPtr w, IntPtr l)
    {
        if (n >= 0 && w == (IntPtr)0x0200 /* WM_MOUSEMOVE */)
        {
            int x = Marshal.ReadInt32(l, 0), y = Marshal.ReadInt32(l, 4), idx = -1;
            for (int i = 0; i < _b.Length; i++) if (_b[i].Contains(x, y)) { idx = i; break; }
            if (idx >= 0)
            {
                var r = _b[idx];
                bool touch = Bottom ? y >= r.Bottom - 2 : y <= r.Top + 1;
                bool away = Bottom ? y < r.Bottom - 80 : y > r.Top + 80;
                if (touch) { if (_inside != idx) { _inside = idx; Touched?.Invoke(idx); } }
                else if (away) _inside = -1;
            }
        }
        return Native.CallNextHookEx(_h, n, w, l);
    }

    public void Dispose() { if (_h != IntPtr.Zero) Native.UnhookWindowsHookEx(_h); }
}
