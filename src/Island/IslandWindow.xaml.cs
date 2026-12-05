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
    const double WinW = 380, WinH = 190;
    // Modes de ressort [raideur, amortissement] : 0 = floraison (rebond), 1 = chute douce, 2 = serré
    static readonly double[][] M = { new[] { 220.0, 17 }, new[] { 90.0, 12 }, new[] { 200.0, 26 } };
    const string Pause = "M6,4 H10 V20 H6 Z M14,4 H18 V20 H14 Z", Play = "M7,4.5 V19.5 L20,12 Z";

    sealed class Sp
    {
        public double X, V, T, K = 220, C = 17;
        public void Snap(double v) { X = T = v; V = 0; }
        public void To(double t, int m, double bounce) { T = t; K = M[m][0]; C = M[m][1] * (m == 2 ? 1 : 1 / Math.Sqrt(bounce)); }
    }

    readonly Settings _cfg;
    readonly Sp _w = new(), _h = new(), _p = new(), _a = new();   // largeur, hauteur, position haute, largeur de la bosse au bord
    readonly Sp[] _all;
    readonly DispatcherTimer _auto = new(), _prog = new() { Interval = TimeSpan.FromMilliseconds(500) };
    readonly IntPtr _hwnd;
    Mode _mode = Mode.Hidden; int _gen; bool _running; long _t; MediaInfo? _info; byte[]? _coverSrc;
    double _gap => _cfg.TopOffset;
    public MediaService? Media { get; set; }
    public bool IsShown => _mode != Mode.Hidden;

    public IslandWindow(Settings cfg)
    {
        _cfg = cfg; InitializeComponent(); _all = new[] { _w, _h, _p, _a };
        _w.Snap(64); _h.Snap(22); _p.Snap(-40); _a.Snap(0);
        Pill.RenderTransform = new ScaleTransform(1, 1);
        Root.RenderTransform = new ScaleTransform(cfg.Size, cfg.Size);
        PlayIcon.Data = Geometry.Parse(Play);
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        long ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
        Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE));
        _auto.Tick += (_, _) => { if (Pill.IsMouseOver) return; _auto.Stop(); Dismiss(); };
        _prog.Tick += (_, _) => UpdateProgress();
        Draw();
    }

    static (double w, double h) Dim(Mode m) => m == Mode.Full ? (270, 126) : (200, 34);
    Task Wait(int ms) => Task.Delay((int)(ms / _cfg.Speed));

    // ---------- Apparition / disparition ----------
    public async void Reveal(Mode m, System.Drawing.Rectangle screen, bool hover)
    {
        int g = ++_gen; double b = _cfg.Bounce; _auto.Stop();
        if (_mode != Mode.Hidden) { SetMode(m); ScheduleHide(hover); return; }
        _mode = m; ApplyContent(m);
        PlaceOn(screen);
        FadeContent(0, 0);
        var (tw, th) = Dim(m);
        _w.Snap(54); _h.Snap(16); _p.Snap(-30); _a.Snap(0); Draw();
        if (_cfg.DropEffect)
        {
            _a.To(Math.Max(80, tw * .7), 2, b); _w.To(54, 2, b); _h.To(16, 2, b); _p.To(-3, 2, b); Run();      // bosse qui sort du bord
            await Wait(170); if (g != _gen) return;
            _w.To(Math.Max(40, tw * .3), 1, b); _h.To(th + 10, 1, b); _p.To(_gap + 6, 1, b); Run();            // goutte qui tombe
            await Wait(250); if (g != _gen) return;
            _a.To(0, 2, b); Run();                                                                             // le fil casse
            await Wait(220); if (g != _gen) return;
        }
        _w.To(tw, 0, b); _h.To(th, 0, b); _p.To(_gap, 1, b); Run();                                            // la goutte s'élargit en pilule
        await Wait(_cfg.DropEffect ? 120 : 300); if (g != _gen) return;
        FadeContent(1, 180);
        ScheduleHide(hover);
    }

    public async void Dismiss()
    {
        if (_mode == Mode.Hidden) return;
        int g = ++_gen; double b = _cfg.Bounce; _auto.Stop(); _prog.Stop();
        FadeContent(0, 120);
        var (tw, th) = Dim(_mode);
        if (_cfg.DropEffect)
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
        Hide(); _mode = Mode.Hidden;
    }

    void SetMode(Mode m)
    {
        _mode = m; ApplyContent(m); var (tw, th) = Dim(m); double b = _cfg.Bounce;
        _w.To(tw, 0, b); _h.To(th, 0, b); _p.To(_gap, 1, b); _a.To(0, 2, b); Run();
        FadeContent(0, 0); FadeContent(1, 200);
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

    void FadeContent(double to, int ms) => Content.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)));

    void PlaceOn(System.Drawing.Rectangle b)
    {
        var hm = Native.MonitorFromPoint(new Native.POINT { X = b.Left + b.Width / 2, Y = b.Top + 1 }, 2);
        uint dpi = 96; try { Native.GetDpiForMonitor(hm, 0, out dpi, out _); } catch { }
        double sc = dpi / 96.0; int w = (int)(WinW * sc), h = (int)(WinH * sc);
        if (!IsVisible) Show();
        Native.SetWindowPos(_hwnd, new IntPtr(-1), b.Left + (b.Width - w) / 2, b.Top, w, h, 0x0010 | 0x0040);   // NOACTIVATE | SHOWWINDOW
    }

    // ---------- Ressorts ----------
    void Run() { if (_running) return; _running = true; _t = Stopwatch.GetTimestamp(); CompositionTarget.Rendering += Tick; }

    void Tick(object? s, EventArgs e)
    {
        long now = Stopwatch.GetTimestamp();
        double dt = Math.Min((now - _t) / (double)Stopwatch.Frequency, .033) * _cfg.Speed; _t = now;
        bool moving = false; int n = Math.Max(1, (int)Math.Ceiling(dt / .004)); double h = dt / n;
        foreach (var sp in _all)
        {
            for (int i = 0; i < n; i++) { sp.V += ((sp.T - sp.X) * sp.K - sp.V * sp.C) * h; sp.X += sp.V * h; }
            if (Math.Abs(sp.T - sp.X) > .05 || Math.Abs(sp.V) > .05) moving = true; else { sp.X = sp.T; sp.V = 0; }
        }
        Draw();
        if (!moving) { CompositionTarget.Rendering -= Tick; _running = false; }       // zéro CPU quand rien ne bouge
    }

    void Draw()
    {
        double w = Math.Max(_w.X, 4), h = Math.Max(_h.X, 4);
        Pill.Width = w; Pill.Height = h; Pill.CornerRadius = new CornerRadius(Math.Min(h / 2, 26));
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
        _info = i; string t = string.IsNullOrWhiteSpace(i.Title) ? "—" : i.Title;
        MiniTitle.Text = t; FullTitle.Text = t; FullArtist.Text = i.Artist;
        if (!ReferenceEquals(_coverSrc, i.Cover)) { _coverSrc = i.Cover; var br = MakeBrush(i.Cover); MiniCover.Background = br; FullCover.Background = br; }
        PlayIcon.Data = Geometry.Parse(i.Playing ? Pause : Play);
        UpdateProgress();
    }

    static Brush MakeBrush(byte[]? d)
    {
        var fallback = new SolidColorBrush(Color.FromRgb(58, 58, 58));
        if (d == null || d.Length == 0) return fallback;
        try
        {
            var bi = new BitmapImage(); using var ms = new MemoryStream(d);
            bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 96; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
            var b = new ImageBrush(bi) { Stretch = Stretch.UniformToFill }; b.Freeze(); return b;
        }
        catch { return fallback; }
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
}
