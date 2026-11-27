using System;
using System.IO;
using System.Text;

namespace Arctery
{
    // Settings, history and notification state are saved through here. A save goes to a temporary file that is
    // then swapped in, so a power cut or a crash in the middle leaves the old file or the new one, never half of
    // one; the previous version stays next to it as .bak. A file that cannot be read is kept as .corrupt and the
    // backup is used instead — nothing the user set up is silently replaced by defaults.
    static class SafeFile
    {
        public static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            byte[] bytes = new UTF8Encoding(false).GetBytes(text);
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true); // really on disk before the swap
            }
            if (File.Exists(path))
            {
                try { File.Replace(tmp, path, path + ".bak", true); return; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                // File.Replace is not available everywhere (some network or FAT drives) — the same in two steps
                File.Copy(path, path + ".bak", true);
                File.Delete(path);
            }
            File.Move(tmp, path);
        }

        // Reads and parses the file; if it is missing, empty or broken — its backup. Null when neither works.
        public static T Read<T>(string path, Func<string, T> parse, string what) where T : class
        {
            foreach (var p in new[] { path, path + ".bak" })
            {
                if (!File.Exists(p)) continue;
                try
                {
                    string text = File.ReadAllText(p, Encoding.UTF8);
                    // after a power cut NTFS may leave a file of the right length filled with zeros
                    if (text.Trim('\0', ' ', '\r', '\n', '\t', '﻿').Length == 0) throw new InvalidDataException("the file is empty");
                    T r = parse(text);
                    if (r == null) throw new InvalidDataException("no data");
                    if (p != path) Log.Write(what + ": " + Path.GetFileName(path) + " could not be read, restored from the backup");
                    return r;
                }
                catch (Exception ex)
                {
                    Log.Write(what + ": " + Path.GetFileName(p) + " — " + ex.Message);
                    if (p == path) try { File.Copy(p, p + ".corrupt", true); } catch { }
                }
            }
            return null;
        }
    }
}
