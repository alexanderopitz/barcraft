using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.UI.Dispatching;

namespace Barcraft.Core;

public enum UpdateState { Idle, Checking, UpToDate, Available, Downloading, Installing, Failed }

/// <summary>A release on GitHub with an installer for this PC.</summary>
public sealed record UpdateInfo(Version Version, string Notes, string PageUrl, string MsiName, string MsiUrl, string ChecksumUrl);

/// <summary>
/// Looks for a newer release on GitHub shortly after start and then every 6 hours. An update
/// downloads the release's MSI, checks it against the SHA-256 checksum published next to it,
/// installs it (Windows asks for permission) and starts Barcraft again. Settings stay as they are.
/// </summary>
public sealed class Updater
{
    const string LatestReleaseApi = "https://api.github.com/repos/alexanderopitz/barcraft/releases/latest";
    static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(1), Interval = TimeSpan.FromHours(6);

    readonly DispatcherQueue dispatcher;
    readonly SettingsStore store;
    readonly DispatcherQueueTimer timer;

    public UpdateState State { get; private set; } = UpdateState.Idle;
    public UpdateInfo? Latest { get; private set; }
    /// <summary>What went wrong, for State == Failed.</summary>
    public string Error { get; private set; } = "";
    /// <summary>Download progress from 0 to 1.</summary>
    public double Progress { get; private set; }
    public DateTime? LastChecked { get; private set; }

    /// <summary>State, progress or result changed (on the UI thread).</summary>
    public event Action? Changed;
    /// <summary>An automatic check found a release the user has not skipped.</summary>
    public event Action? Found;
    /// <summary>The installer was started: Barcraft should exit so its files can be replaced.</summary>
    public event Action? ReadyToExit;

    public static Version CurrentVersion { get; } = Normalize(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0));
    // after CurrentVersion: static fields start in the order they are written
    static readonly HttpClient http = CreateClient();

    public Updater(DispatcherQueue dispatcher, SettingsStore store)
    {
        this.dispatcher = dispatcher;
        this.store = store;
        timer = dispatcher.CreateTimer();
        timer.Tick += async (_, _) =>
        {
            timer.Interval = Interval;
            if (store.Current.CheckForUpdates && State is UpdateState.Idle or UpdateState.UpToDate or UpdateState.Failed)
                await CheckAsync(manual: false);
        };
    }

    public void Start()
    {
#if DEBUG
        // a development build does not offer to replace itself with a release
        return;
#else
        timer.Interval = FirstCheck;
        timer.Start();
#endif
    }

    public void Stop() => timer.Stop();

    // ---------- checking ----------
    public async Task CheckAsync(bool manual)
    {
        if (State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Installing) return;
        Set(UpdateState.Checking);
        try
        {
            UpdateInfo? latest = await FetchLatestAsync();
            LastChecked = DateTime.Now;
            if (latest == null || latest.Version <= CurrentVersion)
            {
                Latest = latest;
                Set(UpdateState.UpToDate);
                return;
            }
            Latest = latest;
            Set(UpdateState.Available);
            bool skipped = store.Current.SkippedVersion == latest.Version.ToString();
            if (!manual && !skipped) Found?.Invoke();
        }
        catch (Exception ex)
        {
            Fail(manual ? Describe(ex) : "");
        }
    }

    static async Task<UpdateInfo?> FetchLatestAsync()
    {
        using HttpResponseMessage response = await http.GetAsync(LatestReleaseApi);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // no release published yet
        response.EnsureSuccessStatusCode();
        using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement root = doc.RootElement;

        string tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out Version? version)) return null;

        string? msiName = null, msiUrl = null;
        var checksums = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement asset in root.GetProperty("assets").EnumerateArray())
        {
            string name = asset.GetProperty("name").GetString() ?? "";
            string url = asset.GetProperty("browser_download_url").GetString() ?? "";
            if (name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) && (msiName == null || name.Contains("x64", StringComparison.OrdinalIgnoreCase)))
            {
                msiName = name;
                msiUrl = url;
            }
            else if (name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase)) checksums[name] = url;
        }
        if (msiName == null || msiUrl == null) return null; // a release without installer is not for us
        string? checksumUrl = checksums.TryGetValue(msiName + ".sha256", out string? exact) ? exact : checksums.Values.FirstOrDefault();
        if (checksumUrl == null) return null; // never install anything that cannot be checked

        return new UpdateInfo(
            Normalize(version),
            root.TryGetProperty("body", out JsonElement body) ? body.GetString() ?? "" : "",
            root.TryGetProperty("html_url", out JsonElement page) ? page.GetString() ?? "" : "",
            msiName, msiUrl, checksumUrl);
    }

    public void Skip()
    {
        if (Latest == null) return;
        string version = Latest.Version.ToString();
        store.Update(s => s.SkippedVersion = version);
        Set(State);
    }

    public bool IsSkipped => Latest != null && store.Current.SkippedVersion == Latest.Version.ToString();

    // ---------- installing ----------
    public async Task InstallAsync()
    {
        UpdateInfo? update = Latest;
        if (update == null || State is UpdateState.Downloading or UpdateState.Installing) return;
        try
        {
            Progress = 0;
            Set(UpdateState.Downloading);
            string folder = Path.Combine(Path.GetTempPath(), "Barcraft-update");
            Directory.CreateDirectory(folder);
            foreach (string old in Directory.GetFiles(folder)) TryDelete(old);
            string msi = Path.Combine(folder, Path.GetFileName(update.MsiName));

            string expected = ParseChecksum(await http.GetStringAsync(update.ChecksumUrl))
                ?? throw new InvalidDataException("The release has no valid SHA-256 checksum.");
            await DownloadAsync(update.MsiUrl, msi);

            string actual;
            await using (FileStream file = File.OpenRead(msi))
                actual = Convert.ToHexString(await SHA256.HashDataAsync(file));
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(msi);
                throw new InvalidDataException("The download does not match its SHA-256 checksum, so it was deleted.");
            }

            Set(UpdateState.Installing);
            RunInstaller(msi);
            ReadyToExit?.Invoke();
        }
        catch (Exception ex)
        {
            Fail(Describe(ex));
        }
    }

    async Task DownloadAsync(string url, string path)
    {
        using HttpResponseMessage response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        long total = response.Content.Headers.ContentLength ?? -1;
        await using Stream source = await response.Content.ReadAsStreamAsync();
        await using FileStream target = File.Create(path);
        var buffer = new byte[81920];
        long done = 0;
        long lastReport = 0;
        int read;
        while ((read = await source.ReadAsync(buffer)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read));
            done += read;
            if (total > 0 && done - lastReport > total / 50)
            {
                lastReport = done;
                Progress = (double)done / total;
                Set(UpdateState.Downloading);
            }
        }
        Progress = 1;
    }

    /// <summary>"&lt;64 hex digits&gt;  file.msi" or just the hash.</summary>
    static string? ParseChecksum(string text)
    {
        string first = text.Trim().Split((char[])[' ', '\t', '\r', '\n', '*'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        return first.Length == 64 && first.All(Uri.IsHexDigit) ? first : null;
    }

    /// <summary>
    /// Installs from a hidden helper that outlives Barcraft: it waits for the installer (which asks
    /// Windows for permission) and then starts Barcraft again, also when the install was cancelled.
    /// The helper is not elevated, so Barcraft does not come back as administrator.
    /// </summary>
    static void RunInstaller(string msi)
    {
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Barcraft", "Barcraft.exe");
        string current = Environment.ProcessPath ?? installed;
        static string Quote(string s) => "'" + s.Replace("'", "''") + "'";
        string script =
            $"$p = Start-Process msiexec.exe -ArgumentList @('/i', '\"' + {Quote(msi)} + '\"', '/passive', '/norestart') -Wait -PassThru; " +
            $"Start-Sleep -Seconds 1; " +
            $"if (Test-Path {Quote(installed)}) {{ Start-Process {Quote(installed)} }} else {{ Start-Process {Quote(current)} }}";
        var psi = new ProcessStartInfo("powershell.exe",
            "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand " +
            Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        Process.Start(psi);
    }

    // ---------- helpers ----------
    void Set(UpdateState state)
    {
        State = state;
        dispatcher.TryEnqueue(() => Changed?.Invoke());
    }

    void Fail(string message)
    {
        Error = message;
        Set(message.Length > 0 ? UpdateState.Failed : UpdateState.Idle);
    }

    static string Describe(Exception ex) => ex switch
    {
        HttpRequestException or TaskCanceledException => "GitHub could not be reached. Check the internet connection and try again.",
        InvalidDataException => ex.Message,
        System.ComponentModel.Win32Exception => "The installer could not be started.",
        _ => ex.Message,
    };

    static Version Normalize(Version v) => new(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));

    static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { }
    }

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        // GitHub requires a user agent; a generic one, nothing about the user
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Barcraft/{CurrentVersion}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}
