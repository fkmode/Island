using System;
using System.Windows;

namespace Island;

public sealed class App : System.Windows.Application
{
    Settings _cfg = null!; MediaService _media = null!; IslandWindow _win = null!; Tray _tray = null!; TopEdgeHook _hook = null!;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _cfg = Settings.Load();
        _media = new MediaService();
        _win = new IslandWindow(_cfg) { Media = _media };
        _tray = new Tray(ToggleManual, () => _ = Updates.CheckAsync(), () => Shutdown());
        _hook = new TopEdgeHook();
        _hook.Touched += i => Dispatcher.InvokeAsync(() => OnEdge(i));
        _media.Updated += (info, changed) => Dispatcher.InvokeAsync(() => OnMedia(info, changed));
        try { await _media.StartAsync(); } catch { }
        _ = Updates.CheckAsync();
    }

    void OnMedia(MediaInfo i, bool changed)
    {
        _win.SetMedia(i);
        if (changed && i.Playing && _cfg.ShowOnTrackChange && !Blocked()) _win.Reveal(Mode.Full, CursorScreen(), false);
    }

    void OnEdge(int idx)
    {
        var all = System.Windows.Forms.Screen.AllScreens;
        if (!_cfg.ShowOnTopEdge || Blocked() || _media.Current == null || idx >= all.Length) return;
        _win.Reveal(Mode.Mini, all[idx].Bounds, true);
    }

    void ToggleManual() { if (_win.IsShown) _win.Dismiss(); else _win.Reveal(Mode.Full, CursorScreen(), false); }

    static System.Drawing.Rectangle CursorScreen() => System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).Bounds;

    // Jeux / vidéos en plein écran / présentation : on n'affiche rien (Windows ne laisse pas passer au-dessus d'un plein écran exclusif).
    bool Blocked() => _cfg.HideInFullscreen && Native.SHQueryUserNotificationState(out int s) == 0 && (s == 2 || s == 3 || s == 4);

    protected override void OnExit(ExitEventArgs e) { _hook?.Dispose(); _tray?.Dispose(); base.OnExit(e); }
}
