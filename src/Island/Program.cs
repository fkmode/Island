using System;
using System.Threading;
using Velopack;

namespace Island;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        VelopackApp.Build().Run();                       // doit rester en premier (installation, mises à jour)
        using var mutex = new Mutex(true, "Island.SingleInstance", out bool first);
        if (!first)
        {
            // Island tourne déjà (sans fenêtre) : relancer l'application ouvre ses réglages.
            try { using var ev = EventWaitHandle.OpenExisting("Island.ShowSettings"); ev.Set(); } catch { }
            return;
        }
        new App().Run();
    }
}
