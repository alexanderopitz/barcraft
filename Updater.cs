// Update check: looks for a newer release on GitHub and replaces Barcraft.exe with it.
//
// How a release must look on GitHub (see README.txt, "PUBLISHING A NEW VERSION"):
//   - Tag = version number, e.g. "v2.1.0" (the same number as Updater.Version below)
//   - Asset "Barcraft.exe"         : the new program
//   - Asset "Barcraft.exe.sha256"  : its SHA-256 checksum (made by release.bat). Optional,
//                                     but if it is there, the download must match it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("Barcraft")]
[assembly: AssemblyProduct("Barcraft")]
[assembly: AssemblyDescription("Build your own taskbar for Windows 10 / 11")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace Barcraft
{
    static class Updater
    {
        /// <summary>Version of this build. Raise it for every release and tag the GitHub
        /// release with the same number (e.g. "v2.1.0"). Also update AssemblyVersion above.</summary>
        public const string Version = "2.0.0";

        /// <summary>GitHub repository as "owner/name", e.g. "yourname/barcraft".
        /// Empty = the update check is switched off.</summary>
        public const string GitHubRepo = "alexanderopitz/barcraft";

        const string AssetName = "Barcraft.exe";
        const string HashAssetName = "Barcraft.exe.sha256";
        const int FirstCheckMs = 15 * 1000;          // shortly after start
        const int RepeatCheckMs = 6 * 60 * 60 * 1000; // then every 6 hours

        static string ApiUrl
        {
            get
            {
#if UPDATE_TEST
                return "http://localhost:8765/releases/latest";
#else
                return "https://api.github.com/repos/" + GitHubRepo + "/releases/latest";
#endif
            }
        }

        public static bool IsConfigured
        {
            get
            {
#if UPDATE_TEST
                return true;
#else
                return GitHubRepo.Trim().Length > 0;
#endif
            }
        }

        class Release
        {
            public string Version, Notes, PageUrl, ExeUrl, HashUrl;
            public long ExeSize;
        }

        static bool busy;
        static string offeredVersion; // ask only once per version while running
        static System.Windows.Forms.Timer timer;

        static Updater()
        {
            // GitHub only accepts TLS 1.2 or newer (3072 = Tls12, also when compiled against .NET 4.0)
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
        }

        /// <summary>Called once at startup.</summary>
        public static void Start(App app)
        {
            CleanUp();
            timer = new System.Windows.Forms.Timer();
            timer.Interval = FirstCheckMs;
            timer.Tick += delegate
            {
                timer.Interval = RepeatCheckMs;
                CleanUp(); // the old .exe may have been locked at startup
                if (IsConfigured && app.Config.CheckForUpdates) Check(app, false);
            };
            timer.Start();
        }

        public static void Stop()
        {
            if (timer != null) timer.Stop();
        }

        /// <summary>manual = from the menu: then also report "up to date" and errors.</summary>
        public static void Check(App app, bool manual)
        {
            if (busy) return;
            if (!IsConfigured)
            {
                if (manual) Info("Updates are not set up in this build: no GitHub repository is configured.", MessageBoxIcon.Information);
                return;
            }
            busy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Release r = null;
                string error = null;
                try { r = Fetch(); }
                catch (Exception ex) { error = ex.Message; }
                app.RunOnUi(delegate
                {
                    busy = false;
                    if (error != null)
                    {
                        if (manual) Info("Could not check for updates:\n" + error, MessageBoxIcon.Warning);
                        return;
                    }
                    if (!IsNewer(r.Version, Version))
                    {
                        if (manual) Info("You are using the latest version (" + Version + ").", MessageBoxIcon.Information);
                        return;
                    }
                    if (!manual && (r.Version == app.Config.SkippedVersion || r.Version == offeredVersion)) return;
                    offeredVersion = r.Version;
                    Offer(app, r);
                });
            });
        }

        // ---------- GitHub ----------
        static WebClient NewClient()
        {
            WebClient wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = "Barcraft-Updater";
            wc.Encoding = Encoding.UTF8;
            return wc;
        }

        static Release Fetch()
        {
            string json;
            try
            {
                using (WebClient wc = NewClient())
                {
                    wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                    json = wc.DownloadString(ApiUrl);
                }
            }
            catch (WebException ex)
            {
                HttpWebResponse resp = ex.Response as HttpWebResponse;
                if (resp != null && resp.StatusCode == HttpStatusCode.NotFound)
                    throw new Exception("No release has been published on GitHub yet.");
                throw;
            }

            Dictionary<string, object> d = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (d == null) throw new Exception("Unexpected answer from GitHub.");
            Release r = new Release();
            r.Version = Str(d, "tag_name").Trim().TrimStart('v', 'V');
            r.Notes = Str(d, "body");
            r.PageUrl = Str(d, "html_url");
            object[] assets = d.ContainsKey("assets") ? d["assets"] as object[] : null;
            if (assets != null)
            {
                foreach (object o in assets)
                {
                    Dictionary<string, object> a = o as Dictionary<string, object>;
                    if (a == null) continue;
                    string name = Str(a, "name");
                    if (string.Equals(name, AssetName, StringComparison.OrdinalIgnoreCase))
                    {
                        r.ExeUrl = Str(a, "browser_download_url");
                        object size;
                        if (a.TryGetValue("size", out size) && size != null) r.ExeSize = Convert.ToInt64(size);
                    }
                    else if (string.Equals(name, HashAssetName, StringComparison.OrdinalIgnoreCase))
                        r.HashUrl = Str(a, "browser_download_url");
                }
            }
            if (r.ExeUrl == "") r.ExeUrl = null;
            if (r.HashUrl == "") r.HashUrl = null;
            return r;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            return d.TryGetValue(key, out v) && v != null ? v.ToString() : "";
        }

        /// <summary>"2.1.0" > "2.0.3"? Suffixes like "-beta" are ignored.</summary>
        static bool IsNewer(string candidate, string current)
        {
            Version a = ParseVersion(candidate), b = ParseVersion(current);
            return a != null && b != null && a > b;
        }

        static Version ParseVersion(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            s = s.Split('-', '+', ' ')[0];
            if (s.IndexOf('.') < 0) s += ".0";
            Version v;
            return System.Version.TryParse(s, out v) ? v : null;
        }

        // ---------- Asking ----------
        static void Offer(App app, Release r)
        {
            bool canInstall = r.ExeUrl != null;
            using (Form f = new Form())
            {
                f.Text = "Barcraft – Update available";
                f.Font = SystemFonts.MessageBoxFont;
                f.AutoScaleMode = AutoScaleMode.Dpi;
                f.AutoScaleDimensions = new SizeF(96f, 96f);
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterScreen;
                f.MinimizeBox = false;
                f.MaximizeBox = false;
                f.TopMost = true; // the bar itself is topmost
                f.ClientSize = new Size(480, 340);
                f.Padding = new Padding(14);

                TextBox notes = new TextBox();
                notes.Multiline = true;
                notes.ReadOnly = true;
                notes.ScrollBars = ScrollBars.Vertical;
                notes.Dock = DockStyle.Fill;
                string text = (r.Notes ?? "").Trim();
                notes.Text = text.Length > 0 ? text.Replace("\r\n", "\n").Replace("\n", "\r\n") : "(No release notes.)";
                f.Controls.Add(notes); // Fill first, then Top/Bottom

                Label head = new Label();
                head.Text = "Barcraft " + r.Version + " is available. You have version " + Version + ".\n" +
                            (canInstall ? "What's new:" : "This release has no Barcraft.exe to install automatically.");
                head.Dock = DockStyle.Top;
                head.Height = 46;
                f.Controls.Add(head);

                FlowLayoutPanel buttons = new FlowLayoutPanel();
                buttons.FlowDirection = FlowDirection.RightToLeft;
                buttons.Dock = DockStyle.Bottom;
                buttons.Height = 44;
                buttons.Padding = new Padding(0, 10, 0, 0);
                Button later = MakeButton("Later", DialogResult.Cancel);
                Button skip = MakeButton("Skip this version", DialogResult.No);
                Button yes = MakeButton(canInstall ? "Update now" : "Open download page", DialogResult.Yes);
                buttons.Controls.Add(later);
                buttons.Controls.Add(skip);
                buttons.Controls.Add(yes);
                f.Controls.Add(buttons);
                f.AcceptButton = yes;
                f.CancelButton = later;
                f.Shown += delegate { yes.Focus(); };

                DialogResult res = f.ShowDialog();
                if (res == DialogResult.Yes)
                {
                    if (canInstall) Install(app, r);
                    else OpenPage(r);
                }
                else if (res == DialogResult.No)
                {
                    app.Config.SkippedVersion = r.Version;
                    app.Save(app.Config);
                }
            }
        }

        static Button MakeButton(string text, DialogResult result)
        {
            Button b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.MinimumSize = new Size(96, 28);
            b.DialogResult = result;
            return b;
        }

        static void Info(string text, MessageBoxIcon icon)
        {
            using (Form owner = new Form())
            {
                owner.TopMost = true; // so the message is not hidden behind the bar
                MessageBox.Show(owner, text, "Barcraft – Updates", MessageBoxButtons.OK, icon);
            }
        }

        static void OpenPage(Release r)
        {
            string url = r.PageUrl ?? "";
            // only ever open GitHub pages from this answer
            if (!url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) return;
            try { Process.Start(url); } catch { }
        }

        static void Fail(Release r, string text)
        {
            bool hasPage = r.PageUrl != null && r.PageUrl.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase);
            if (!hasPage)
            {
                Info(text, MessageBoxIcon.Warning); // only an "OK" button: the same in every language
                return;
            }
            // Own dialog: MessageBox would label "Cancel" in the Windows display language
            if (Util.Ask(null, text + "\n\nOpen the download page instead?", "Barcraft – Update failed",
                         "Open download page", null, "Close") == DialogResult.Yes)
                OpenPage(r);
        }

        // ---------- Installing ----------
        static string ExePath { get { return Application.ExecutablePath; } }

        /// <summary>Downloads the new .exe next to the running one, swaps the files
        /// (a running .exe may be renamed, just not overwritten) and restarts.</summary>
        static void Install(App app, Release r)
        {
            string exe = ExePath;
            string newFile = exe + ".new", oldFile = exe + ".old";
            busy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error = null;
                try { Download(r, newFile); }
                catch (Exception ex) { error = ex.Message; TryDelete(newFile); }
                app.RunOnUi(delegate
                {
                    busy = false;
                    if (error != null) { Fail(r, "The download failed:\n" + error); return; }

                    TryDelete(oldFile);
                    try { File.Move(exe, oldFile); }
                    catch (Exception ex)
                    {
                        TryDelete(newFile);
                        Fail(r, "Barcraft.exe could not be replaced (" + ex.Message + ").\n" +
                                "Is the folder write-protected (e.g. under C:\\Program Files)?");
                        return;
                    }
                    try { File.Move(newFile, exe); }
                    catch (Exception ex)
                    {
                        try { File.Move(oldFile, exe); } catch { }
                        TryDelete(newFile);
                        Fail(r, "Barcraft.exe could not be replaced:\n" + ex.Message);
                        return;
                    }
                    try
                    {
                        ProcessStartInfo psi = new ProcessStartInfo(exe, "/updated");
                        psi.UseShellExecute = false;
                        psi.WorkingDirectory = Path.GetDirectoryName(exe);
                        Process.Start(psi);
                    }
                    catch (Exception ex)
                    {
                        // put the old version back
                        try { File.Delete(exe); File.Move(oldFile, exe); } catch { }
                        Fail(r, "The new version could not be started:\n" + ex.Message);
                        return;
                    }
                    app.ExitApp(); // the new instance waits until this one has ended
                });
            });
        }

        static void Download(Release r, string target)
        {
            using (WebClient wc = NewClient()) wc.DownloadFile(r.ExeUrl, target);
            byte[] data = File.ReadAllBytes(target);
            if (r.ExeSize > 0 && data.Length != r.ExeSize)
                throw new Exception("The file is incomplete (" + data.Length + " of " + r.ExeSize + " bytes).");
            if (data.Length < 2 || data[0] != (byte)'M' || data[1] != (byte)'Z')
                throw new Exception("The downloaded file is not a program.");
            if (r.HashUrl != null)
            {
                string expected;
                using (WebClient wc = NewClient()) expected = ParseHash(wc.DownloadString(r.HashUrl));
                string actual;
                using (SHA256 sha = SHA256.Create()) actual = ToHex(sha.ComputeHash(data));
                if (expected == null || !string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("The checksum does not match. The file was not installed.");
            }
        }

        /// <summary>Accepts "abc123..." as well as "abc123...  Barcraft.exe".</summary>
        static string ParseHash(string s)
        {
            Match m = Regex.Match(s ?? "", "[0-9a-fA-F]{64}");
            return m.Success ? m.Value : null;
        }

        static string ToHex(byte[] b)
        {
            StringBuilder sb = new StringBuilder(b.Length * 2);
            foreach (byte x in b) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }

        /// <summary>Removes leftovers of an earlier update.</summary>
        static void CleanUp()
        {
            TryDelete(ExePath + ".old");
            TryDelete(ExePath + ".new");
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
