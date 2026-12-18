// Arctery — battery levels of wireless devices on the Windows taskbar.
// Sources: Logitech G HUB (websocket), Razer Synapse (logs), PlayStation DualSense (HID), Windows Bluetooth.
// Built with the C# 5 compiler that ships with .NET Framework 4.x — see build.cmd.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Arctery
{
    static class Program
    {
        // "4.2" — from AssemblyInfo, without trailing zeros
        public static string Version
        {
            get
            {
                var v = typeof(Program).Assembly.GetName().Version;
                return v.Build > 0 ? v.Major + "." + v.Minor + "." + v.Build : v.Major + "." + v.Minor;
            }
        }

        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        // Started by Windows at sign-in (the Run entry passes --autostart), not by the user.
        public static bool Autostarted;
        // Started by the updater after replacing the exe: no window, a "updated" notification instead.
        public static bool JustUpdated;
        // Set by a second launch of Arctery: the running copy opens its window.
        public const string ShowEventName = "Arctery_Show_7F3A";

        [STAThread]
        static void Main(string[] args)
        {
            Autostarted = Array.Exists(args, a => string.Equals(a, "--autostart", StringComparison.OrdinalIgnoreCase));
            JustUpdated = Array.Exists(args, a => a == "--updated");
            bool restore = Array.Exists(args, a => a == "--restore");
            if (JustUpdated)
            {
                Autostarted = true;
                Updater.AfterStart(args);   // the old copy has to exit first, it still holds the single-instance lock
            }
            else if (restore) Updater.WaitForOld(args);
            bool created;
            using (var mutex = new Mutex(true, "Arctery_SingleInstance_7F3A", out created))
            {
                // started by the running copy (update, restore): it may take longer than WaitForOld to exit, and
                // it never releases the lock, so the lock comes back abandoned
                if (!created && (JustUpdated || restore))
                {
                    try { created = mutex.WaitOne(30000); }
                    catch (AbandonedMutexException) { created = true; }
                    if (!created)
                    {
                        Log.Write("Start: the previous copy did not exit" + (restore ? ", restore dropped" : ""));
                        if (restore) Backup.DropStaged();
                    }
                }
                if (!created)
                {
                    // Arctery already runs — the user started it again because they want to see it
                    if (!Autostarted)
                        try { using (var ev = EventWaitHandle.OpenExisting(ShowEventName)) ev.Set(); } catch { }
                    return;
                }
                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += (s, e) => Log.Write("UI: " + e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Fatal: " + e.ExceptionObject);
                // a backup the user chose to restore, before anything is loaded; one left from an earlier try is
                // not applied without asking
                if (restore) Backup.ApplyStaged();
                else Backup.DropStaged();
                var app = new TrayApp();
                // the new version got through its start: only now the previous one is not needed as a fallback
                if (JustUpdated) Updater.DropOld();
                Application.Run(app);
                // every way out through the app ends here; a log without this line means the process was ended
                // from outside (Task Manager, or the program that started it closed its whole process group)
                Log.Write("Stopped");
            }
        }
    }
}
