using System;
using System.IO;
using System.Text;

namespace Arctery
{
    static class Log
    {
        static readonly object sync = new object();

        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arctery"); }
        }

        public static void Write(string msg)
        {
            try
            {
                lock (sync)
                {
                    Directory.CreateDirectory(Dir);
                    string p = Path.Combine(Dir, "log.txt");
                    var fi = new FileInfo(p);
                    if (fi.Exists && fi.Length > 512 * 1024)
                    {
                        // keep the previous part: a problem that has been going on for a while stays visible
                        string prev = Path.Combine(Dir, "log.1.txt");
                        if (File.Exists(prev)) File.Delete(prev);
                        File.Move(p, prev);
                    }
                    File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + "  " + msg + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }
    }
}
