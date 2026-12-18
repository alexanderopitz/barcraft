// Media: title, artist, cover and controls.
// With SMTC (Windows media session, Windows 10 1809 and later): works with Spotify,
// YouTube Music in the browser, VLC etc. – including album covers.
// Without SMTC (if build.bat could not include it): title taken from the window title,
// control via the media keys.
using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Barcraft
{
    class MediaInfo
    {
        public bool Available;
        public string Title = "";
        public string Artist = "";
        public string Source = "";
        public bool Playing;
        public Bitmap Cover;
    }

    class MediaService
    {
        public MediaInfo Info = new MediaInfo();
        public event Action Changed;

        readonly App app;
        readonly Timer timer;
        bool busy;
        string lastSignature = "";
        string lastCoverKey = "";

#if SMTC
        global::Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager manager;
        bool smtcFailed;
        public static readonly bool SmtcCompiled = true;
#else
        public static readonly bool SmtcCompiled = false;
#endif

        public MediaService(App app)
        {
            this.app = app;
            timer = new Timer();
            timer.Interval = 1000;
            timer.Tick += delegate { Poll(); };
        }

        public bool Enabled
        {
            set
            {
                if (value && !timer.Enabled) { timer.Start(); Poll(); }
                else if (!value) timer.Stop();
            }
        }

        async void Poll()
        {
            if (busy) return;
            busy = true;
            MediaInfo next = null;
            try
            {
#if SMTC
                next = await PollSmtc();
#else
                await Task.FromResult(0);
#endif
                if (next == null) next = PollFallback();
            }
            catch { next = PollFallback(); }
            busy = false;
            Publish(next);
        }

        void Publish(MediaInfo next)
        {
            if (next == null) next = new MediaInfo();
            if (next.Cover == null && next.Available && Info.Cover != null && CoverKey(next) == lastCoverKey)
                next.Cover = Info.Cover; // same song, keep the cover

            string sig = next.Available + "|" + next.Title + "|" + next.Artist + "|" + next.Playing + "|" + (next.Cover != null);
            if (Info.Cover != null && Info.Cover != next.Cover) Info.Cover.Dispose();
            Info = next;
            lastCoverKey = CoverKey(next);
            if (sig != lastSignature)
            {
                lastSignature = sig;
                Action h = Changed;
                if (h != null) h();
            }
        }

        static string CoverKey(MediaInfo m) { return m.Source + "|" + m.Title + "|" + m.Artist; }

#if SMTC
        // Await WinRT operations without System.Runtime.WindowsRuntime. Its extensions
        // (GetAwaiter, AsStreamForRead) need the SDK file "Windows.winmd", which is missing
        // without the Windows SDK. The Completed event works with what Windows ships.
        static Task<T> Await<T>(global::Windows.Foundation.IAsyncOperation<T> op)
        {
            TaskCompletionSource<T> tcs = new TaskCompletionSource<T>();
            op.Completed = delegate(global::Windows.Foundation.IAsyncOperation<T> info, global::Windows.Foundation.AsyncStatus status)
            {
                try
                {
                    if (status == global::Windows.Foundation.AsyncStatus.Completed) tcs.TrySetResult(info.GetResults());
                    else if (status == global::Windows.Foundation.AsyncStatus.Error) tcs.TrySetException(info.ErrorCode ?? new Exception("WinRT error"));
                    else tcs.TrySetCanceled();
                }
                catch (Exception ex) { tcs.TrySetException(ex); }
            };
            return tcs.Task;
        }

        string sessionId = "";

        /// <summary>Picks the session that is currently playing (e.g. a browser with YouTube Music),
        /// otherwise the current session reported by Windows.</summary>
        global::Windows.Media.Control.GlobalSystemMediaTransportControlsSession PickSession()
        {
            global::Windows.Media.Control.GlobalSystemMediaTransportControlsSession current = manager.GetCurrentSession();
            global::Windows.Media.Control.GlobalSystemMediaTransportControlsSession same = null;
            try
            {
                foreach (global::Windows.Media.Control.GlobalSystemMediaTransportControlsSession s in manager.GetSessions())
                {
                    global::Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackInfo pb = s.GetPlaybackInfo();
                    bool playing = pb != null && pb.PlaybackStatus == global::Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                    if (playing && current != null && s.SourceAppUserModelId == current.SourceAppUserModelId) return s;
                    if (playing) return s;
                    if (s.SourceAppUserModelId == sessionId) same = s;
                }
            }
            catch { }
            return current ?? same;
        }

        async Task<MediaInfo> PollSmtc()
        {
            if (smtcFailed) return null;
            if (manager == null)
            {
                try { manager = await Await(global::Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync()); }
                catch { smtcFailed = true; return null; }
            }
            global::Windows.Media.Control.GlobalSystemMediaTransportControlsSession session = PickSession();
            if (session == null) return null;
            sessionId = session.SourceAppUserModelId ?? "";

            MediaInfo m = new MediaInfo();
            m.Available = true;
            m.Source = session.SourceAppUserModelId ?? "";
            global::Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackInfo pb = session.GetPlaybackInfo();
            m.Playing = pb != null && pb.PlaybackStatus ==
                global::Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            global::Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties props =
                await Await(session.TryGetMediaPropertiesAsync());
            if (props != null)
            {
                m.Title = props.Title ?? "";
                m.Artist = props.Artist ?? "";
                if (CoverKey(m) != lastCoverKey || Info.Cover == null)
                    m.Cover = await LoadCover(props.Thumbnail);
            }
            if (m.Title.Length == 0 && m.Artist.Length == 0) return null;
            return m;
        }

        static async Task<Bitmap> LoadCover(global::Windows.Storage.Streams.IRandomAccessStreamReference reference)
        {
            if (reference == null) return null;
            Bitmap result = null;
            try
            {
                global::Windows.Storage.Streams.IRandomAccessStreamWithContentType s = await Await(reference.OpenReadAsync());
                try
                {
                    ulong size = s.Size;
                    if (size == 0 || size > 20 * 1024 * 1024) return null;
                    global::Windows.Storage.Streams.DataReader reader =
                        new global::Windows.Storage.Streams.DataReader(s.GetInputStreamAt(0));
                    uint loaded = await Await<uint>(reader.LoadAsync((uint)size));
                    byte[] data = new byte[loaded];
                    reader.ReadBytes(data);
                    using (MemoryStream ms = new MemoryStream(data))
                    using (Image img = Image.FromStream(ms)) result = new Bitmap(img);
                }
                finally { ((IDisposable)s).Dispose(); }
            }
            catch { result = null; }
            return result;
        }

        async Task<bool> SmtcCommand(int which)
        {
            if (manager == null) return false;
            global::Windows.Media.Control.GlobalSystemMediaTransportControlsSession s = PickSession();
            if (s == null) return false;
            bool ok = false;
            try
            {
                if (which == 0) ok = await Await(s.TrySkipPreviousAsync());
                else if (which == 1) ok = await Await(s.TryTogglePlayPauseAsync());
                else ok = await Await(s.TrySkipNextAsync());
            }
            catch { ok = false; }
            return ok;
        }
#endif

        async void Command(int which)
        {
            bool done = false;
#if SMTC
            done = await SmtcCommand(which);
#else
            await Task.FromResult(0);
#endif
            if (!done)
            {
                byte key = which == 0 ? Native.VK_MEDIA_PREV : which == 1 ? Native.VK_MEDIA_PLAY_PAUSE : Native.VK_MEDIA_NEXT;
                Native.PressKeys(key);
            }
            timer.Stop(); timer.Start();
            Poll();
        }

        public void Previous() { Command(0); }
        public void PlayPause() { Command(1); }
        public void Next() { Command(2); }

        /// <summary>Brings the window of the source (e.g. Spotify or the browser) to the front.</summary>
        public void ShowSource()
        {
            string src = Info.Source.ToLowerInvariant();
            if (src.Length == 0) return;
            foreach (WindowInfo w in app.Tracker.Windows)
            {
                string exe = w.Path == null ? "" : Path.GetFileNameWithoutExtension(w.Path).ToLowerInvariant();
                if (exe.Length > 0 && src.Contains(exe)) { Util.ActivateWindow(w.Handle); return; }
            }
        }

        // Without SMTC: Spotify window title ("Artist - Title") or YouTube Music in the browser
        MediaInfo PollFallback()
        {
            foreach (WindowInfo w in app.Tracker.Windows)
            {
                string exe = w.Path == null ? "" : Path.GetFileName(w.Path).ToLowerInvariant();
                string t = w.Title ?? "";
                if (exe == "spotify.exe" && t.Contains(" - "))
                {
                    int i = t.IndexOf(" - ", StringComparison.Ordinal);
                    MediaInfo m = new MediaInfo();
                    m.Available = true; m.Playing = true; m.Source = "Spotify.exe";
                    m.Artist = t.Substring(0, i).Trim();
                    m.Title = t.Substring(i + 3).Trim();
                    return m;
                }
                int yt = t.IndexOf("YouTube Music", StringComparison.OrdinalIgnoreCase);
                if (yt > 0)
                {
                    MediaInfo m = new MediaInfo();
                    m.Available = true; m.Playing = true; m.Source = exe;
                    m.Title = t.Substring(0, yt).Trim().TrimEnd('-', '–', '•', ' ');
                    m.Artist = "YouTube Music";
                    if (m.Title.Length > 0) return m;
                }
            }
            return null;
        }
    }
}
