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
        if (!first) return;
        new App().Run();
    }
}
