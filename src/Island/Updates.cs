using System;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace Island;

public static class Updates
{
    // TODO : remplacer par l'adresse de TON dépôt GitHub (les versions publiées par le workflow y sont lues).
    const string Repo = "https://github.com/YOUR-USER/island";

    public static async Task CheckAsync()
    {
        try
        {
            var mgr = new UpdateManager(new GithubSource(Repo, null, false));
            if (!mgr.IsInstalled) return;                         // lancé depuis Visual Studio / dotnet run : on ignore
            var info = await mgr.CheckForUpdatesAsync();
            if (info == null) return;
            await mgr.DownloadUpdatesAsync(info);
            mgr.ApplyUpdatesAndRestart(info);
        }
        catch { }
    }
}
