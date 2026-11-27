using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Arctery
{
    // One background thread for all periodic polling (instead of a thread per source).
    static class Poller
    {
        class Job
        {
            public string Name;
            public Func<int> Body; // returns the pause until the next run, ms
            public DateTime Next;
        }

        static readonly List<Job> jobs = new List<Job>();
        static readonly AutoResetEvent wake = new AutoResetEvent(false);

        public static void Add(string name, Func<int> body)
        {
            var j = new Job();
            j.Name = name;
            j.Body = body;
            j.Next = DateTime.UtcNow;
            lock (jobs) jobs.Add(j);
        }

        // Poll all sources out of turn (e.g. after resume from sleep).
        public static void RunAllNow()
        {
            lock (jobs) foreach (var j in jobs) j.Next = DateTime.UtcNow;
            wake.Set();
        }

        // Poll one source almost immediately (e.g. the source reported a change itself).
        public static void RunSoon(string name, int ms)
        {
            var at = DateTime.UtcNow.AddMilliseconds(ms);
            lock (jobs) foreach (var j in jobs) if (j.Name == name && j.Next > at) j.Next = at;
            wake.Set();
        }

        public static void Start()
        {
            var t = new Thread(Run, 256 * 1024);
            t.IsBackground = true;
            t.Name = "Poller";
            t.Priority = ThreadPriority.BelowNormal;
            t.Start();
        }

        static void Run()
        {
            while (true)
            {
                Job next = null;
                lock (jobs)
                    foreach (var j in jobs)
                        if (next == null || j.Next < next.Next) next = j;
                if (next == null) { wake.WaitOne(60000); continue; }

                var wait = next.Next - DateTime.UtcNow;
                if (wait > TimeSpan.Zero)
                {
                    wake.WaitOne(wait > TimeSpan.FromMinutes(5) ? TimeSpan.FromMinutes(5) : wait);
                    continue;
                }

                // while it runs, Next is "never": a RunSoon / RunAllNow arriving meanwhile sets it and is kept
                lock (jobs) next.Next = DateTime.MaxValue;
                int delay = 30000;
                try { delay = next.Body(); }
                catch (Exception ex) { Log.Write(next.Name + ": " + ex.Message); }
                var planned = DateTime.UtcNow.AddMilliseconds(Math.Max(1000, delay));
                lock (jobs) if (next.Next > planned) next.Next = planned;
            }
        }
    }
}
