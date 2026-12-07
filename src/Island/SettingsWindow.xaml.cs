using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Island;

/// Fenêtre de réglages. La structure (styles, navigation) est dans le XAML ; les pages sont construites ici,
/// avec les mêmes petites fonctions que la maquette (Row = ligne, Group = bloc, Tg/Seg/Sl = contrôles).
/// Tous les textes passent par T() (français d'origine, anglais via Loc.cs).
public partial class SettingsWindow : Window
{
    sealed record Rec(int Id, Button Btn, Action<string?> Show);
    sealed record RowInfo(string Label, string? Desc);
    sealed record Hit(string Page, string Label, string? Desc);

    static readonly string[] PageKeys = { "general", "appearance", "animation", "performance", "screens", "media", "about" };
    static readonly string[] Aligns = { "center", "left", "right" };
    static readonly double[] Bounces = { 0.4, 1.0, 1.7 };
    static readonly string[] Quals = { "eco", "mid", "hi" };
    static readonly string[] Langs = { "auto", "fr", "en" };
    static readonly string[] Presets = { "#000000", "#1B1F2A", "#0B2545", "#3B1E5A", "#14452F", "#5C1A1B", "#F5F5F5" };

    static string T(string fr) => Loc.T(fr);
    static string F(string fr, params object[] a) => Loc.F(fr, a);

    readonly Settings _cfg;
    readonly ISettingsHost _host;
    readonly DispatcherTimer _replay = new() { Interval = TimeSpan.FromMilliseconds(450) };
    StackPanel _out;                         // où les pages s'écrivent (Host, ou un panneau temporaire pour l'index de recherche)
    Rec? _rec;
    string _page = "general";
    int _screenIdx;
    Color _side, _ink;
    Border? _pvPill, _pvCover;
    TextBlock? _pvText;
    ToggleButton? _warpToggle;
    List<Hit>? _index;
    bool _quiet;                             // vrai pendant qu'on vide la recherche par le code

    public SettingsWindow(Settings cfg, ISettingsHost host)
    {
        _cfg = cfg; _host = host;
        InitializeComponent();
        _out = Host;
        ApplyTheme();
        RelabelShell();
        SourceInitialized += (_, _) => ApplyChrome();
        SystemEvents.UserPreferenceChanged += OnPrefs;
        Closed += (_, _) => { SystemEvents.UserPreferenceChanged -= OnPrefs; _replay.Stop(); };
        _replay.Tick += (_, _) => { _replay.Stop(); _host.Replay(); };
        PreviewKeyDown += OnPreviewKeyDown;
        NavGeneral.IsChecked = true;        // déclenche NavChecked -> première page
    }

    // ---------- Thème ----------
    void ApplyTheme()
    {
        if (SystemParameters.HighContrast) { ApplyHighContrast(); return; }
        bool dark = Theme.IsDark();
        Color acc = _cfg.FollowAccent ? Theme.Accent(dark) : Theme.Rgb(dark ? 0x60CDFF : 0x005FB8);
        Color onAcc = Theme.Luma(acc) > 0.6 ? Theme.Rgb(0x101010) : Colors.White;
        //                 Surf      Side      Grp       Line      Ink       Mute      CtlB      Sel       Raise
        int[] p = dark
            ? new[] { 0x0D1017, 0x0A0D13, 0x121722, 0x232A3A, 0xF2F4F8, 0x9AA3B5, 0x8A93A6, 0x1B2233, 0x2A3246 }
            : new[] { 0xF6F6F6, 0xEEEEEE, 0xFFFFFF, 0xE6E6E6, 0x1A1A1A, 0x5F5F5F, 0x7D7D7D, 0xE2E2E2, 0xFFFFFF };
        SetBrush("Surf", Theme.Rgb(p[0])); SetBrush("Side", Theme.Rgb(p[1])); SetBrush("Grp", Theme.Rgb(p[2]));
        SetBrush("Line", Theme.Rgb(p[3])); SetBrush("Ink", Theme.Rgb(p[4])); SetBrush("Mute", Theme.Rgb(p[5]));
        SetBrush("CtlB", Theme.Rgb(p[6])); SetBrush("Sel", Theme.Rgb(p[7])); SetBrush("Raise", Theme.Rgb(p[8]));
        var r = Theme.Rgb(p[8]);
        SetBrush("RaiseHover", Color.FromArgb(0x73, r.R, r.G, r.B));
        SetBrush("Acc", acc); SetBrush("OnAcc", onAcc);
        _side = Theme.Rgb(p[1]); _ink = Theme.Rgb(p[4]);
    }

    /// Mode contraste élevé de Windows : on reprend exactement les couleurs système, sans nuances.
    void ApplyHighContrast()
    {
        var bg = SystemColors.WindowColor; var fg = SystemColors.WindowTextColor;
        SetBrush("Surf", bg); SetBrush("Side", bg); SetBrush("Grp", bg); SetBrush("Line", fg);
        SetBrush("Ink", fg); SetBrush("Mute", fg); SetBrush("CtlB", fg); SetBrush("Sel", bg); SetBrush("Raise", bg);
        SetBrush("RaiseHover", Color.FromArgb(0x73, bg.R, bg.G, bg.B));
        SetBrush("Acc", SystemColors.HighlightColor); SetBrush("OnAcc", SystemColors.HighlightTextColor);
        _side = bg; _ink = fg;
    }

    void SetBrush(string key, Color c) => Resources[key] = new SolidColorBrush(c);

    /// Barre de titre native, mais sombre/colorée comme la fenêtre (Windows 11 ; ignoré sur les versions qui ne savent pas).
    void ApplyChrome()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h == IntPtr.Zero) return;
        int dark = Theme.IsDark() ? 1 : 0, cap = ColorRef(_side), txt = ColorRef(_ink);
        Native.DwmSetWindowAttribute(h, 20, ref dark, 4);     // DWMWA_USE_IMMERSIVE_DARK_MODE
        Native.DwmSetWindowAttribute(h, 35, ref cap, 4);      // DWMWA_CAPTION_COLOR
        Native.DwmSetWindowAttribute(h, 36, ref txt, 4);      // DWMWA_TEXT_COLOR
    }

    static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    void OnPrefs(object? sender, UserPreferenceChangedEventArgs e)      // autre thread
    {
        if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color && e.Category != UserPreferenceCategory.VisualStyle) return;
        Dispatcher.BeginInvoke(new Action(() => { ApplyTheme(); ApplyChrome(); }));
    }

    // ---------- Langue de la barre latérale ----------
    static string NavFr(string key) => key switch
    {
        "general" => "Général", "appearance" => "Apparence", "animation" => "Animation", "performance" => "Performance",
        "screens" => "Écrans", "media" => "Médias", _ => "À propos"
    };

    void RelabelShell()
    {
        HeadPrefs.Text = T("PRÉFÉRENCES"); HeadSources.Text = T("SOURCES");
        foreach (var c in NavList.Children)
            if (c is RadioButton rb && rb.Tag is string k) rb.Content = T(NavFr(k));
        NavAbout.Content = T(NavFr("about"));
        SearchHint.Text = T("Rechercher dans les réglages");
        System.Windows.Automation.AutomationProperties.SetName(Search, T("Rechercher dans les réglages"));
    }

    void ApplyLanguage()
    {
        Loc.Set(_cfg.Language);
        _index = null;
        RelabelShell();
        Navigate(_page);
    }

    // ---------- Navigation ----------
    void NavChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && rb.Tag is string key)
        {
            if (Search.Text.Length > 0) { _quiet = true; Search.Text = ""; SearchHint.Visibility = Visibility.Visible; _quiet = false; }
            Navigate(key);
        }
    }

    /// Ouvre une page en cochant l'entrée de la barre latérale correspondante.
    void GoTo(string key)
    {
        RadioButton? target = key == "about" ? NavAbout : null;
        foreach (var c in NavList.Children)
            if (c is RadioButton rb && (rb.Tag as string) == key) target = rb;
        if (target != null && target.IsChecked != true) target.IsChecked = true;      // déclenche NavChecked
        else Navigate(key);
    }

    static string PageSub(string key) => key switch
    {
        "general" => "Démarrage, raccourcis et langue.",
        "appearance" => "Une interface calme : la matière se voit seulement quand elle apporte quelque chose.",
        "animation" => "Le mouvement de la pilule : vitesse, rebond et goutte au bord de l’écran.",
        "performance" => "Island reste léger : ces réglages décident quand il se met en veille.",
        "screens" => "Choisis sur quels écrans la pilule peut apparaître, et où.",
        "media" => "Quand la pilule se montre, et pour quelles applications.",
        _ => "Version, mises à jour et journal."
    };

    void RunPage(string key)
    {
        switch (key)
        {
            case "general": PageGeneral(); break;
            case "appearance": PageAppearance(); break;
            case "animation": PageAnimation(); break;
            case "performance": PagePerformance(); break;
            case "screens": PageScreens(); break;
            case "media": PageMedia(); break;
            default: PageAbout(); break;
        }
    }

    void Navigate(string key)
    {
        StopRec();
        _page = key;
        Host.Children.Clear();
        _pvPill = null; _pvCover = null; _pvText = null; _warpToggle = null;
        string title = T(NavFr(key));
        Host.Children.Add(Tx(title, 26, "Ink", FontWeights.SemiBold));
        var s = Tx(T(PageSub(key)), 14, "Mute"); s.Margin = new Thickness(0, 4, 0, 2);
        Host.Children.Add(s);
        RunPage(key);
        Title = "Island – " + title;
        Scroller.ScrollToTop();
        AnnouncePage(title);
    }

    /// Dit le nom de la page aux lecteurs d'écran (Narrateur).
    void AnnouncePage(string title)
    {
        try
        {
            var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(Scroller)
                       ?? System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(Scroller);
            peer?.RaiseNotificationEvent(System.Windows.Automation.Peers.AutomationNotificationKind.ActionCompleted,
                System.Windows.Automation.Peers.AutomationNotificationProcessing.MostRecent, title, "island-page");
        }
        catch { }
    }

    void Changed(string key) => _host.SettingChanged(key);

    /// Rejoue la vraie pilule après un petit délai (évite de la relancer à chaque cran d'un curseur).
    void Replay() { _replay.Stop(); _replay.Start(); }

    void Add(UIElement e) => _out.Children.Add(e);

    // ---------- Recherche ----------
    static string Fold(string s)
    {
        try
        {
            var sb = new StringBuilder();
            foreach (char c in s.Normalize(NormalizationForm.FormD))
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString().ToLowerInvariant();
        }
        catch { return s.ToLowerInvariant(); }
    }

    static IEnumerable<RowInfo> RowsOf(DependencyObject root)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is FrameworkElement fe && fe.Tag is RowInfo ri) yield return ri;
            if (child is DependencyObject d)
                foreach (var r in RowsOf(d)) yield return r;
        }
    }

    /// Construit chaque page hors écran une fois, et note le libellé de chaque ligne.
    List<Hit> BuildIndex()
    {
        var list = new List<Hit>();
        var saved = (_out, _pvPill, _pvCover, _pvText, _warpToggle);
        var scratch = new StackPanel();
        _out = scratch;
        try
        {
            foreach (var key in PageKeys)
            {
                scratch.Children.Clear();
                RunPage(key);
                foreach (var ri in RowsOf(scratch)) list.Add(new Hit(key, ri.Label, ri.Desc));
            }
        }
        catch (Exception ex) { Log.Write("Index de recherche : " + ex.Message); }
        finally { (_out, _pvPill, _pvCover, _pvText, _warpToggle) = saved; }
        return list;
    }

    void SearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_quiet) return;
        if (Search.Text.Trim().Length == 0) { Navigate(_page); return; }
        ShowResults(Search.Text.Trim());
    }

    void ShowResults(string query)
    {
        StopRec();
        _index ??= BuildIndex();
        string q = Fold(query);
        var hits = new List<Hit>();
        foreach (var h in _index)
            if (Fold(T(h.Label)).Contains(q) || (h.Desc != null && Fold(T(h.Desc)).Contains(q))) hits.Add(h);
        Host.Children.Clear();
        _pvPill = null; _pvCover = null; _pvText = null; _warpToggle = null;
        Host.Children.Add(Tx(T("Recherche"), 26, "Ink", FontWeights.SemiBold));
        var sub = Tx(hits.Count == 0 ? F("Aucun réglage ne correspond à « {0} ».", query) : F("{0} résultat(s) pour « {1} ».", hits.Count, query), 14, "Mute");
        sub.Margin = new Thickness(0, 4, 0, 2);
        Host.Children.Add(sub);
        if (hits.Count == 0) return;
        var rows = new List<FrameworkElement>();
        foreach (var h in hits)
        {
            var hit = h;
            var left = new StackPanel { Margin = new Thickness(16, 10, 16, 10) };
            left.Children.Add(Tx(T(hit.Label), 14, "Ink", FontWeights.SemiBold));
            left.Children.Add(Tx(T(NavFr(hit.Page)) + (hit.Desc != null ? " · " + T(hit.Desc) : ""), 12, "Mute"));
            var b = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = left, Focusable = true };
            System.Windows.Automation.AutomationProperties.SetName(b, T(hit.Label) + ", " + T(NavFr(hit.Page)));
            b.MouseLeftButtonUp += (_, _) => GoTo(hit.Page);
            b.KeyDown += (_, e) => { if (e.Key == Key.Enter || e.Key == Key.Space) { GoTo(hit.Page); e.Handled = true; } };
            rows.Add(b);
        }
        Host.Children.Add(Group(null, rows.ToArray()));
        Scroller.ScrollToTop();
    }

    // ---------- Pages ----------
    void PageGeneral()
    {
        Add(Group(T("Démarrage"),
            Row("Lancer Island avec Windows", "La pilule reste cachée jusqu’au premier événement.",
                Tg(Startup.Get(), on => { try { Startup.Set(on); } catch (Exception ex) { Log.Write("Démarrage automatique : " + ex.Message); } })),
            Row("Icône dans la zone de notification", "Nécessaire pour quitter l’application ou rouvrir ces réglages.",
                Tg(true, _ => { }, false))));
        Add(Group(T("Raccourcis globaux"),
            Row("Afficher ou masquer la pilule", "Fonctionne même quand une autre fenêtre est active.",
                HotkeyCtl(HotkeyId.Toggle, () => _cfg.HotkeyToggle)),
            Row("Lecture et pause", null, HotkeyCtl(HotkeyId.Play, () => _cfg.HotkeyPlay)),
            Row("Piste suivante", null, HotkeyCtl(HotkeyId.Next, () => _cfg.HotkeyNext)),
            Row("Piste précédente", null, HotkeyCtl(HotkeyId.Prev, () => _cfg.HotkeyPrev))));
        Add(Group(T("Langue"),
            Row("Langue de l’interface", "Automatique suit la langue d’affichage de Windows.",
                Seg(new[] { T("Automatique"), "Français", "English" }, Math.Max(0, Array.IndexOf(Langs, _cfg.Language)),
                    i => { _cfg.Language = Langs[i]; Changed("Language"); ApplyLanguage(); }))));
    }

    void PageAppearance()
    {
        var cards = new UniformGrid { Columns = 2, Margin = new Thickness(0, 22, 0, 0) };
        bool glass = _cfg.Style == "glass";
        var gl = StyleCard("Verre liquide", "Reflets et profondeur", true, glass,
            () => { _cfg.Style = "glass"; Changed("Style"); if (_warpToggle != null) _warpToggle.IsEnabled = true; UpdatePreview(); Replay(); });
        var nr = StyleCard("Noir profond", "Simple et discret", false, !glass,
            () => { _cfg.Style = "noir"; Changed("Style"); if (_warpToggle != null) _warpToggle.IsEnabled = false; UpdatePreview(); Replay(); });
        nr.Margin = new Thickness(0);
        cards.Children.Add(gl); cards.Children.Add(nr);
        Add(cards);

        Add(Group(T("Pilule"),
            Row("Position", "En bas, la pilule se pose au-dessus de la barre des tâches.",
                Seg(new[] { T("Haut"), T("Bas") }, _cfg.Position == "bottom" ? 1 : 0,
                    i => { _cfg.Position = i == 1 ? "bottom" : "top"; Changed("Position"); Replay(); })),
            Row("Taille", null, Sl(80, 130, Math.Round(_cfg.Size * 100), 1, " %", v => { _cfg.Size = v / 100; Changed("Size"); UpdatePreview(); Replay(); })),
            Row("Distance du bord", null, Sl(4, 80, Math.Round(_cfg.TopOffset), 1, " px", v => { _cfg.TopOffset = v; Changed("TopOffset"); UpdatePreview(); Replay(); })),
            Row("Arrondi des coins", null, Sl(35, 100, Math.Round(_cfg.Corner * 100), 1, " %", v => { _cfg.Corner = v / 100; Changed("Corner"); UpdatePreview(); Replay(); })),
            Row("Couleur de la pilule", "Teinte du verre en style Verre liquide. Le texte s’adapte tout seul.", ColorCtl()),
            Row("Icône de l’application source", "Petite icône de Spotify, du navigateur… dans la pilule.",
                Tg(_cfg.ShowSourceIcon, on => { _cfg.ShowSourceIcon = on; Changed("ShowSourceIcon"); }))));

        var qd = Tx(T(QualityText(_cfg.Quality)), 12, "Mute");
        _warpToggle = Tg(_cfg.Warp, on => { _cfg.Warp = on; Changed("Warp"); Replay(); }, glass);
        Add(Group(T("Effets"),
            Row("Déformation du fond", "Un effet de verre limité au contour de la pilule. Disponible avec le style Verre liquide.", _warpToggle),
            Row("Qualité des effets", null,
                Seg(new[] { T("Économe"), T("Équilibré"), T("Fidèle") }, Array.IndexOf(Quals, _cfg.Quality),
                    i => { _cfg.Quality = Quals[i]; Changed("Quality"); qd.Text = T(QualityText(_cfg.Quality)); Replay(); }), qd)));

        Add(Group(T("Couleurs"),
            Row("Couleur d’accent Windows", "Utilisée pour ces réglages et, sans pochette, pour la progression de la musique.",
                Tg(_cfg.FollowAccent, on => { _cfg.FollowAccent = on; Changed("FollowAccent"); ApplyTheme(); ApplyChrome(); })),
            Row("Couleur de la pochette", "La barre de progression prend la couleur dominante de la pochette.",
                Tg(_cfg.CoverAccent, on => { _cfg.CoverAccent = on; Changed("CoverAccent"); }))));

        var pv = Preview(); pv.Margin = new Thickness(0, 24, 0, 0);
        Add(pv);
    }

    static string QualityText(string q) =>
        q == "eco" ? "Animations limitées à 30 images par seconde, sans flou ni déformation du fond. Le plus économe."
        : q == "hi" ? "Le fond de la pilule est rafraîchi plusieurs fois par seconde. Plus fidèle, un peu plus gourmand."
        : "Le fond est capturé une fois quand la pilule apparaît. Protège la fluidité pendant les animations.";

    void PageAnimation()
    {
        Add(Group(T("Mouvement"),
            Row("Vitesse", null, Sl(50, 200, Math.Round(_cfg.Speed * 100), 5, " %", v => { _cfg.Speed = v / 100; Changed("Speed"); Replay(); })),
            Row("Rebond", null, Seg(new[] { T("Discret"), T("Normal"), T("Marqué") }, NearestBounce(),
                i => { _cfg.Bounce = Bounces[i]; Changed("Bounce"); Replay(); })),
            Row("Goutte au bord de l’écran", "La pilule sort du bord comme une goutte avant de se détacher.",
                Tg(_cfg.DropEffect, on => { _cfg.DropEffect = on; Changed("DropEffect"); Replay(); }))));

        bool winOff = !SystemParameters.ClientAreaAnimation;
        Add(Group(T("Accessibilité"),
            Row("Réduire les animations",
                winOff ? "Activé automatiquement : Windows a désactivé les effets d’animation."
                       : "Supprime la goutte, les rebonds et le défilement des titres. Activé automatiquement si Windows coupe les effets d’animation.",
                Tg(winOff || _cfg.ReduceMotion, on => { _cfg.ReduceMotion = on; Changed("ReduceMotion"); Replay(); }, !winOff))));

        var rp = new Button { Style = (Style)FindResource("Btn"), Content = T("Rejouer l’animation"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 16, 0, 0) };
        rp.Click += (_, _) => _host.Replay();
        Add(rp);

        var pv = Preview(); pv.Margin = new Thickness(0, 24, 0, 0);
        Add(pv);
    }

    int NearestBounce()
    {
        int best = 0;
        for (int i = 1; i < Bounces.Length; i++)
            if (Math.Abs(_cfg.Bounce - Bounces[i]) < Math.Abs(_cfg.Bounce - Bounces[best])) best = i;
        return best;
    }

    void PagePerformance()
    {
        Add(Group(T("Veille"),
            Row("Suspendre quand la session est verrouillée", "La pilule ne s’affiche plus tant que Windows est verrouillé.",
                Tg(_cfg.PauseWhenLocked, on => { _cfg.PauseWhenLocked = on; Changed("PauseWhenLocked"); })),
            Row("Mettre à jour la progression seulement quand la pilule est visible", "Évite de réveiller le processeur pour rien.",
                Tg(true, _ => { }, false))));
    }

    void PageScreens()
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (_screenIdx >= screens.Length) _screenIdx = 0;
        var map = new WrapPanel { Margin = new Thickness(0, 22, 0, 6) };
        var detail = new StackPanel();
        Add(map);
        Add(detail);

        Action fillMap = null!, fillDetail = null!;
        fillMap = () =>
        {
            map.Children.Clear();
            for (int i = 0; i < screens.Length; i++)
            {
                int k = i;
                var sc = screens[i];
                var c = _cfg.ForScreen(sc.DeviceName);
                var b = new RadioButton
                {
                    Style = (Style)FindResource("Mon"), GroupName = "mon", Content = (i + 1).ToString(),
                    IsChecked = i == _screenIdx, Tag = c.Enabled ? null : "off",
                    Width = Math.Max(56, sc.Bounds.Width * 0.05), Height = Math.Max(32, sc.Bounds.Height * 0.05),
                    Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Bottom
                };
                System.Windows.Automation.AutomationProperties.SetName(b, F("Écran {0}", i + 1) + (sc.Primary ? ", " + T("principal") : ""));
                b.Checked += (_, _) => { _screenIdx = k; fillMap(); fillDetail(); };
                map.Children.Add(b);
            }
        };
        fillDetail = () =>
        {
            detail.Children.Clear();
            var sc = screens[_screenIdx];
            var c = _cfg.ForScreen(sc.DeviceName);
            var hm = Native.MonitorFromPoint(new Native.POINT { X = sc.Bounds.Left + sc.Bounds.Width / 2, Y = sc.Bounds.Top + 1 }, 2);
            uint dpi = 96;
            try { Native.GetDpiForMonitor(hm, 0, out dpi, out _); } catch { }
            string res = F("{0} × {1} · échelle {2} %", sc.Bounds.Width, sc.Bounds.Height, (int)Math.Round(dpi * 100.0 / 96));
            detail.Children.Add(Group(F("Écran {0}", _screenIdx + 1) + (sc.Primary ? " (" + T("principal") + ")" : ""),
                Row("Afficher la pilule sur cet écran", null,
                    Tg(c.Enabled, on => { c.Enabled = on; Changed("Screens"); fillMap(); })),
                Row("Position horizontale", null,
                    Seg(new[] { T("Centre"), T("Gauche"), T("Droite") }, Math.Max(0, Array.IndexOf(Aligns, c.Align)),
                        i => { c.Align = Aligns[i]; Changed("Screens"); Replay(); })),
                Row("Résolution", null, Tx(res, 13, "Mute"))));
        };
        fillMap(); fillDetail();
    }

    void PageMedia()
    {
        Add(Group(T("Déclenchement"),
            Row("Afficher au lancement d’une musique", null,
                Tg(_cfg.ShowOnTrackChange, on => { _cfg.ShowOnTrackChange = on; Changed("ShowOnTrackChange"); })),
            Row("Durée d’affichage", null,
                Sl(2, 15, _cfg.ShowSeconds, 1, " s", v => { _cfg.ShowSeconds = (int)Math.Round(v); Changed("ShowSeconds"); })),
            Row("Afficher en touchant le bord de l’écran", "Le bord haut, ou le bord bas si la pilule est en bas.",
                Tg(_cfg.ShowOnTopEdge, on => { _cfg.ShowOnTopEdge = on; Changed("ShowOnTopEdge"); })),
            Row("Masquer pendant les jeux et vidéos en plein écran", "Windows ne permet pas d’afficher par-dessus un plein écran exclusif.",
                Tg(_cfg.HideInFullscreen, on => { _cfg.HideInFullscreen = on; Changed("HideInFullscreen"); })),
            Row("Molette sur la pilule : volume", "Règle le volume du système, comme les touches de volume du clavier.",
                Tg(_cfg.WheelVolume, on => { _cfg.WheelVolume = on; Changed("WheelVolume"); }))));

        var sources = _host.Sources();
        var rows = new List<FrameworkElement>();
        foreach (var src in sources)
        {
            var id = src.Id;
            rows.Add(Row(src.Name, src.State, Tg(src.Enabled, on => _host.SetSourceEnabled(id, on))));
        }
        if (rows.Count == 0)
            rows.Add(Row("Aucune application détectée", "Lance de la musique : l’application apparaîtra ici.", new Border()));
        Add(Group(T("Applications détectées"), rows.ToArray()));

        // Source prioritaire : « Automatique » + jusqu'à 3 applications (détectées, ou celle déjà choisie).
        var names = new List<string> { T("Automatique") };
        var ids = new List<string> { "" };
        foreach (var src in sources)
            if (src.Enabled && ids.Count < 4) { names.Add(src.Name); ids.Add(src.Id); }
        if (_cfg.PreferredApp.Length > 0 && !ids.Contains(_cfg.PreferredApp)) { names.Add(MediaNames.Friendly(_cfg.PreferredApp)); ids.Add(_cfg.PreferredApp); }
        Add(Group(T("Priorité"),
            Row("Source prioritaire", "Quand plusieurs applications jouent en même temps, celle-ci passe devant.",
                Seg(names.ToArray(), Math.Max(0, ids.IndexOf(_cfg.PreferredApp)),
                    i => { _cfg.PreferredApp = ids[i]; Changed("PreferredApp"); }))));

        var n = Tx(T("Island lit les applications qui s’annoncent à Windows par les contrôles multimédias du système."), 12, "Mute");
        n.Margin = new Thickness(2, 12, 2, 0); n.MaxWidth = 520; n.HorizontalAlignment = HorizontalAlignment.Left;
        Add(n);
    }

    void PageAbout()
    {
        string ver = typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3) ?? "?";

        var us = Tx(_host.UpdateStatus(), 12, "Mute");
        var uc = new Button { Style = (Style)FindResource("Btn"), Content = T("Rechercher") };
        uc.Click += async (_, _) =>
        {
            uc.IsEnabled = false; uc.Content = T("Recherche…"); us.Text = T("Connexion au serveur de mises à jour…");
            string r;
            try { r = await _host.CheckUpdatesAsync(); }
            catch (Exception ex) { Log.Write("Recherche de mise à jour : " + ex.Message); r = T("Vérification impossible. Les détails sont dans le journal."); }
            us.Text = r; uc.Content = T("Rechercher"); uc.IsEnabled = true;
        };

        var open = new Button { Style = (Style)FindResource("Btn"), Content = T("Ouvrir le dossier") };
        open.Click += (_, _) =>
        {
            try { Directory.CreateDirectory(Settings.Dir); Process.Start(new ProcessStartInfo(Settings.Dir) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Write("Ouverture du dossier : " + ex.Message); }
        };

        var quit = new Button { Style = (Style)FindResource("Btn"), Content = T("Quitter") };
        quit.Click += (_, _) => _host.Quit();

        Add(Group("Island",
            Row("Version", null, Tx(ver, 13, "Mute")),
            Row("Mises à jour", null, uc, us),
            Row("Canal", "Les préversions peuvent être instables.",
                Seg(new[] { T("Stable"), T("Préversion") }, _cfg.Prerelease ? 1 : 0, i => { _cfg.Prerelease = i == 1; Changed("Prerelease"); })),
            Row("Réglages et journal", "Utile si l’affichage se comporte mal.", open),
            Row("Quitter Island", "Ferme la pilule et les raccourcis. Relancer l’application rouvre ces réglages.", quit)));
    }

    // ---------- Raccourcis : enregistrement d'une combinaison ----------
    FrameworkElement HotkeyCtl(int id, Func<string> get)
    {
        var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var btn = new Button { Style = (Style)FindResource("Btn"), Content = T("Modifier"), Margin = new Thickness(10, 0, 0, 0) };
        Action<string?> show = msg =>
        {
            chips.Children.Clear();
            if (msg != null) { chips.Children.Add(Tx(msg, 12, "Acc")); return; }
            string c = get();
            if (string.IsNullOrEmpty(c)) { chips.Children.Add(Tx(T("Aucun"), 12, "Mute")); return; }
            foreach (var part in HotkeyCombo.Parts(c)) chips.Children.Add(Kbd(part));
            if (!_host.HotkeyActive(id)) { var w = Tx(T("indisponible"), 12, "Mute"); w.Margin = new Thickness(8, 0, 0, 0); chips.Children.Add(w); }
        };
        show(null);
        btn.Click += (_, _) =>
        {
            if (_rec != null && _rec.Btn == btn) { StopRec(); return; }
            StopRec();
            _rec = new Rec(id, btn, show);
            btn.Content = T("Annuler"); btn.Tag = "rec";
            show(T("Appuyez sur les touches…"));
        };
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        p.Children.Add(chips); p.Children.Add(btn);
        return p;
    }

    void StopRec()
    {
        var r = _rec;
        if (r == null) return;
        _rec = null;
        r.Btn.Content = T("Modifier"); r.Btn.Tag = null;
        r.Show(null);
    }

    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var r = _rec;
        if (r == null)
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { Search.Focus(); Search.SelectAll(); e.Handled = true; }
            else if (e.Key == Key.Escape && Search.IsKeyboardFocused && Search.Text.Length > 0) { Search.Text = ""; e.Handled = true; }
            return;
        }
        e.Handled = true;
        Key k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (k == Key.Escape) { StopRec(); return; }
        if (k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift
            || k == Key.LWin || k == Key.RWin || k == Key.System || k == Key.None || k == Key.DeadCharProcessed || k == Key.ImeProcessed) return;
        var m = Keyboard.Modifiers;
        if ((m & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0) return;      // il faut au moins Ctrl, Alt ou Win
        bool ok = _host.TrySetHotkey(r.Id, HotkeyCombo.Format(m, k));
        StopRec();
        if (!ok)
        {
            r.Show(T("Déjà utilisé : choisis une autre combinaison"));
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            t.Tick += (_, _) => { t.Stop(); r.Show(null); };
            t.Start();
        }
    }

    // ---------- Couleur de la pilule ----------
    FrameworkElement ColorCtl()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var swatches = new List<Border>();
        Action refresh = () =>
        {
            foreach (var sw in swatches)
            {
                bool sel = string.Equals((string)sw.Tag, _cfg.PillColor, StringComparison.OrdinalIgnoreCase);
                sw.BorderBrush = (Brush)FindResource(sel ? "Acc" : "CtlB");
                sw.BorderThickness = new Thickness(sel ? 2.5 : 1);
            }
        };
        foreach (var hex in Presets)
        {
            string h = hex;
            var sw = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 6, 0),
                Cursor = Cursors.Hand, Tag = h, Focusable = true,
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h))
            };
            System.Windows.Automation.AutomationProperties.SetName(sw, h);
            sw.MouseLeftButtonUp += (_, _) => SetPillColor(h, refresh);
            sw.KeyDown += (_, e) => { if (e.Key == Key.Space || e.Key == Key.Enter) { SetPillColor(h, refresh); e.Handled = true; } };
            swatches.Add(sw); panel.Children.Add(sw);
        }
        var more = new Button { Style = (Style)FindResource("Btn"), Content = T("Autre…"), Margin = new Thickness(6, 0, 0, 0) };
        more.Click += (_, _) =>
        {
            using var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true };
            try { var c = (Color)ColorConverter.ConvertFromString(_cfg.PillColor); dlg.Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B); } catch { }
            if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                SetPillColor("#" + dlg.Color.R.ToString("X2") + dlg.Color.G.ToString("X2") + dlg.Color.B.ToString("X2"), refresh);
        };
        panel.Children.Add(more);
        refresh();
        return panel;
    }

    void SetPillColor(string hex, Action refresh)
    {
        _cfg.PillColor = hex; Changed("PillColor"); UpdatePreview(); refresh(); Replay();
    }

    // ---------- Aperçu ----------
    static Brush Gradient(int a, int b, int c) =>
        new LinearGradientBrush(
            new GradientStopCollection { new GradientStop(Theme.Rgb(a), 0), new GradientStop(Theme.Rgb(b), 0.52), new GradientStop(Theme.Rgb(c), 1) },
            new Point(0, 0), new Point(1, 1));

    static Brush IrisBrush() =>
        new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(200, 255, 214, 128), 0), new GradientStop(Color.FromArgb(200, 255, 128, 168), 0.25),
                new GradientStop(Color.FromArgb(200, 112, 170, 255), 0.5), new GradientStop(Color.FromArgb(200, 128, 255, 214), 0.75),
                new GradientStop(Color.FromArgb(200, 255, 214, 128), 1)
            }, new Point(0, 0), new Point(1, 1));

    FrameworkElement Preview()
    {
        var wall = new Grid { Height = 150, ClipToBounds = true };
        wall.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = Gradient(0x5D7686, 0x8FA5B1, 0xC9B9A6) });
        wall.Children.Add(new Border { Height = 5, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Black });
        wall.Children.Add(new Border
        {
            Width = 260, Height = 78, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(60, 0, 0, -24), CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromArgb(56, 255, 255, 255))
        });
        wall.Children.Add(new Border
        {
            Width = 200, Height = 78, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 50, -40), CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromArgb(46, 0, 0, 0))
        });

        _pvCover = new Border { Background = Gradient(0xE8D5B8, 0x8A6F55, 0x2D3B52) };
        _pvText = new TextBlock
        {
            Text = T("Titre en cours"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var inner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        inner.Children.Add(_pvCover); inner.Children.Add(_pvText);
        _pvPill = new Border { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Child = inner };
        wall.Children.Add(_pvPill);
        UpdatePreview();
        return wall;
    }

    void UpdatePreview()
    {
        if (_pvPill == null || _pvCover == null || _pvText == null) return;
        double z = _cfg.Size;
        Color pc;
        try { pc = (Color)ColorConverter.ConvertFromString(_cfg.PillColor); } catch { pc = Colors.Black; }
        bool glass = _cfg.Style == "glass";
        _pvPill.Background = new SolidColorBrush(glass ? Color.FromArgb(0x99, pc.R, pc.G, pc.B) : pc);
        _pvPill.BorderBrush = glass ? IrisBrush() : null;
        _pvPill.BorderThickness = new Thickness(glass ? 1.5 : 0);
        _pvText.Foreground = new SolidColorBrush(Theme.Luma(pc) > 0.6 ? Color.FromRgb(0x14, 0x14, 0x14) : Colors.White);
        _pvPill.Width = 190 * z; _pvPill.Height = 36 * z; _pvPill.CornerRadius = new CornerRadius(18 * z * _cfg.Corner);
        _pvPill.Margin = new Thickness(0, Math.Min(_cfg.TopOffset, 100) + 5, 0, 0);
        _pvPill.Padding = new Thickness(11 * z, 0, 11 * z, 0);
        _pvCover.Width = 22 * z; _pvCover.Height = 22 * z; _pvCover.CornerRadius = new CornerRadius(7 * z);
        _pvCover.Margin = new Thickness(0, 0, 8 * z, 0);
        _pvText.FontSize = 12 * z;
    }

    RadioButton StyleCard(string title, string sub, bool glass, bool selected, Action onPick)
    {
        var g = new Grid { Height = 136 };
        g.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(10),
            Background = glass ? Gradient(0x2B4FE0, 0x1B2A63, 0x8EA2DA) : Gradient(0x1A2F44, 0x6F94A8, 0xC4A98E)
        });
        var pill = new Border
        {
            Width = 106, Height = 20, CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 18, 0, 0)
        };
        if (glass)
        {
            pill.Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255));
            pill.BorderBrush = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255));
            pill.BorderThickness = new Thickness(1.5);
        }
        else pill.Background = Brushes.Black;
        g.Children.Add(pill);
        var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(14, 0, 14, 12) };
        txt.Children.Add(new TextBlock { Text = T(title), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 15 });
        txt.Children.Add(new TextBlock { Text = T(sub), Foreground = new SolidColorBrush(Color.FromArgb(205, 255, 255, 255)), FontSize = 12 });
        g.Children.Add(txt);
        var rb = new RadioButton { Style = (Style)FindResource("Card"), GroupName = "pillstyle", Content = g, IsChecked = selected };
        System.Windows.Automation.AutomationProperties.SetName(rb, T(title));
        rb.Checked += (_, _) => onPick();
        return rb;
    }

    // ---------- Petites briques (mêmes noms que la maquette HTML) ----------
    TextBlock Tx(string text, double size, string brushKey, FontWeight? weight = null)
    {
        var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        if (weight != null) t.FontWeight = weight.Value;
        return t;
    }

    /// Une ligne de réglage : libellé + description à gauche, contrôle à droite. Le texte d'origine (français) est
    /// gardé dans Tag : c'est ce que la recherche indexe.
    FrameworkElement Row(string label, string? desc, FrameworkElement ctl, TextBlock? descBlock = null)
    {
        var g = new Grid { MinHeight = 52, Tag = new RowInfo(label, desc) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { Margin = new Thickness(16, 11, 20, 11), VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(Tx(T(label), 14, "Ink", FontWeights.SemiBold));
        var d = descBlock ?? (string.IsNullOrEmpty(desc) ? null : Tx(T(desc), 12, "Mute"));
        if (d != null)
        {
            d.MaxWidth = 440; d.HorizontalAlignment = HorizontalAlignment.Left; d.Margin = new Thickness(0, 2, 0, 0);
            left.Children.Add(d);
        }
        ctl.Margin = new Thickness(0, 0, 16, 0);
        ctl.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(ctl, 1);
        g.Children.Add(left); g.Children.Add(ctl);
        System.Windows.Automation.AutomationProperties.SetName(ctl, T(label));
        return g;
    }

    /// Un bloc de lignes avec son titre et des filets entre les lignes.
    FrameworkElement Group(string? title, params FrameworkElement[] rows)
    {
        var sp = new StackPanel();
        if (title != null)
        {
            var h = Tx(title, 13, "Mute", FontWeights.SemiBold);
            h.Margin = new Thickness(2, 24, 0, 8);
            sp.Children.Add(h);
        }
        var body = new StackPanel();
        for (int i = 0; i < rows.Length; i++)
        {
            if (i > 0)
            {
                var sep = new Border { Height = 1 };
                sep.SetResourceReference(Border.BackgroundProperty, "Line");
                body.Children.Add(sep);
            }
            body.Children.Add(rows[i]);
        }
        var card = new Border { CornerRadius = new CornerRadius(10), Child = body };
        card.SetResourceReference(Border.BackgroundProperty, "Grp");
        sp.Children.Add(card);
        return sp;
    }

    ToggleButton Tg(bool on, Action<bool> set, bool enabled = true)
    {
        var t = new ToggleButton { Style = (Style)FindResource("Toggle"), IsChecked = on, IsEnabled = enabled };
        t.Click += (_, _) => set(t.IsChecked == true);
        return t;
    }

    FrameworkElement Seg(string[] labels, int selected, Action<int> pick, bool[]? disabled = null)
    {
        string grp = Guid.NewGuid().ToString();
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < labels.Length; i++)
        {
            int k = i;
            var rb = new RadioButton
            {
                Style = (Style)FindResource("SegItem"), Content = labels[i], GroupName = grp,
                IsChecked = i == selected, IsEnabled = !(disabled != null && disabled[i])
            };
            rb.Checked += (_, _) => pick(k);
            panel.Children.Add(rb);
        }
        var b = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(2), Child = panel };
        b.SetResourceReference(Border.BackgroundProperty, "Sel");
        return b;
    }

    FrameworkElement Sl(double min, double max, double val, double step, string unit, Action<double> set)
    {
        var s = new Slider
        {
            Style = (Style)FindResource("Slide"), Minimum = min, Maximum = max, Value = val,
            SmallChange = step, LargeChange = step * 5, TickFrequency = step, IsSnapToTickEnabled = true
        };
        var o = Tx("", 13, "Mute");
        o.MinWidth = 52; o.TextAlignment = TextAlignment.Right; o.VerticalAlignment = VerticalAlignment.Center; o.Margin = new Thickness(12, 0, 0, 0);
        Action upd = () => o.Text = Math.Round(s.Value).ToString() + unit;
        upd();
        s.ValueChanged += (_, _) => { upd(); set(s.Value); };
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        p.Children.Add(s); p.Children.Add(o);
        return p;
    }

    FrameworkElement Kbd(string text)
    {
        var t = Tx(text, 12, "Ink");
        t.TextWrapping = TextWrapping.NoWrap;
        var b = new Border
        {
            BorderThickness = new Thickness(1, 1, 1, 2), CornerRadius = new CornerRadius(4),
            Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(2, 0, 2, 0), Child = t
        };
        b.SetResourceReference(Border.BorderBrushProperty, "CtlB");
        b.SetResourceReference(Border.BackgroundProperty, "Raise");
        return b;
    }
}
