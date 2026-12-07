using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Island;

/// Position fournie "à l'instant Stamp" (déjà recalée). Pas de lecture en boucle : Windows prévient par événements.
public sealed record MediaInfo(string Title, string Artist, bool Playing, TimeSpan Position, TimeSpan Duration, DateTimeOffset Stamp, byte[]? Cover, string SourceId = "");

public sealed class MediaService
{
    readonly object _gate = new();
    GlobalSystemMediaTransportControlsSessionManager? _mgr;
    GlobalSystemMediaTransportControlsSession? _s;
    string _lastKey = "";
    public MediaInfo? Current { get; private set; }
    public event Action<MediaInfo, bool>? Updated;      // bool = nouveau titre

    /// Dit si une application (AppUserModelId) a le droit d'alimenter la pilule. Nul = toutes.
    public Func<string, bool>? IsEnabled { get; set; }

    /// Application à privilégier quand plusieurs jouent en même temps (vide = automatique).
    public Func<string>? Preferred { get; set; }

    public async Task StartAsync()
    {
        _mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        _mgr.CurrentSessionChanged += (_, _) => Attach();
        _mgr.SessionsChanged += (_, _) => Attach();
        Attach();
    }

    /// À rappeler quand la liste des applications autorisées change.
    public void Reselect() => Attach();

    /// Applications qui exposent actuellement une session multimédia, avec leur état.
    public List<(string Id, string State)> ActiveSources()
    {
        var r = new List<(string Id, string State)>();
        try
        {
            if (_mgr == null) return r;
            foreach (var s in _mgr.GetSessions())
            {
                var st = s.GetPlaybackInfo().PlaybackStatus;
                string text = st == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing ? Loc.T("Lecture en cours")
                            : st == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused ? Loc.T("En pause") : Loc.T("Inactif");
                r.Add((s.SourceAppUserModelId, text));
            }
        }
        catch (Exception ex) { Log.Write("Liste des sources multimédias : " + ex.Message); }
        return r;
    }

    bool Allowed(GlobalSystemMediaTransportControlsSession s) => IsEnabled?.Invoke(s.SourceAppUserModelId) ?? true;

    /// Session courante de Windows si elle est autorisée, sinon la première autorisée (de préférence en lecture).
    GlobalSystemMediaTransportControlsSession? Pick()
    {
        var m = _mgr; if (m == null) return null;
        try
        {
            string pref = Preferred?.Invoke() ?? "";
            if (pref.Length > 0)
                foreach (var s in m.GetSessions())
                    if (s.SourceAppUserModelId == pref && Allowed(s)
                        && s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing) return s;
            var cur = m.GetCurrentSession();
            if (cur != null && Allowed(cur)) return cur;
            GlobalSystemMediaTransportControlsSession? first = null;
            foreach (var s in m.GetSessions())
            {
                if (!Allowed(s)) continue;
                if (s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing) return s;
                first ??= s;
            }
            return first;
        }
        catch (Exception ex) { Log.Write("Choix de la session multimédia : " + ex.Message); return null; }
    }

    void Attach()
    {
        lock (_gate)
        {
            if (_s != null) { _s.MediaPropertiesChanged -= OnProps; _s.PlaybackInfoChanged -= OnState; _s.TimelinePropertiesChanged -= OnState; }
            _s = Pick();
            if (_s == null) { Current = null; return; }
            _s.MediaPropertiesChanged += OnProps; _s.PlaybackInfoChanged += OnState; _s.TimelinePropertiesChanged += OnState;
        }
        _ = Refresh(true);
    }

    void OnProps(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs a) => _ = Refresh(true);
    void OnState(GlobalSystemMediaTransportControlsSession s, object a) => _ = Refresh(false);

    async Task Refresh(bool props)
    {
        var s = _s; if (s == null) return;
        try
        {
            var pb = s.GetPlaybackInfo(); var tl = s.GetTimelineProperties();
            string title = Current?.Title ?? "", artist = Current?.Artist ?? ""; byte[]? cover = Current?.Cover;
            if (props)
            {
                var mp = await s.TryGetMediaPropertiesAsync();
                title = mp.Title ?? ""; artist = mp.Artist ?? ""; cover = await ReadCover(mp.Thumbnail) ?? cover;
            }
            bool playing = pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var pos = tl.Position;
            if (playing && tl.LastUpdatedTime.Year > 2000) pos += DateTimeOffset.Now - tl.LastUpdatedTime;
            var dur = tl.EndTime - tl.StartTime;
            var info = new MediaInfo(title, artist, playing, pos, dur, DateTimeOffset.Now, cover, s.SourceAppUserModelId);
            string key = title + "|" + artist;
            bool changed = props && title.Length > 0 && key != _lastKey;
            if (changed) _lastKey = key;
            Current = info; Updated?.Invoke(info, changed);
        }
        catch (Exception ex) { Log.Write("Lecture des infos multimédias : " + ex.Message); }
    }

    static async Task<byte[]?> ReadCover(IRandomAccessStreamReference? r)
    {
        if (r == null) return null;
        try { using var rs = await r.OpenReadAsync(); using var ms = new MemoryStream(); await rs.AsStreamForRead().CopyToAsync(ms); return ms.ToArray(); }
        catch { return null; }
    }

    public async Task Toggle() { if (_s != null) await _s.TryTogglePlayPauseAsync(); }
    /// Se place à cette position dans le titre (relative au début de la timeline).
    public async Task Seek(TimeSpan position)
    {
        var s = _s; if (s == null) return;
        try { await s.TryChangePlaybackPositionAsync(position.Ticks); }
        catch (Exception ex) { Log.Write("Déplacement dans le titre : " + ex.Message); }
    }

    public async Task Next() { if (_s != null) await _s.TrySkipNextAsync(); }
    public async Task Previous() { if (_s != null) await _s.TrySkipPreviousAsync(); }
}
