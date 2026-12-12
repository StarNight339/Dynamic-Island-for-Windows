using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Core;
using DynamicIsland.Core.Settings;
using DynamicIsland.Views;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using GsmtcManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using GsmtcSession = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace DynamicIsland.Providers;

/// <summary>
/// Now-playing info from the system media transport controls (Spotify, browsers, Media Player, ...).
/// Shown while playing; after pausing it lingers for a while at low priority so it can be resumed.
/// </summary>
public sealed class MediaProvider
{
    private const string Id = "media";

    private readonly ActivityManager _activities;
    private readonly Dispatcher _dispatcher;
    private readonly SettingsStore _settings;
    private readonly MediaView _view = new();
    private readonly Activity _activity;

    private GsmtcManager? _manager;
    private GsmtcSession? _session;
    private bool _lastPlaying;
    private string? _artKey;
    private ImageSource? _art;
    private readonly LyricsClient _lyricsClient;
    private string? _lyricsKey;
    private CancellationTokenSource? _lyricsCts;

    private readonly TypedEventHandler<GsmtcSession, MediaPropertiesChangedEventArgs> _onProps;
    private readonly TypedEventHandler<GsmtcSession, PlaybackInfoChangedEventArgs> _onPlayback;
    private readonly TypedEventHandler<GsmtcSession, TimelinePropertiesChangedEventArgs> _onTimeline;

    public MediaProvider(ActivityManager activities, Dispatcher dispatcher, SettingsStore settings)
    {
        _activities = activities;
        _dispatcher = dispatcher;
        _settings = settings;
        _activity = new Activity { Id = Id, View = _view, Priority = Priority.Media };
        _lyricsClient = new LyricsClient(Path.Combine(Path.GetDirectoryName(settings.FilePath)!, "lyrics"));

        _onProps = (_, _) => QueueRefresh();
        _onPlayback = (_, _) => QueueRefresh();
        _onTimeline = (_, _) => QueueRefresh();

        _view.PlayPauseRequested += () => Try(s => s.TryTogglePlayPauseAsync());
        _view.NextRequested += () => Try(s => s.TrySkipNextAsync());
        _view.PreviousRequested += () => Try(s => s.TrySkipPreviousAsync());

        settings.Changed += id =>
        {
            if (id != MediaSettings.SectionId) return;
            _lyricsKey = null; // look again: lyrics may have been switched on or off
            if (settings.Get<MediaSettings>().Enabled) _ = RefreshAsync();
            else Hide();
        };
    }

    private void Hide()
    {
        _lastPlaying = false;
        _activities.Remove(Id);
    }

    public async Task StartAsync()
    {
        _manager = await GsmtcManager.RequestAsync();
        _manager.CurrentSessionChanged += (_, _) => _dispatcher.InvokeAsync(AttachCurrentSession);
        AttachCurrentSession();
    }

    private void AttachCurrentSession()
    {
        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= _onProps;
            _session.PlaybackInfoChanged -= _onPlayback;
            _session.TimelinePropertiesChanged -= _onTimeline;
        }

        _session = _manager?.GetCurrentSession();
        if (_session is null)
        {
            Hide();
            return;
        }

        _session.MediaPropertiesChanged += _onProps;
        _session.PlaybackInfoChanged += _onPlayback;
        _session.TimelinePropertiesChanged += _onTimeline;
        _ = RefreshAsync();
    }

    private void QueueRefresh() => _dispatcher.InvokeAsync(() => _ = RefreshAsync());

    private async Task RefreshAsync()
    {
        var session = _session;
        if (session is null || !_settings.Get<MediaSettings>().Enabled) return;

        try
        {
            var props = await session.TryGetMediaPropertiesAsync();
            var playing = session.GetPlaybackInfo()?.PlaybackStatus ==
                          GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var timeline = session.GetTimelineProperties();

            // Players often publish the title first and the thumbnail a moment later; include whether there is one
            // so that second update still loads the cover.
            var key = $"{props.Title}\n{props.Artist}\n{props.Thumbnail is not null}";
            if (key != _artKey)
            {
                _artKey = key;
                _art = null; // don't show the previous track's cover while this one loads
                var art = await LoadArtAsync(props.Thumbnail);
                // Refreshes overlap (every playback/timeline event queues one). If the track changed again while
                // this cover was loading, a newer refresh owns _art now; writing ours would pin the wrong cover.
                if (key == _artKey) _art = art;
            }
            if (!ReferenceEquals(session, _session)) return; // session changed while awaiting
            if (key != _artKey) return; // a newer track arrived while awaiting; its refresh will update the view
            if (!_settings.Get<MediaSettings>().Enabled) return; // switched off while awaiting

            _view.Update(props.Title, props.Artist, _art, playing);
            if (timeline is not null)
            {
                _view.UpdateTimeline(timeline.Position - timeline.StartTime,
                    timeline.EndTime - timeline.StartTime, timeline.LastUpdatedTime.UtcDateTime);
            }
            UpdateLyrics(props.Title, props.Artist, timeline is null ? TimeSpan.Zero : timeline.EndTime - timeline.StartTime);

            var shown = _activities.Contains(Id);
            if (playing && (!shown || !_lastPlaying))
            {
                _activity.Priority = Priority.Media;
                _activities.Post(_activity);
            }
            else if (!playing && shown && _lastPlaying)
            {
                _activity.Priority = Priority.MediaPaused;
                _activities.Post(_activity, TimeSpan.FromSeconds(_settings.Get<MediaSettings>().PausedLingerSeconds));
            }
            _lastPlaying = playing;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            // Session went away mid-query; the next CurrentSessionChanged will sort it out.
        }
    }

    /// <summary>Looks up the song's lyrics once per track (in the background) and hands them to the view.</summary>
    private void UpdateLyrics(string title, string artist, TimeSpan duration)
    {
        var wanted = _settings.Get<MediaSettings>().Lyrics;
        var key = wanted ? $"{title}\n{artist}" : "";
        if (key == _lyricsKey) return;
        _lyricsKey = key;

        _lyricsCts?.Cancel();
        _lyricsCts = null;
        _view.SetLyrics(null);
        if (!wanted || string.IsNullOrWhiteSpace(title)) return;

        var cts = _lyricsCts = new CancellationTokenSource();
        _ = FetchLyricsAsync(title, artist, duration, key, cts.Token);
    }

    private async Task FetchLyricsAsync(string title, string artist, TimeSpan duration, string key, CancellationToken ct)
    {
        try
        {
            var lyrics = await _lyricsClient.GetAsync(title, artist, duration, ct);
            if (ct.IsCancellationRequested || key != _lyricsKey) return; // the track changed meanwhile
            _view.SetLyrics(lyrics);
        }
        catch (OperationCanceledException) { }
    }

    private static async Task<ImageSource?> LoadArtAsync(IRandomAccessStreamReference? thumbnail)
    {
        if (thumbnail is null) return null;
        try
        {
            using var ras = await thumbnail.OpenReadAsync();
            using var source = ras.AsStreamForRead();
            var buffer = new MemoryStream();
            await source.CopyToAsync(buffer);
            buffer.Position = 0;

            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 128;
            bmp.StreamSource = buffer;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch (Exception)
        {
            return null; // Some players hand out thumbnails that cannot be decoded; just show no art.
        }
    }

    private async void Try(Func<GsmtcSession, IAsyncOperation<bool>> action)
    {
        if (_session is null) return;
        try { await action(_session); }
        catch (System.Runtime.InteropServices.COMException) { }
    }
}
