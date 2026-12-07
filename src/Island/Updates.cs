using System;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace Island;

public enum UpdateState { NotInstalled, UpToDate, Available, Error }

public sealed record UpdateCheck(UpdateState State, string? Version = null);

public static class Updates
{
    // Les versions publiées par le workflow « release » sont lues sur ce dépôt.
    const string Repo = "https://github.com/fkmode/Island";

    static UpdateManager? _mgr;
    static UpdateInfo? _info;

    /// Cherche une version plus récente. Ne télécharge rien : voir ApplyAsync.
    public static async Task<UpdateCheck> CheckAsync(bool prerelease)
    {
        try
        {
            var mgr = new UpdateManager(new GithubSource(Repo, null, prerelease));
            if (!mgr.IsInstalled) return new UpdateCheck(UpdateState.NotInstalled);   // lancé depuis Visual Studio / dotnet run
            var info = await mgr.CheckForUpdatesAsync();
            if (info == null) return new UpdateCheck(UpdateState.UpToDate);
            _mgr = mgr; _info = info;
            return new UpdateCheck(UpdateState.Available, info.TargetFullRelease.Version.ToString());
        }
        catch (Exception ex)
        {
            Log.Write("Recherche de mise à jour : " + ex.Message);
            return new UpdateCheck(UpdateState.Error);
        }
    }

    /// Télécharge la version trouvée par CheckAsync puis relance Island.
    public static async Task ApplyAsync()
    {
        var mgr = _mgr; var info = _info;
        if (mgr == null || info == null) return;
        try
        {
            await mgr.DownloadUpdatesAsync(info);
            mgr.ApplyUpdatesAndRestart(info);
        }
        catch (Exception ex) { Log.Write("Installation de la mise à jour : " + ex.Message); }
    }
}
