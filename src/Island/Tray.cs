using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Island;

public sealed class Tray : IDisposable
{
    readonly NotifyIcon _n;

    public Tray(Action toggle, Action checkUpdates, Action quit)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Afficher ou masquer la pilule", null, (_, _) => toggle());
        var st = new ToolStripMenuItem("Lancer avec Windows") { Checked = Startup.Get(), CheckOnClick = true };
        st.CheckedChanged += (_, _) => Startup.Set(st.Checked);
        menu.Items.Add(st);
        menu.Items.Add("Ouvrir le fichier de réglages", null, (_, _) => Process.Start(new ProcessStartInfo(Settings.FilePath) { UseShellExecute = true }));
        menu.Items.Add("Rechercher une mise à jour", null, (_, _) => checkUpdates());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quitter", null, (_, _) => quit());
        _n = new NotifyIcon { Icon = MakeIcon(), Text = "Island", ContextMenuStrip = menu, Visible = true };
        _n.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) toggle(); };
    }

    static Icon MakeIcon()
    {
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
