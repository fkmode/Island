using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Island;

public enum Mode { Hidden, Mini, Full }

/// Fenêtre de la pilule. Animation = ressorts (voir HANDOFF.md, section Animation).
public partial class IslandWindow : Window
{
    const double WinW = 380;
    // La hauteur suit la distance au bord et la taille : pas de zone transparente inutile qui intercepte les clics.
    double WinH => Math.Max(160, Math.Ceiling((_cfg.TopOffset + 140) * _cfg.Size) + 8);

    // Modes de ressort [raideur, amortissement] : 0 = floraison (rebond), 1 = chute douce, 2 = serré
    static readonly double[][] M = { new[] { 220.0, 17 }, new[] { 90.0, 12 }, new[] { 200.0, 26 } };
    const string Pause = "M6,4 H10 V20 H6 Z M14,4 H18 V20 H14 Z", Play = "M7,4.5 V19.5 L20,12 Z";
    const double MiniTextW = 148, FullTextW = 170;     // largeur disponible pour les titres

    sealed class Sp
    {
        public double X, V, T, K = 220, C = 17;
        public void Snap(double v) { X = T = v; V = 0; }
        public void To(double t, int m, double bounce) { T = t; K = M[m][0]; C = M[m][1] * (m == 2 ? 1 : 1 / Math.Sqrt(bounce)); }
    }

    static readonly Brush Placeholder = MakePlaceholder();
    static readonly Brush Iris = MakeIris();

    readonly Settings _cfg;
    readonly Sp _w = new(), _h = new(), _p = new(), _a = new();   // largeur, hauteur, position, largeur de la bosse au bord
    readonly Sp[] _all;
    readonly DispatcherTimer _auto = new(), _prog = new() { Interval = TimeSpan.FromMilliseconds(500) };
    readonly DispatcherTimer _glass = new() { Interval = TimeSpan.FromMilliseconds(110) };
    readonly IntPtr _hwnd;
    Mode _mode = Mode.Hidden; int _gen; bool _running; long _t; MediaInfo? _info; byte[]? _coverSrc; bool _coverInit;
    Color? _coverColor; string _srcId = ""; bool _contentVisible; Brush? _tintBrush;

    double _gap => _cfg.TopOffset;
    bool Bottom => _cfg.Position == "bottom";
    static bool HighContrast => SystemParameters.HighContrast;
    bool Glass => _cfg.Style == "glass" && !HighContrast;
    // « Réduire les animations » : réglage Island OU réglage Windows « Effets d'animation » coupé.
    bool Reduced => _cfg.ReduceMotion || !SystemParameters.ClientAreaAnimation;
    bool UseDrop => _cfg.DropEffect && !Reduced;
    double Bn => Reduced ? 0.3 : _cfg.Bounce;       // 0,3 = amortissement fort, quasiment sans rebond

    public MediaService? Media { get; set; }
    public bool IsShown => _mode != Mode.Hidden;

    public IslandWindow(Settings cfg)
    {
        _cfg = cfg; InitializeComponent(); _all = new[] { _w, _h, _p, _a };
        _w.Snap(64); _h.Snap(22); _p.Snap(-40); _a.Snap(0);
        Pill.RenderTransform = new ScaleTransform(1, 1);
        MiniCover.Background = Placeholder; FullCover.Background = Placeholder;
        Sheen.Background = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(72, 255, 255, 255), 0),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.5),
                new GradientStop(Color.FromArgb(22, 255, 255, 255), 1)
            }, new Point(0, 0), new Point(0.7, 1));
        PlayIcon.Data = Geometry.Parse(Play);
        System.Windows.Automation.AutomationProperties.SetName(PrevBtn, Loc.T("Piste précédente"));
        System.Windows.Automation.AutomationProperties.SetName(PlayBtn, Loc.T("Lecture ou pause"));
        System.Windows.Automation.AutomationProperties.SetName(NextBtn, Loc.T("Piste suivante"));
        System.Windows.Automation.AutomationProperties.SetName(Track, Loc.T("Progression du titre"));
        ApplyAppearance();
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        long ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
        Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE));
        _auto.Tick += (_, _) => { if (Pill.IsMouseOver) return; _auto.Stop(); Dismiss(); };
        _prog.Tick += (_, _) => UpdateProgress();
        _glass.Tick += (_, _) => { if (CanGlass()) RefreshGlass(); else _glass.Stop(); };
        // Thème, contraste élevé ou couleur d'accentuation modifiés dans Windows : on réapplique.
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.BeginInvoke(new Action(ApplyAppearance));
        Draw();
    }

    static (double w, double h) Dim(Mode m) => m == Mode.Full ? (270, 126) : (200, 34);
    Task Wait(int ms) => Task.Delay((int)(ms / _cfg.Speed));

    // ---------- Apparition / disparition ----------
    public async void Reveal(Mode m, System.Drawing.Rectangle screen, bool hover, string align = "center")
    {
        int g = ++_gen; double b = Bn; _auto.Stop();
        if (_mode != Mode.Hidden) { SetMode(m); ScheduleHide(hover); return; }
        _mode = m; ApplyContent(m);
        PlaceOn(screen, align);
        FadeContent(0, 0);
        StopGlass();
        var (tw, th) = Dim(m);
        _w.Snap(54); _h.Snap(16); _p.Snap(-30); _a.Snap(0); Draw();
        if (UseDrop)
        {
            _a.To(Math.Max(80, tw * .7), 2, b); _w.To(54, 2, b); _h.To(16, 2, b); _p.To(-3, 2, b); Run();      // bosse qui sort du bord
            await Wait(170); if (g != _gen) return;
            _w.To(Math.Max(40, tw * .3), 1, b); _h.To(th + 10, 1, b); _p.To(_gap + 6, 1, b); Run();            // goutte qui tombe
            await Wait(250); if (g != _gen) return;
            _a.To(0, 2, b); Run();                                                                             // le fil casse
            await Wait(220); if (g != _gen) return;
        }
        _w.To(tw, 0, b); _h.To(th, 0, b); _p.To(_gap, 1, b); Run();                                            // la goutte s'élargit en pilule
        await Wait(UseDrop ? 120 : 300); if (g != _gen) return;
        FadeIn(180);
        ScheduleHide(hover);
    }

    /// Masque tout de suite, sans animation (annule aussi une animation en cours).
    public void HideNow()
    {
        ++_gen; _auto.Stop(); _prog.Stop();
        if (_running) { CompositionTarget.Rendering -= Tick; _running = false; }
        _contentVisible = false; StopMarquee(); StopGlass();
        Hide(); _mode = Mode.Hidden;
    }

    public async void Dismiss()
    {
        if (_mode == Mode.Hidden) return;
        int g = ++_gen; double b = Bn; _auto.Stop(); _prog.Stop();
        FadeContent(0, 120); StopMarquee();
        var (tw, th) = Dim(_mode);
        if (UseDrop)
        {
            _a.To(Math.Max(80, tw * .7), 2, b); _w.To(Math.Max(40, tw * .3), 0, b); _h.To(th + 8, 0, b); _p.To(_gap + 4, 0, b); Run();
            await Wait(200); if (g != _gen) return;
            _w.To(54, 1, b); _h.To(16, 1, b); _p.To(-2, 1, b); Run();
            await Wait(440); if (g != _gen) return;
            _a.To(0, 2, b); Run();
            await Wait(120); if (g != _gen) return;
        }
        _w.To(54, 2, b); _h.To(16, 2, b); _p.To(-40, 2, b); Run();
        await Wait(250); if (g != _gen) return;
        StopGlass();
        Hide(); _mode = Mode.Hidden;
    }

    void SetMode(Mode m)
    {
        _mode = m; ApplyContent(m); var (tw, th) = Dim(m); double b = Bn;
        _w.To(tw, 0, b); _h.To(th, 0, b); _p.To(_gap, 1, b); _a.To(0, 2, b); Run();
        FadeContent(0, 0); FadeIn(200);
    }

    void ApplyContent(Mode m)
    {
        Mini.Visibility = m == Mode.Mini ? Visibility.Visible : Visibility.Collapsed;
        Full.Visibility = m == Mode.Full ? Visibility.Visible : Visibility.Collapsed;
        if (m == Mode.Full) _prog.Start(); else _prog.Stop();
        UpdateProgress();
    }

    void ScheduleHide(bool hover)
    {
        _auto.Interval = hover ? TimeSpan.FromMilliseconds(1400) : TimeSpan.FromSeconds(_cfg.ShowSeconds);
        _auto.Stop(); _auto.Start();
    }

    void FadeContent(double to, int ms)
    {
        if (to <= 0) _contentVisible = false;
        Content.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)));
    }

    /// Le contenu devient visible : on lance le défilement des titres et, si les ressorts sont déjà posés, le verre.
    void FadeIn(int ms)
    {
        FadeContent(1, ms); _contentVisible = true; RestartMarquee();
        if (!_running) OnSettled();
    }

    void PlaceOn(System.Drawing.Rectangle b, string align)
    {
        var hm = Native.MonitorFromPoint(new Native.POINT { X = b.Left + b.Width / 2, Y = b.Top + 1 }, 2);
        uint dpi = 96; try { Native.GetDpiForMonitor(hm, 0, out dpi, out _); } catch { }
        double sc = dpi / 96.0; int w = (int)(WinW * sc), h = (int)(WinH * sc);
        ApplyAppearance();                                      // la hauteur de la fenêtre peut avoir changé
        if (!IsVisible) Show();
        int x = align == "left" ? b.Left + (int)(12 * sc) : align == "right" ? b.Right - w - (int)(12 * sc) : b.Left + (b.Width - w) / 2;
        int y = Bottom ? b.Bottom - h : b.Top;
        Native.SetWindowPos(_hwnd, new IntPtr(-1), x, y, w, h, 0x0010 | 0x0040);   // NOACTIVATE | SHOWWINDOW
    }

    // ---------- Apparence ----------
    Color PillColor
    {
        get { try { return (Color)ColorConverter.ConvertFromString(_cfg.PillColor); } catch { return Colors.Black; } }
    }

    Color Ink
    {
        get
        {
            if (HighContrast) return SystemColors.WindowTextColor;
            return Theme.Luma(PillColor) > 0.6 ? Color.FromRgb(0x14, 0x14, 0x14) : Colors.White;
        }
    }

    /// Taille, position (haut/bas), couleurs, style : à rappeler quand l'un de ces réglages change.
    public void ApplyAppearance()
    {
        double z = _cfg.Size;
        Root.RenderTransformOrigin = new Point(0, 0);
        Root.RenderTransform = new MatrixTransform(z, 0, 0, Bottom ? -z : z, WinW / 2 * (1 - z), Bottom ? WinH : 0);
        Content.RenderTransformOrigin = new Point(0.5, 0.5);
        Content.RenderTransform = Bottom ? new ScaleTransform(1, -1) : Transform.Identity;     // le texte reste à l'endroit
        ApplyStyle();
        UpdateFill();
        UpdateSourceIcon();
        if (_mode != Mode.Hidden) RestartMarquee();
    }

    void ApplyStyle()
    {
        var pc = HighContrast ? SystemColors.WindowColor : PillColor;
        var ink = Ink;
        var inkBr = new SolidColorBrush(ink);
        MiniTitle.Foreground = inkBr; FullTitle.Foreground = inkBr;
        PrevIcon.Fill = inkBr; PlayIcon.Fill = inkBr; NextIcon.Fill = inkBr;
        FullArtist.Foreground = new SolidColorBrush(Color.FromArgb(0xAA, ink.R, ink.G, ink.B));
        Track.Background = new SolidColorBrush(Color.FromArgb(0x55, ink.R, ink.G, ink.B));
        if (HighContrast)
        {
            var b = new SolidColorBrush(pc);
            Pill.Background = b; Neck.Fill = b;
            Pill.BorderBrush = new SolidColorBrush(SystemColors.WindowTextColor); Pill.BorderThickness = new Thickness(2);
            Sheen.Visibility = Visibility.Collapsed; StopGlass();
        }
        else if (Glass)
        {
            _tintBrush = new SolidColorBrush(Color.FromArgb(0x78, pc.R, pc.G, pc.B));
            Pill.Background = _tintBrush; Neck.Fill = _tintBrush;
            Pill.BorderBrush = Iris; Pill.BorderThickness = new Thickness(1.5);
            Sheen.Visibility = Visibility.Visible;
        }
        else
        {
            var b = new SolidColorBrush(pc);
            Pill.Background = b; Neck.Fill = b;
            Pill.BorderBrush = null; Pill.BorderThickness = new Thickness(0);
            Sheen.Visibility = Visibility.Collapsed; StopGlass();
        }
    }

    /// Couleur de la barre de progression : pochette, sinon accent Windows, sinon la couleur du texte.
    void UpdateFill()
    {
        Color c;
        if (HighContrast) c = SystemColors.HighlightColor;
        else if (_cfg.CoverAccent && _coverColor is Color cc) c = cc;
        else if (_cfg.FollowAccent) c = Theme.Accent(Theme.Luma(PillColor) < 0.6);
        else c = Ink;
        Fill.Background = new SolidColorBrush(c);
    }

    void UpdateSourceIcon()
    {
        ImageSource? ic = _cfg.ShowSourceIcon ? AppIcons.Get(_srcId) : null;
        SrcIcon.Source = ic;
        SrcIcon.Visibility = ic != null ? Visibility.Visible : Visibility.Collapsed;
    }

    static Brush MakePlaceholder()
    {
        var bg = new GeometryDrawing(
            new LinearGradientBrush(Color.FromRgb(0x3A, 0x44, 0x5E), Color.FromRgb(0x1C, 0x20, 0x2E), 45), null,
            new RectangleGeometry(new Rect(0, 0, 24, 24)));
        var note = new GeometryGroup { FillRule = FillRule.Nonzero };
        note.Children.Add(new EllipseGeometry(new Point(9.3, 17.6), 3.1, 2.6));
        note.Children.Add(new RectangleGeometry(new Rect(11.6, 5.2, 1.7, 12.6)));
        note.Children.Add(Geometry.Parse("M13.3,5.2 L18.6,7.4 L18.6,10.4 L13.3,8.2 Z"));
        var fg = new GeometryDrawing(new SolidColorBrush(Color.FromArgb(215, 255, 255, 255)), null, note);
        var dg = new DrawingGroup();
        dg.Children.Add(bg); dg.Children.Add(fg);
        var br = new DrawingBrush(dg) { Stretch = Stretch.UniformToFill };
        br.Freeze();
        return br;
    }

    static Brush MakeIris()
    {
        var b = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(200, 255, 214, 128), 0),
                new GradientStop(Color.FromArgb(200, 255, 128, 168), 0.25),
                new GradientStop(Color.FromArgb(200, 112, 170, 255), 0.5),
                new GradientStop(Color.FromArgb(200, 128, 255, 214), 0.75),
                new GradientStop(Color.FromArgb(200, 255, 214, 128), 1)
            }, new Point(0, 0), new Point(1, 1));
        b.Freeze();
        return b;
    }

    // ---------- Verre liquide : fond flouté + réfraction au bord ----------
    bool CanGlass() => _contentVisible && _mode != Mode.Hidden && Glass && _cfg.Quality != "eco" && IsVisible;

    /// Appelé quand les ressorts sont posés. Équilibré : une capture ; Fidèle : capture environ 9 fois par seconde.
    void OnSettled()
    {
        if (!CanGlass()) { _glass.Stop(); return; }
        RefreshGlass();
        if (_cfg.Quality == "hi") { if (!_glass.IsEnabled) _glass.Start(); } else _glass.Stop();
    }

    void StopGlass()
    {
        _glass.Stop();
        if (Glass && _tintBrush != null) Pill.Background = _tintBrush;       // on lâche l'image du fond
    }

    void RefreshGlass()
    {
        try
        {
            if (Pill.ActualWidth < 20 || Pill.ActualHeight < 10) return;
            var tl = Pill.PointToScreen(new Point(0, 0));
            var br = Pill.PointToScreen(new Point(Pill.ActualWidth, Pill.ActualHeight));
            int x = (int)Math.Round(Math.Min(tl.X, br.X)), y = (int)Math.Round(Math.Min(tl.Y, br.Y));
            int w = (int)Math.Round(Math.Abs(br.X - tl.X)), h = (int)Math.Round(Math.Abs(br.Y - tl.Y));
            if (w < 20 || h < 10 || w > 2400 || h > 1200) return;
            double k = w / Pill.ActualWidth;                              // pixels par unité de la pilule
            double radius = Pill.CornerRadius.TopLeft * k;
            double scale = VisualTreeHelper.GetDpi(this).PixelsPerDip * _cfg.Size;
            int m = (int)Math.Ceiling(20 * scale) + 8;
            int sw = w + 2 * m, sh = h + 2 * m;

            var src = new byte[sw * sh * 4];
            // CopyFromScreen (sans CAPTUREBLT) ignore les fenêtres en couches : la pilule elle-même n'est pas capturée.
            using (var bmp = new System.Drawing.Bitmap(sw, sh, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var gr = System.Drawing.Graphics.FromImage(bmp))
                    gr.CopyFromScreen(x - m, y - m, 0, 0, new System.Drawing.Size(sw, sh), System.Drawing.CopyPixelOperation.SourceCopy);
                var data = bmp.LockBits(new System.Drawing.Rectangle(0, 0, sw, sh), System.Drawing.Imaging.ImageLockMode.ReadOnly,
                                        System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, src, 0, src.Length);
                bmp.UnlockBits(data);
            }

            var pc = PillColor;
            byte[] o = GlassMath.Render(src, sw, sh, m, w, h, radius, scale, _cfg.Warp, pc.R, pc.G, pc.B, 0.42);
            if (Bottom) FlipRows(o, w, h);                                // la pilule est dessinée à l'envers dans ce cas
            var bs = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, o, w * 4);
            bs.Freeze();
            var ib = new ImageBrush(bs) { Stretch = Stretch.Fill };
            ib.Freeze();
            Pill.Background = ib;
        }
        catch (Exception ex) { Log.Write("Verre liquide : " + ex.Message); _glass.Stop(); }
    }

    static void FlipRows(byte[] a, int w, int h)
    {
        int stride = w * 4; var row = new byte[stride];
        for (int y = 0; y < h / 2; y++)
        {
            Buffer.BlockCopy(a, y * stride, row, 0, stride);
            Buffer.BlockCopy(a, (h - 1 - y) * stride, a, y * stride, stride);
            Buffer.BlockCopy(row, 0, a, (h - 1 - y) * stride, stride);
        }
    }

    // ---------- Défilement des titres trop longs ----------
    void RestartMarquee()
    {
        StopMarquee();
        if (_mode == Mode.Mini) Scroll(MiniTitle, MiniTextW);
        else if (_mode == Mode.Full) { Scroll(FullTitle, FullTextW); Scroll(FullArtist, FullTextW); }
    }

    void StopMarquee()
    {
        foreach (var tb in new[] { MiniTitle, FullTitle, FullArtist })
            if (tb.RenderTransform is TranslateTransform tt) { tt.BeginAnimation(TranslateTransform.XProperty, null); tt.X = 0; }
    }

    void Scroll(TextBlock tb, double avail)
    {
        if (tb.RenderTransform is not TranslateTransform tt) { tt = new TranslateTransform(); tb.RenderTransform = tt; }
        tt.BeginAnimation(TranslateTransform.XProperty, null); tt.X = 0;
        if (Reduced)
        {
            tb.Width = avail; tb.TextTrimming = TextTrimming.CharacterEllipsis;       // sans mouvement : points de suspension
            return;
        }
        tb.Width = double.NaN; tb.TextTrimming = TextTrimming.None;
        tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double ov = tb.DesiredSize.Width - avail;
        if (ov <= 4) return;
        double move = ov / 35.0;                                                      // 35 px par seconde
        var a = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.2))));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(-ov, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.2 + move))));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(-ov, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.2 + move))));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.6 + move))));
        tt.BeginAnimation(TranslateTransform.XProperty, a);
    }

    // ---------- Ressorts ----------
    void Run() { if (_running) return; _running = true; _t = Stopwatch.GetTimestamp(); CompositionTarget.Rendering += Tick; }

    void Tick(object? s, EventArgs e)
    {
        long now = Stopwatch.GetTimestamp();
        if (_cfg.Quality == "eco" && now - _t < Stopwatch.Frequency * 0.031) return;     // 30 images par seconde
        double dt = Math.Min((now - _t) / (double)Stopwatch.Frequency, .033) * _cfg.Speed; _t = now;
        bool moving = false; int n = Math.Max(1, (int)Math.Ceiling(dt / .004)); double h = dt / n;
        foreach (var sp in _all)
        {
            for (int i = 0; i < n; i++) { sp.V += ((sp.T - sp.X) * sp.K - sp.V * sp.C) * h; sp.X += sp.V * h; }
            if (Math.Abs(sp.T - sp.X) > .05 || Math.Abs(sp.V) > .05) moving = true; else { sp.X = sp.T; sp.V = 0; }
        }
        Draw();
        if (!moving) { CompositionTarget.Rendering -= Tick; _running = false; OnSettled(); }     // zéro CPU quand rien ne bouge
    }

    void Draw()
    {
        double w = Math.Max(_w.X, 4), h = Math.Max(_h.X, 4);
        Pill.Width = w; Pill.Height = h;
        Pill.CornerRadius = new CornerRadius(Math.Min(h / 2, 26) * _cfg.Corner);
        Sheen.CornerRadius = Pill.CornerRadius;
        Canvas.SetLeft(Pill, (WinW - w) / 2); Canvas.SetTop(Pill, _p.X);
        double v = Math.Max(-.2, Math.Min(.2, _p.V / 1400));                           // étirement / écrasement selon la vitesse
        var st = (ScaleTransform)Pill.RenderTransform; st.ScaleX = 1 - v * .6; st.ScaleY = 1 + v;
        DrawNeck(w, h);
    }

    void DrawNeck(double w, double h)
    {
        double aw = Math.Max(_a.X, 0), top = _p.X, yEnd = top + h * .5;
        double nw = aw > 8 ? Math.Max(0, Math.Min(w * .2, 26) - Math.Max(top, 0) * 1.3) : 0;
        if (nw < .5 || yEnd < 2) { Neck.Data = null; return; }
        double cx = WinW / 2, yMid = Math.Min(Math.Max(top * .6, 4), yEnd), k = (aw - nw) / 2 * .6;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(cx - aw / 2, 0), true, true);
            c.LineTo(new Point(cx + aw / 2, 0), false, false);
            c.BezierTo(new Point(cx + aw / 2 - k, 0), new Point(cx + nw / 2, yMid * .5), new Point(cx + nw / 2, yMid), true, false);
            c.LineTo(new Point(cx + nw / 2, yEnd), true, false);
            c.LineTo(new Point(cx - nw / 2, yEnd), true, false);
            c.LineTo(new Point(cx - nw / 2, yMid), true, false);
            c.BezierTo(new Point(cx - nw / 2, yMid * .5), new Point(cx - aw / 2 + k, 0), new Point(cx - aw / 2, 0), true, false);
        }
        g.Freeze(); Neck.Data = g;
    }

    // ---------- Contenu ----------
    public void SetMedia(MediaInfo i)
    {
        bool newTrack = _info == null || _info.Title != i.Title || _info.Artist != i.Artist;
        _info = i; string t = string.IsNullOrWhiteSpace(i.Title) ? "—" : i.Title;
        MiniTitle.Text = t; FullTitle.Text = t; FullArtist.Text = i.Artist;
        if (!_coverInit || !ReferenceEquals(_coverSrc, i.Cover))
        {
            _coverInit = true; _coverSrc = i.Cover;
            var br = MakeBrush(i.Cover); MiniCover.Background = br; FullCover.Background = br;
            _coverColor = CoverColorOf(i.Cover); UpdateFill();
        }
        if (_srcId != i.SourceId) { _srcId = i.SourceId; UpdateSourceIcon(); }
        PlayIcon.Data = Geometry.Parse(i.Playing ? Pause : Play);
        UpdateProgress();
        if (newTrack)
        {
            if (_mode != Mode.Hidden) RestartMarquee();
            Announce(t, i.Artist);
        }
    }

    static Brush MakeBrush(byte[]? d)
    {
        if (d == null || d.Length == 0) return Placeholder;
        try
        {
            var bi = new BitmapImage(); using var ms = new MemoryStream(d);
            bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 96; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
            var b = new ImageBrush(bi) { Stretch = Stretch.UniformToFill }; b.Freeze(); return b;
        }
        catch { return Placeholder; }
    }

    static Color? CoverColorOf(byte[]? d)
    {
        if (d == null || d.Length == 0) return null;
        try
        {
            var bi = new BitmapImage(); using var ms = new MemoryStream(d);
            bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 24; bi.StreamSource = ms; bi.EndInit();
            var fc = new FormatConvertedBitmap(bi, PixelFormats.Bgra32, null, 0);
            int w = fc.PixelWidth, h = fc.PixelHeight; var px = new byte[w * h * 4];
            fc.CopyPixels(px, w * 4, 0);
            if (CoverColor.Dominant(px, w, h, out byte r, out byte g, out byte b)) return Color.FromRgb(r, g, b);
            return null;
        }
        catch { return null; }
    }

    /// Annonce le titre aux lecteurs d'écran (Narrateur) quand il change.
    void Announce(string title, string artist)
    {
        try
        {
            var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(FullTitle)
                       ?? System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(FullTitle);
            string text = string.IsNullOrWhiteSpace(artist) ? title : title + " – " + artist;
            peer?.RaiseNotificationEvent(System.Windows.Automation.Peers.AutomationNotificationKind.ActionCompleted,
                System.Windows.Automation.Peers.AutomationNotificationProcessing.MostRecent, text, "island-track");
        }
        catch { }
    }

    void UpdateProgress()
    {
        if (_info == null || _info.Duration.TotalSeconds < 1) { Fill.Width = 0; return; }
        var pos = _info.Position + (_info.Playing ? DateTimeOffset.Now - _info.Stamp : TimeSpan.Zero);
        Fill.Width = Math.Clamp(pos.TotalSeconds / _info.Duration.TotalSeconds, 0, 1) * 242;
    }

    // ---------- Entrées ----------
    void PillClick(object s, MouseButtonEventArgs e)
    {
        if (e.Handled || _mode == Mode.Hidden) return;
        var next = _mode == Mode.Mini ? Mode.Full : Mode.Mini;
        _auto.Stop(); SetMode(next); ScheduleHide(true);
    }
    void OnPrev(object s, MouseButtonEventArgs e) { e.Handled = true; if (Media != null) _ = Media.Previous(); }
    void OnPlay(object s, MouseButtonEventArgs e) { e.Handled = true; if (Media != null) _ = Media.Toggle(); }
    void OnNext(object s, MouseButtonEventArgs e) { e.Handled = true; if (Media != null) _ = Media.Next(); }

    /// Clic sur la barre de progression : on se place à cet endroit du titre.
    void OnSeek(object s, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var i = _info;
        if (i == null || Media == null || i.Duration.TotalSeconds < 1) return;
        double r = Math.Clamp(e.GetPosition((IInputElement)s).X / 242.0, 0, 1);
        var target = TimeSpan.FromSeconds(i.Duration.TotalSeconds * r);
        _info = i with { Position = target, Stamp = DateTimeOffset.Now };
        UpdateProgress();
        _ = Media.Seek(target);
        _auto.Stop(); ScheduleHide(true);
    }

    /// Molette sur la pilule : volume du système (le volet de volume de Windows s'affiche comme avec le clavier).
    void PillWheel(object s, MouseWheelEventArgs e)
    {
        if (!_cfg.WheelVolume || _mode == Mode.Hidden) return;
        e.Handled = true;
        int steps = Math.Max(1, Math.Abs(e.Delta) / 120) * 2;                        // une touche = 2 %
        byte vk = e.Delta > 0 ? (byte)0xAF : (byte)0xAE;                              // VK_VOLUME_UP / VK_VOLUME_DOWN
        for (int i = 0; i < steps; i++)
        {
            Native.keybd_event(vk, 0, 0, UIntPtr.Zero);
            Native.keybd_event(vk, 0, 2, UIntPtr.Zero);                               // KEYEVENTF_KEYUP
        }
        _auto.Stop(); ScheduleHide(true);
    }
}
