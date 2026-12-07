using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Island;

public sealed class App : System.Windows.Application, ISettingsHost
{
    Settings _cfg = null!; MediaService _media = null!; IslandWindow _win = null!; Tray _tray = null!; TopEdgeHook _hook = null!; HotkeyService _keys = null!;
    SettingsWindow? _settings;
    EventWaitHandle? _signal; RegisteredWaitHandle? _wait;
    bool _locked;
    readonly HashSet<int> _active = new();
    readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(400) };

    public App()
    {
        // Une appli de zone de notification ne doit pas mourir sur une erreur d'interface : on journalise et on continue.
        DispatcherUnhandledException += (_, e) => { Log.Write("Erreur non gérée : " + e.Exception); e.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("Erreur fatale : " + e.ExceptionObject);
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _cfg = Settings.Load();
        Loc.Set(_cfg.Language);
        _save.Tick += (_, _) => SaveNow();
        _media = new MediaService { IsEnabled = id => !_cfg.DisabledApps.Contains(id), Preferred = () => _cfg.PreferredApp };
        _win = new IslandWindow(_cfg) { Media = _media };
        _tray = new Tray(ToggleManual, ShowSettings, () => _ = TrayUpdateAsync(), () => Shutdown());
        _hook = new TopEdgeHook { Bottom = _cfg.Position == "bottom" };
        _hook.Touched += i => Dispatcher.InvokeAsync(() => OnEdge(i));
        _media.Updated += (info, changed) => Dispatcher.InvokeAsync(() => OnMedia(info, changed));

        _keys = new HotkeyService();
        _keys.Pressed += id => Dispatcher.InvokeAsync(() => OnHotkey(id));
        RegisterHotkey(HotkeyId.Toggle, _cfg.HotkeyToggle);
        RegisterHotkey(HotkeyId.Play, _cfg.HotkeyPlay);
        RegisterHotkey(HotkeyId.Next, _cfg.HotkeyNext);
        RegisterHotkey(HotkeyId.Prev, _cfg.HotkeyPrev);

        SystemEvents.SessionSwitch += OnSession;

        // Relancer Island (raccourci du menu Démarrer, par exemple) ouvre les réglages de l'instance déjà active.
        _signal = new EventWaitHandle(false, EventResetMode.AutoReset, "Island.ShowSettings");
        _wait = ThreadPool.RegisterWaitForSingleObject(_signal, (_, _) => Dispatcher.InvokeAsync(ShowSettings), null, Timeout.Infinite, false);

        if (_cfg.IsNew) ShowSettings();       // premier lancement : sans fenêtre, personne ne saurait où est l'application
        try { await _media.StartAsync(); }
        catch (Exception ex) { Log.Write("Contrôles multimédias indisponibles : " + ex.Message); }
        _ = AutoUpdateAsync();
    }

    // ---------- Règles d'affichage ----------
    void OnMedia(MediaInfo i, bool changed)
    {
        _win.SetMedia(i);
        if (!changed || !i.Playing || !_cfg.ShowOnTrackChange || Blocked()) return;
        var s = TargetScreen(); if (s == null) return;
        _win.Reveal(Mode.Full, Area(s), false, _cfg.ForScreen(s.DeviceName).Align);
    }

    void OnEdge(int idx)
    {
        var all = System.Windows.Forms.Screen.AllScreens;
        if (!_cfg.ShowOnTopEdge || Blocked() || _media.Current == null || idx >= all.Length) return;
        var s = all[idx];
        var sc = _cfg.ForScreen(s.DeviceName);
        if (!sc.Enabled) return;
        _win.Reveal(Mode.Mini, Area(s), true, sc.Align);
    }

    void ToggleManual()
    {
        if (_win.IsShown) { _win.Dismiss(); return; }
        var s = TargetScreen(); if (s == null) return;
        _win.Reveal(Mode.Full, Area(s), false, _cfg.ForScreen(s.DeviceName).Align);
    }

    void OnHotkey(int id)
    {
        if (id == HotkeyId.Toggle) ToggleManual();
        else if (id == HotkeyId.Play) _ = _media.Toggle();
        else if (id == HotkeyId.Next) _ = _media.Next();
        else if (id == HotkeyId.Prev) _ = _media.Previous();
    }

    /// Zone où la pilule se place : tout l'écran en haut ; en bas, jusqu'au-dessus de la barre des tâches.
    System.Drawing.Rectangle Area(System.Windows.Forms.Screen s)
    {
        var b = s.Bounds;
        if (_cfg.Position != "bottom") return b;
        return new System.Drawing.Rectangle(b.Left, b.Top, b.Width, Math.Max(1, s.WorkingArea.Bottom - b.Top));
    }

    /// Écran de la souris s'il est activé, sinon l'écran principal, sinon le premier écran activé. Nul = aucun.
    System.Windows.Forms.Screen? TargetScreen()
    {
        var cur = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position);
        if (_cfg.ForScreen(cur.DeviceName).Enabled) return cur;
        var main = System.Windows.Forms.Screen.PrimaryScreen;
        if (main != null && _cfg.ForScreen(main.DeviceName).Enabled) return main;
        foreach (var s in System.Windows.Forms.Screen.AllScreens) if (_cfg.ForScreen(s.DeviceName).Enabled) return s;
        return null;
    }

    // Jeux / vidéos en plein écran / présentation / session verrouillée : on n'affiche rien
    // (Windows ne laisse pas passer au-dessus d'un plein écran exclusif).
    bool Blocked() =>
        (_cfg.PauseWhenLocked && _locked) ||
        (_cfg.HideInFullscreen && Native.SHQueryUserNotificationState(out int s) == 0 && (s == 2 || s == 3 || s == 4));

    void OnSession(object sender, SessionSwitchEventArgs e)     // appelé sur un autre thread
    {
        if (e.Reason == SessionSwitchReason.SessionLock) { _locked = true; if (_cfg.PauseWhenLocked) Dispatcher.InvokeAsync(() => _win.HideNow()); }
        else if (e.Reason == SessionSwitchReason.SessionUnlock) _locked = false;
    }

    // ---------- Raccourcis ----------
    void RegisterHotkey(int id, string combo)
    {
        if (_keys.Set(id, combo)) _active.Add(id);
        else { _active.Remove(id); Log.Write("Raccourci indisponible : " + combo); }
    }

    // ---------- Fenêtre de réglages ----------
    void ShowSettings()
    {
        if (_settings != null)
        {
            if (_settings.WindowState == WindowState.Minimized) _settings.WindowState = WindowState.Normal;
            _settings.Activate();
            return;
        }
        _settings = new SettingsWindow(_cfg, this);
        _settings.Closed += (_, _) => { _settings = null; SaveNow(); };
        _settings.Show();
        _settings.Activate();
    }

    void SaveSoon() { _save.Stop(); _save.Start(); }
    void SaveNow() { _save.Stop(); _cfg?.Save(); }

    // ---------- ISettingsHost ----------
    public void SettingChanged(string key)
    {
        switch (key)
        {
            case "Size": case "TopOffset": case "Position": case "FollowAccent": case "CoverAccent": case "ShowSourceIcon":
            case "Style": case "PillColor": case "Corner": case "Warp":
                _hook.Bottom = _cfg.Position == "bottom";
                _win.ApplyAppearance();
                break;
            case "DisabledApps": case "PreferredApp":
                _media.Reselect();
                break;
            case "Language":
                Loc.Set(_cfg.Language);
                _tray.Relabel();
                break;
        }
        SaveSoon();
    }

    string GetHotkey(int id) => id switch
    {
        HotkeyId.Toggle => _cfg.HotkeyToggle,
        HotkeyId.Play => _cfg.HotkeyPlay,
        HotkeyId.Next => _cfg.HotkeyNext,
        _ => _cfg.HotkeyPrev
    };

    void SetHotkeyValue(int id, string combo)
    {
        if (id == HotkeyId.Toggle) _cfg.HotkeyToggle = combo;
        else if (id == HotkeyId.Play) _cfg.HotkeyPlay = combo;
        else if (id == HotkeyId.Next) _cfg.HotkeyNext = combo;
        else _cfg.HotkeyPrev = combo;
    }

    public bool TrySetHotkey(int id, string combo)
    {
        foreach (int other in new[] { HotkeyId.Toggle, HotkeyId.Play, HotkeyId.Next, HotkeyId.Prev })
            if (other != id && string.Equals(combo, GetHotkey(other), StringComparison.OrdinalIgnoreCase)) return false;
        string mine = GetHotkey(id);
        if (!_keys.Set(id, combo)) { RegisterHotkey(id, mine); return false; }      // on remet l'ancien
        SetHotkeyValue(id, combo);
        _active.Add(id);
        SaveSoon();
        return true;
    }

    public bool HotkeyActive(int id) => _active.Contains(id);

    public void Replay()
    {
        var s = TargetScreen(); if (s == null) return;
        _win.HideNow();
        _win.Reveal(Mode.Full, Area(s), false, _cfg.ForScreen(s.DeviceName).Align);
    }

    public IReadOnlyList<SourceInfo> Sources()
    {
        var list = new List<SourceInfo>();
        var seen = new HashSet<string>();
        foreach (var (id, state) in _media.ActiveSources())
        {
            seen.Add(id);
            list.Add(new SourceInfo(id, MediaNames.Friendly(id), state, !_cfg.DisabledApps.Contains(id)));
        }
        foreach (var id in _cfg.DisabledApps)       // applications coupées mais inactives : on peut les réactiver
            if (seen.Add(id)) list.Add(new SourceInfo(id, MediaNames.Friendly(id), "Inactif", false));
        return list;
    }

    public void SetSourceEnabled(string id, bool enabled)
    {
        if (enabled) _cfg.DisabledApps.Remove(id);
        else if (!_cfg.DisabledApps.Contains(id)) _cfg.DisabledApps.Add(id);
        SettingChanged("DisabledApps");
    }

    public string UpdateStatus()
    {
        if (_cfg.LastUpdateCheck is not DateTime d) return Loc.T("Dernière vérification : jamais.");
        string when = d.Date == DateTime.Today ? Loc.T("aujourd’hui") : Loc.F("le {0}", d.ToString("dd/MM/yyyy"));
        return Loc.F("Dernière vérification : {0} à {1:HH} h {1:mm}.", when, d);
    }

    public async Task<string> CheckUpdatesAsync()
    {
        var r = await Updates.CheckAsync(_cfg.Prerelease);
        _cfg.LastUpdateCheck = DateTime.Now; SaveSoon();
        var now = _cfg.LastUpdateCheck.Value;
        switch (r.State)
        {
            case UpdateState.Available:
                _ = Updates.ApplyAsync();
                return Loc.F("Version {0} trouvée. Téléchargement, puis Island redémarre.", r.Version ?? "");
            case UpdateState.UpToDate:
                return Loc.F("Island est à jour. Vérifié à {0:HH} h {0:mm}.", now);
            case UpdateState.NotInstalled:
                return Loc.T("Mises à jour indisponibles : Island n’a pas été lancé depuis l’installateur.");
            default:
                return Loc.T("Vérification impossible. Les détails sont dans le journal.");
        }
    }

    public void Quit() => Shutdown();

    async Task TrayUpdateAsync() { string msg = await CheckUpdatesAsync(); _tray.Balloon("Island", msg); }

    async Task AutoUpdateAsync()
    {
        var r = await Updates.CheckAsync(_cfg.Prerelease);
        _cfg.LastUpdateCheck = DateTime.Now; SaveSoon();
        if (r.State == UpdateState.Available) await Updates.ApplyAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.SessionSwitch -= OnSession;
        _wait?.Unregister(null);
        _signal?.Dispose();
        SaveNow();
        _keys?.Dispose(); _hook?.Dispose(); _tray?.Dispose();
        base.OnExit(e);
    }
}
