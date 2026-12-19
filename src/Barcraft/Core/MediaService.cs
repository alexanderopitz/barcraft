using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Media.Control;

namespace Barcraft.Core;

/// <summary>What is playing right now (Spotify, browsers, …) through the Windows media controls.</summary>
public sealed class MediaService
{
    readonly DispatcherQueue dispatcher;
    GlobalSystemMediaTransportControlsSessionManager? manager;
    GlobalSystemMediaTransportControlsSession? session;

    public bool HasSession => session != null && !string.IsNullOrEmpty(Title);
    public string Title { get; private set; } = "";
    public string Artist { get; private set; } = "";
    public bool IsPlaying { get; private set; }
    public ImageSource? Cover { get; private set; }
    public string? SourceAppId => session?.SourceAppUserModelId;
    public event Action? Changed;

    public MediaService(DispatcherQueue dispatcher) => this.dispatcher = dispatcher;

    public async void Start()
    {
        try
        {
            manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            manager.CurrentSessionChanged += (_, _) => dispatcher.TryEnqueue(Attach);
            Attach();
        }
        catch { /* no media support on this system */ }
    }

    void Attach()
    {
        if (session != null)
        {
            session.MediaPropertiesChanged -= OnProps;
            session.PlaybackInfoChanged -= OnPlayback;
        }
        session = manager?.GetCurrentSession();
        if (session != null)
        {
            session.MediaPropertiesChanged += OnProps;
            session.PlaybackInfoChanged += OnPlayback;
        }
        _ = ReadAsync();
    }

    void OnProps(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) => dispatcher.TryEnqueue(() => _ = ReadAsync());
    void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) => dispatcher.TryEnqueue(ReadPlayback);

    async Task ReadAsync()
    {
        var s = session;
        if (s == null)
        {
            Title = Artist = "";
            Cover = null;
            IsPlaying = false;
            Changed?.Invoke();
            return;
        }
        try
        {
            var props = await s.TryGetMediaPropertiesAsync();
            if (s != session) return;
            Title = props?.Title ?? "";
            Artist = props?.Artist ?? "";
            Cover = null;
            if (props?.Thumbnail != null)
            {
                using var stream = await props.Thumbnail.OpenReadAsync();
                var bmp = new BitmapImage();
                await bmp.SetSourceAsync(stream);
                if (s == session) Cover = bmp;
            }
        }
        catch { }
        ReadPlayback();
    }

    void ReadPlayback()
    {
        try { IsPlaying = session?.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
        catch { IsPlaying = false; }
        Changed?.Invoke();
    }

    public async void PlayPause() { try { if (session != null) await session.TryTogglePlayPauseAsync(); } catch { } }
    public async void Next() { try { if (session != null) await session.TrySkipNextAsync(); } catch { } }
    public async void Previous() { try { if (session != null) await session.TrySkipPreviousAsync(); } catch { } }
}
