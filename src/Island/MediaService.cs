using System;
using System.IO;
using System.Threading.Tasks;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Island;

/// Position fournie "à l'instant Stamp" (déjà recalée). Pas de lecture en boucle : Windows prévient par événements.
public sealed record MediaInfo(string Title, string Artist, bool Playing, TimeSpan Position, TimeSpan Duration, DateTimeOffset Stamp, byte[]? Cover);

public sealed class MediaService
{
    GlobalSystemMediaTransportControlsSessionManager? _mgr;
    GlobalSystemMediaTransportControlsSession? _s;
    string _lastKey = "";
    public MediaInfo? Current { get; private set; }
    public event Action<MediaInfo, bool>? Updated;      // bool = nouveau titre

    public async Task StartAsync()
    {
        _mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        _mgr.CurrentSessionChanged += (_, _) => Attach();
        Attach();
    }

    void Attach()
    {
        if (_s != null) { _s.MediaPropertiesChanged -= OnProps; _s.PlaybackInfoChanged -= OnState; _s.TimelinePropertiesChanged -= OnState; }
        _s = _mgr?.GetCurrentSession();
        if (_s == null) { Current = null; return; }
        _s.MediaPropertiesChanged += OnProps; _s.PlaybackInfoChanged += OnState; _s.TimelinePropertiesChanged += OnState;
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
            var info = new MediaInfo(title, artist, playing, pos, dur, DateTimeOffset.Now, cover);
            string key = title + "|" + artist;
            bool changed = props && title.Length > 0 && key != _lastKey;
            if (changed) _lastKey = key;
            Current = info; Updated?.Invoke(info, changed);
        }
        catch { }
    }

    static async Task<byte[]?> ReadCover(IRandomAccessStreamReference? r)
    {
        if (r == null) return null;
        try { using var rs = await r.OpenReadAsync(); using var ms = new MemoryStream(); await rs.AsStreamForRead().CopyToAsync(ms); return ms.ToArray(); }
        catch { return null; }
    }

    public async Task Toggle() { if (_s != null) await _s.TryTogglePlayPauseAsync(); }
    public async Task Next() { if (_s != null) await _s.TrySkipNextAsync(); }
    public async Task Previous() { if (_s != null) await _s.TrySkipPreviousAsync(); }
}
