using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Arctery
{
    // Updates from the GitHub releases of this project.
    // Twice a day (and on "Check now") Arctery asks GitHub for the latest release; this is the only request it makes
    // to the internet, and it can be turned off in General. When a newer version is out, the About page and the tray
    // menu offer it. Installing downloads the release zip, checks it against the SHA-256 published with it, swaps
    // Arctery.exe (a running exe can be renamed, not overwritten) and starts the new one, which waits for this one
    // to exit, removes the old file and says it was updated.
    static class Updater
    {
        public const string Repo = "Darkillexxx/Arctery-Wireless-Battery-Monitor";
        public const string ReleasesPage = "https://github.com/" + Repo + "/releases/latest";
        const string Api = "https://api.github.com/repos/" + Repo + "/releases/latest";

        // a newer version than this one, or null
        public static volatile string Latest;
        public static volatile bool Checking, Installing;
        // why the last check failed (no internet, GitHub refused), shown under "Check now"; null when it worked
        public static volatile string CheckError;
        static string zipUrl, shaUrl;
        // raised on a background thread: listeners switch to their own thread
        public static event Action Changed;

        public static void Start()
        {
            var t = new Thread(() =>
            {
                Thread.Sleep(8000);   // right after Windows starts too: the check comes a few seconds after Arctery
                bool first = true;   // once at every start, so a release that is already out shows up right away
                while (true)
                {
                    try
                    {
                        var st = TrayApp.Settings;
                        if (st.CheckUpdates && (first || DateTime.UtcNow.Ticks - st.LastUpdateCheck > TimeSpan.FromHours(12).Ticks)) Check();
                        first = false;
                    }
                    catch (Exception ex) { Log.Write("update check: " + ex.Message); }
                    Thread.Sleep(TimeSpan.FromHours(1));
                }
            });
            t.IsBackground = true;
            t.Name = "Updates";
            t.Start();
        }

        public static void CheckNow()
        {
            if (Checking) return;
            ThreadPool.QueueUserWorkItem(_ => { try { Check(); } catch (Exception ex) { Log.Write("update check: " + ex.Message); } });
        }

        static WebClient Client()
        {
            // .NET Framework 4.x may still default to old TLS versions that GitHub refuses
            // (TLS 1.2 only: asking for 1.3 breaks connections on Windows builds without it)
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var w = new WebClient();
            w.Headers[HttpRequestHeader.UserAgent] = "Arctery/" + Program.Version;
            w.Encoding = Encoding.UTF8;
            return w;
        }

        static void Check()
        {
            Checking = true;
            Fire();
            try
            {
                CheckError = null;
                string json;
                using (var w = Client())
                {
                    w.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                    json = w.DownloadString(Api);
                }
                var root = J.Parse(json);
                string tag = (J.Str(root, "tag_name") ?? "").Trim().TrimStart('v', 'V');
                string zip = null, sha = null;
                foreach (var a in J.Arr(J.Get(root, "assets")) ?? new object[0])
                {
                    string name = J.Str(a, "name") ?? "", url = J.Str(a, "browser_download_url");
                    if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && name.StartsWith("Arctery", StringComparison.OrdinalIgnoreCase)) zip = url;
                    else if (name.EndsWith(".zip.sha256", StringComparison.OrdinalIgnoreCase)) sha = url;
                }
                TrayApp.Settings.LastUpdateCheck = DateTime.UtcNow.Ticks;
                // a release without its zip yet (GitHub attaches it a few minutes after publishing) is not offered
                if (Newer(tag, Program.Version) && zip != null && sha != null)
                {
                    zipUrl = zip;
                    shaUrl = sha;
                    if (Latest != tag) Log.Write("update: " + tag + " is available");
                    Latest = tag;
                }
                else Latest = null;
            }
            catch (Exception ex)
            {
                CheckError = ex is WebException ? "no connection to GitHub" : ex.Message;
                throw;
            }
            finally
            {
                Checking = false;
                Fire();
            }
        }

        static void Fire()
        {
            var h = Changed;
            if (h != null) try { h(); } catch { }
        }

        public static bool Newer(string a, string b)
        {
            Version va, vb;
            if (!TryVer(a, out va) || !TryVer(b, out vb)) return false;
            return va > vb;
        }

        static bool TryVer(string s, out Version v)
        {
            v = null;
            if (string.IsNullOrEmpty(s)) return false;
            var parts = s.Split('.').ToList();
            while (parts.Count < 3) parts.Add("0");
            return Version.TryParse(string.Join(".", parts.Take(4).ToArray()), out v);
        }

        // Downloads, checks and swaps the exe; on success Arctery restarts. onError gets a short reason.
        public static void Install(Action<string> onError)
        {
            if (Installing || Latest == null) return;
            Installing = true;
            Fire();
            string zu = zipUrl, su = shaUrl, ver = Latest;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err = null;
                try { err = Swap(zu, su, ver); }
                catch (Exception ex) { err = ex.Message; }
                Installing = false;
                if (err != null)
                {
                    Log.Write("update failed: " + err);
                    Fire();
                    // the callback must not end the process: an exception here would be unhandled on a pool thread
                    if (onError != null)
                        try { onError(err); }
                        catch (Exception ex) { Log.Write("update failed callback: " + ex.Message); }
                }
            });
        }

        static string Swap(string zu, string su, string ver)
        {
            byte[] zip;
            string shaText;
            using (var w = Client())
            {
                zip = w.DownloadData(zu);
                shaText = w.DownloadString(su);
            }
            string want = (shaText ?? "").Trim().Split(' ', '\t')[0].ToLowerInvariant();
            string got;
            using (var h = SHA256.Create()) got = string.Concat(h.ComputeHash(zip).Select(x => x.ToString("x2")).ToArray());
            if (want.Length != 64 || want != got) return "checksum does not match";

            byte[] exe = null, config = null;
            using (var ms = new MemoryStream(zip))
            using (var za = new ZipArchive(ms, ZipArchiveMode.Read))
            {
                foreach (var e in za.Entries)
                {
                    if (e.Name.Equals("Arctery.exe", StringComparison.OrdinalIgnoreCase)) exe = Read(e);
                    else if (e.Name.Equals("Arctery.exe.config", StringComparison.OrdinalIgnoreCase)) config = Read(e);
                }
            }
            if (exe == null || exe.Length < 100000 || exe[0] != 'M' || exe[1] != 'Z') return "no Arctery.exe in the download";

            string path = Process.GetCurrentProcess().MainModule.FileName;
            string dir = Path.GetDirectoryName(path);
            string fresh = path + ".new", old = path + ".old";
            try { File.WriteAllBytes(fresh, exe); }
            catch (UnauthorizedAccessException) { return "no write access to " + dir; }
            try { if (File.Exists(old)) File.Delete(old); } catch { }
            File.Move(path, old);                 // allowed while it runs
            try { File.Move(fresh, path); }
            catch
            {
                try { File.Move(old, path); } catch { }
                throw;
            }
            if (config != null) try { File.WriteAllBytes(Path.Combine(dir, "Arctery.exe.config"), config); } catch { }

            Log.Write("update: installed " + ver + ", restarting");
            var psi = new ProcessStartInfo(path, "--updated --wait " + Process.GetCurrentProcess().Id);
            psi.WorkingDirectory = dir;
            psi.UseShellExecute = true;
            try { Process.Start(psi); }
            catch
            {
                // the new exe cannot start (antivirus, broken file): put the running one back, so the Run entry
                // and the next update find a working Arctery.exe and no .old in the way
                try
                {
                    string bad = path + ".bad";
                    try { if (File.Exists(bad)) File.Delete(bad); } catch { }
                    if (File.Exists(path)) { try { File.Move(path, bad); } catch { File.Delete(path); } }
                    File.Move(old, path);
                }
                catch (Exception rb) { Log.Write("update: rollback failed, " + rb.Message); }
                throw;
            }
            var app = TrayApp.Instance;
            if (app != null) app.QuitFromAnyThread();
            return null;
        }

        static byte[] Read(ZipArchiveEntry e)
        {
            using (var s = e.Open())
            using (var m = new MemoryStream())
            {
                s.CopyTo(m);
                return m.ToArray();
            }
        }

        // a copy started by the running one (update, restore from a backup): wait until that one has exited
        public static void WaitForOld(string[] args)
        {
            int i = Array.FindIndex(args, a => a == "--wait");
            int pid;
            if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out pid))
                try { using (var p = Process.GetProcessById(pid)) p.WaitForExit(15000); } catch { }
        }

        // the new copy, started by Swap: wait for the old one; its file stays until this copy has started (DropOld)
        public static void AfterStart(string[] args)
        {
            WaitForOld(args);
        }

        // the new copy got through its start: the previous version is no longer needed as a fallback
        public static void DropOld()
        {
            try
            {
                string path = Process.GetCurrentProcess().MainModule.FileName;
                string old = path + ".old";
                for (int k = 0; k < 10 && File.Exists(old); k++)
                {
                    try { File.Delete(old); } catch { Thread.Sleep(300); }
                }
                try { if (File.Exists(path + ".bad")) File.Delete(path + ".bad"); } catch { }
            }
            catch { }
        }
    }
}
