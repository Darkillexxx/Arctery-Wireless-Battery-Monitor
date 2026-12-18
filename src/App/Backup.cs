using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Web.Script.Serialization;

namespace Arctery
{
    // A backup is one zip: settings (device names, icons, colors, every switch), battery history and the pictures
    // chosen as device icons. It moves Arctery to another PC or back after Windows is reinstalled.
    //
    // Restoring replaces everything. The running copy cannot do that itself: on exit it saves its own history over
    // the restored one. So the zip is copied to restore.zip, a new copy is started with --restore, the old one exits,
    // and the new one puts the files in place before it loads anything.
    static class Backup
    {
        const string Marker = "arctery-backup.json";
        const long MaxImage = 8 * 1024 * 1024;
        static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".ico" };

        public class Info
        {
            public string App { get; set; }
            public string Version { get; set; }
            public string Created { get; set; }   // local time, ISO 8601
            public int Devices { get; set; }
        }

        static string Staged { get { return Path.Combine(Log.Dir, "restore.zip"); } }
        static string IconsDir { get { return Path.Combine(Log.Dir, "icons"); } }

        // ---------------------------------------------------------------- save

        public static void Save(string zipPath)
        {
            var ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            // a copy, so the pictures can point into the zip without touching the live settings
            var s = ser.Deserialize<AppSettings>(ser.Serialize(TrayApp.Settings));
            var images = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // name in zip -> file on disk
            foreach (var d in s.Devices.Values)
            {
                if (d == null || string.IsNullOrEmpty(d.CustomImage)) continue;
                if (!File.Exists(d.CustomImage)) { d.CustomImage = null; continue; }
                string name = "icons/" + Path.GetFileName(d.CustomImage);
                images[name] = d.CustomImage;
                d.CustomImage = name;
            }
            var info = new Info();
            info.App = "Arctery";
            info.Version = Program.Version;
            info.Created = DateTime.Now.ToString("s", System.Globalization.CultureInfo.InvariantCulture);
            info.Devices = s.Devices.Count;

            string tmp = zipPath + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                using (var za = new ZipArchive(fs, ZipArchiveMode.Create, true))
                {
                    Put(za, Marker, ser.Serialize(info));
                    Put(za, "settings.json", ser.Serialize(s));
                    Put(za, "history.json", History.Export());
                    foreach (var kv in images)
                    {
                        var e = za.CreateEntry(kv.Key, CompressionLevel.Optimal);
                        using (var src = File.OpenRead(kv.Value))
                        using (var dst = e.Open()) src.CopyTo(dst);
                    }
                }
                fs.Flush(true);
            }
            if (File.Exists(zipPath)) File.Delete(zipPath);
            File.Move(tmp, zipPath);
            Log.Write("Backup: saved, " + info.Devices + " devices, " + images.Count + " pictures");
        }

        static void Put(ZipArchive za, string name, string text)
        {
            var e = za.CreateEntry(name, CompressionLevel.Optimal);
            byte[] b = new UTF8Encoding(false).GetBytes(text);
            using (var st = e.Open()) st.Write(b, 0, b.Length);
        }

        // ---------------------------------------------------------------- restore

        // Reads the zip and checks it is a backup that can be restored. Throws InvalidDataException otherwise.
        public static Info Check(string zipPath)
        {
            try
            {
                using (var za = ZipFile.OpenRead(zipPath))
                {
                    var ser = new JavaScriptSerializer();
                    ser.MaxJsonLength = int.MaxValue;
                    var info = ser.Deserialize<Info>(Text(za, Marker));
                    if (info == null || info.App != "Arctery") throw new InvalidDataException("no marker");
                    var s = ser.Deserialize<AppSettings>(Text(za, "settings.json"));
                    if (s == null) throw new InvalidDataException("no settings");
                    if (za.GetEntry("history.json") != null) ser.Deserialize<HistoryFile>(Text(za, "history.json"));
                    return info;
                }
            }
            catch (Exception ex)
            {
                Log.Write("Backup: not a backup, " + ex.Message);
                throw new InvalidDataException(ex.Message, ex);
            }
        }

        static string Text(ZipArchive za, string name)
        {
            var e = za.GetEntry(name);
            if (e == null) throw new InvalidDataException(name + " is missing");
            if (e.Length > 64L * 1024 * 1024) throw new InvalidDataException(name + " is too large");
            using (var r = new StreamReader(e.Open(), Encoding.UTF8)) return r.ReadToEnd();
        }

        // Called after the user confirmed: the zip waits in the settings folder, a new copy applies it.
        public static void RestartToRestore(string zipPath)
        {
            Directory.CreateDirectory(Log.Dir);
            string tmp = Staged + ".tmp";
            File.Copy(zipPath, tmp, true);
            if (File.Exists(Staged)) File.Delete(Staged);
            File.Move(tmp, Staged);
            Log.Write("Backup: restoring, restarting");
            string exe = Process.GetCurrentProcess().MainModule.FileName;
            var psi = new ProcessStartInfo(exe, "--restore --wait " + Process.GetCurrentProcess().Id);
            psi.WorkingDirectory = Path.GetDirectoryName(exe);
            psi.UseShellExecute = true;
            // the new copy did not start: the user stays on the current data, and the zip must not be applied
            // at some later start without asking
            try { Process.Start(psi); }
            catch
            {
                try { File.Delete(Staged); } catch { }
                throw;
            }
            var app = TrayApp.Instance;
            if (app != null) app.QuitFromAnyThread();
        }

        // At an ordinary start: a backup left waiting (the restore copy never got to it) was not asked for now.
        public static void DropStaged()
        {
            if (!File.Exists(Staged)) return;
            try { File.Delete(Staged); Log.Write("Backup: a waiting restore was not applied and is dropped"); }
            catch (Exception ex) { Log.Write("Backup: " + ex.Message); }
        }

        // At start with --restore, before settings and history are loaded: puts the waiting backup in place.
        public static void ApplyStaged()
        {
            if (!File.Exists(Staged)) return;
            try
            {
                var ser = new JavaScriptSerializer();
                ser.MaxJsonLength = int.MaxValue;
                using (var za = ZipFile.OpenRead(Staged))
                {
                    var info = ser.Deserialize<Info>(Text(za, Marker));
                    var s = ser.Deserialize<AppSettings>(Text(za, "settings.json"));
                    if (s.Devices == null) s.Devices = new Dictionary<string, DeviceSettings>();

                    // pictures: only image files, by their bare name, into the icons folder
                    var restored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var e in za.Entries)
                    {
                        if (!e.FullName.StartsWith("icons/", StringComparison.OrdinalIgnoreCase)) continue;
                        string name = Path.GetFileName(e.FullName);
                        if (name.Length == 0 || e.Length > MaxImage) continue;
                        if (Array.IndexOf(ImageExt, Path.GetExtension(name).ToLowerInvariant()) < 0) continue;
                        Directory.CreateDirectory(IconsDir);
                        using (var src = e.Open())
                        using (var dst = new FileStream(Path.Combine(IconsDir, name), FileMode.Create, FileAccess.Write)) src.CopyTo(dst);
                        restored.Add("icons/" + name);
                    }
                    foreach (var d in s.Devices.Values)
                    {
                        if (d == null || string.IsNullOrEmpty(d.CustomImage)) continue;
                        if (restored.Contains(d.CustomImage)) d.CustomImage = Path.Combine(IconsDir, Path.GetFileName(d.CustomImage));
                        else
                        {
                            d.CustomImage = null;
                            if (d.IconId == "custom") d.IconId = "";
                            if (d.Icon == "custom") d.Icon = "auto";
                        }
                    }
                    SafeFile.Write(Path.Combine(Log.Dir, "settings.json"), ser.Serialize(s));

                    if (za.GetEntry("history.json") != null)
                    {
                        var h = ser.Deserialize<HistoryFile>(Text(za, "history.json"));
                        // which part of the Razer logs was read belongs to the PC the backup came from;
                        // on this one they are read again (Backfill merges, nothing doubles)
                        if (h != null)
                        {
                            h.Imported = new Dictionary<string, long>();
                            // the devices were last seen when the backup was made: without an end there, the time up
                            // to now would count as hours of use at the old level (the restored file is new)
                            DateTime made;
                            if (!DateTime.TryParse(info.Created, System.Globalization.CultureInfo.InvariantCulture,
                                System.Globalization.DateTimeStyles.AssumeLocal, out made))
                                made = za.GetEntry("history.json").LastWriteTime.UtcDateTime;
                            History.EndAt(h, (long)(made.ToUniversalTime() - History.Epoch).TotalSeconds);
                            SafeFile.Write(Path.Combine(Log.Dir, "history.json"), ser.Serialize(h));
                        }
                    }
                    Log.Write("Backup: restored, made " + info.Created + " by " + info.Version + ", " + s.Devices.Count + " devices, " + restored.Count + " pictures");
                }
            }
            catch (Exception ex) { Log.Write("Backup: restore failed, " + ex.Message); }
            try { File.Delete(Staged); } catch { }
        }

        // the date and time a backup was made, in the UI language
        public static string When(Info info)
        {
            DateTime t;
            if (info != null && DateTime.TryParse(info.Created, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeLocal, out t))
                return t.ToString("g", L.Culture);
            return "";
        }
    }
}
