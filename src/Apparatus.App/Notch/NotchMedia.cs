using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Media.Control;
using Apparatus.Core;
using Windows.Storage.Streams;

namespace Apparatus.App;

/// <summary>What the system says is playing right now.</summary>
public sealed record MediaSnapshot(string Title, string Artist, bool Playing, TimeSpan Position, TimeSpan Duration, string Album = "");

/// <summary>
/// Reads and drives the media session Windows shows in its own volume flyout (Spotify, browsers, players). The session manager is
/// only requested the first time the notch opens, and nothing is read while it is closed.
/// </summary>
public sealed class NotchMedia
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private bool _requested;
    private string _thumbKey = "";

    private IRandomAccessStreamReference? _reference;
    private readonly Dictionary<int, BitmapImage?> _backdrops = new();

    /// <summary>
    /// The cover decoded at a few pixels wide: stretched over the whole card it is a soft blur, which takes no effect library (the usual
    /// ones are a package of their own) and costs next to nothing. Kept per width until the track changes.
    /// </summary>
    public async Task<BitmapImage?> BackdropAsync(int width)
    {
        if (_reference is null) return null;
        if (_backdrops.TryGetValue(width, out var kept)) return kept;
        var reference = _reference;
        var image = await LoadThumbnailAsync(reference, width);
        // The track may have changed while it loaded: that picture belongs to the one before.
        if (!ReferenceEquals(reference, _reference)) return null;
        _backdrops[width] = image;
        return image;
    }

    /// <summary>The current media, or null when nothing is playing or the system has no session.</summary>
    public async Task<MediaSnapshot?> ReadAsync()
    {
        try
        {
            if (!_requested)
            {
                _requested = true;
                _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            }
            var session = _manager?.GetCurrentSession();
            if (session is null) { _reference = null; _backdrops.Clear(); _thumbKey = ""; return null; }

            var props = await session.TryGetMediaPropertiesAsync();
            var info = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();
            bool playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            // The position only moves when the session reports it; while playing it is advanced by the time since the report.
            var position = timeline.Position;
            if (playing && timeline.LastUpdatedTime.Year > 2000) position += DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
            var duration = timeline.EndTime - timeline.StartTime;
            if (duration > TimeSpan.Zero && position > duration) position = duration;

            string key = props.Title + "\n" + props.Artist;
            if (key != _thumbKey)
            {
                _thumbKey = key;
                _reference = props.Thumbnail;
                _backdrops.Clear();
            }
            return new MediaSnapshot(props.Title ?? "", props.Artist ?? "", playing, position < TimeSpan.Zero ? TimeSpan.Zero : position, duration < TimeSpan.Zero ? TimeSpan.Zero : duration, props.AlbumTitle ?? "");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Notch: reading the media session failed: {ex.Message}");
            return null;
        }
    }

    public Task ToggleAsync() => Send(s => s.TryTogglePlayPauseAsync());

    public Task NextAsync() => Send(s => s.TrySkipNextAsync());

    public Task PreviousAsync() => Send(s => s.TrySkipPreviousAsync());

    private async Task Send(Func<GlobalSystemMediaTransportControlsSession, Windows.Foundation.IAsyncOperation<bool>> command)
    {
        try
        {
            if (_manager?.GetCurrentSession() is { } session) await command(session);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Notch: a media command failed: {ex.Message}");
        }
    }

    private static async Task<BitmapImage?> LoadThumbnailAsync(IRandomAccessStreamReference? reference, int pixels)
    {
        if (reference is null) return null;
        try
        {
            using var stream = await reference.OpenReadAsync();
            var image = new BitmapImage { DecodePixelWidth = pixels };
            await image.SetSourceAsync(stream);
            return image;
        }
        catch (Exception ex)
        {
            AppLog.Info($"Notch: no cover: {ex.Message}");
            return null;
        }
    }
}
