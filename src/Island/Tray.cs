using System;
using System.Drawing;
using System.Windows.Forms;

namespace Island;

public sealed class Tray : IDisposable
{
    readonly NotifyIcon _n;
    readonly ToolStripMenuItem _set, _tog, _start, _upd, _quit;
    bool _sync;

    public Tray(Action toggle, Action openSettings, Action checkUpdates, Action quit)
    {
        var menu = new ContextMenuStrip();
        _set = new ToolStripMenuItem { Font = new Font(SystemFonts.MenuFont ?? SystemFonts.DefaultFont, FontStyle.Bold) };
        _set.Click += (_, _) => openSettings();
        _tog = new ToolStripMenuItem(); _tog.Click += (_, _) => toggle();
        var st = _start = new ToolStripMenuItem { Checked = Startup.Get(), CheckOnClick = true };
        st.CheckedChanged += (_, _) => { if (!_sync) Startup.Set(st.Checked); };
        _upd = new ToolStripMenuItem(); _upd.Click += (_, _) => checkUpdates();
        _quit = new ToolStripMenuItem(); _quit.Click += (_, _) => quit();
        menu.Items.Add(_set); menu.Items.Add(_tog); menu.Items.Add(st); menu.Items.Add(_upd);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_quit);
        Relabel();
        // La case reflète l'état réel du registre (il peut avoir changé depuis la fenêtre de réglages).
        menu.Opening += (_, _) => { _sync = true; st.Checked = Startup.Get(); _sync = false; };
        _n = new NotifyIcon { Icon = MakeIcon(), Text = "Island", ContextMenuStrip = menu, Visible = true };
        _n.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) toggle(); };
    }

    /// Textes du menu dans la langue choisie (à rappeler quand la langue change).
    public void Relabel()
    {
        _set.Text = Loc.T("Réglages…");
        _tog.Text = Loc.T("Afficher ou masquer la pilule");
        _start.Text = Loc.T("Lancer avec Windows");
        _upd.Text = Loc.T("Rechercher une mise à jour");
        _quit.Text = Loc.T("Quitter");
    }

    public void Balloon(string title, string text) => _n.ShowBalloonTip(4000, title, text, ToolTipIcon.Info);

    static Icon MakeIcon()
    {
        try
        {
            // L'icône de l'application (Assets\Island.ico, embarquée dans l'exécutable), à la bonne taille pour la zone de notification.
            using var res = typeof(Tray).Assembly.GetManifestResourceStream("Island.ico");
            if (res != null) return new Icon(res, SystemInformation.SmallIconSize);
        }
        catch { }
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var b = new SolidBrush(Color.FromArgb(235, 235, 235));
            g.FillEllipse(b, 2, 11, 12, 10); g.FillEllipse(b, 18, 11, 12, 10); g.FillRectangle(b, 8, 11, 16, 10);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    public void Dispose() { _n.Visible = false; _n.Dispose(); }
}

static class Startup
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool Get() { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue("Island") != null; }
    public static void Set(bool on)
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key, true); if (k == null) return;
        if (on) k.SetValue("Island", "\"" + Environment.ProcessPath + "\""); else k.DeleteValue("Island", false);
    }
}
