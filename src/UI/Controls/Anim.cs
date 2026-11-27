using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Arctery
{
    // Tiny animation clock for controls: one shared timer that runs only while something is moving.
    // A control registers itself and moves its values towards their targets on each tick (frame-rate independent,
    // ease-out); when everything has settled the timer stops, so an idle window costs nothing.
    static class Anim
    {
        static readonly List<IAnimated> active = new List<IAnimated>();
        static Timer timer;
        static DateTime last;

        public interface IAnimated
        {
            // advance by dt seconds; return true while still moving
            bool Step(float dt);
        }

        public static void Start(IAnimated c)
        {
            if (!active.Contains(c)) active.Add(c);
            if (timer == null)
            {
                timer = new Timer { Interval = 15 };
                timer.Tick += (s, e) => Tick();
            }
            if (!timer.Enabled) { last = DateTime.UtcNow; timer.Start(); }
        }

        static void Tick()
        {
            var now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.05, (now - last).TotalSeconds);
            last = now;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                bool moving;
                try { moving = active[i].Step(dt); }
                catch { moving = false; }
                if (!moving) active.RemoveAt(i);
            }
            if (active.Count == 0) timer.Stop();
        }

        // moves v towards target; tau — time constant in seconds (~95 % of the way after 3·tau)
        public static float Approach(float v, float target, float dt, float tau)
        {
            float k = 1f - (float)Math.Exp(-dt / tau);
            v += (target - v) * k;
            return Math.Abs(target - v) < 0.002f ? target : v;
        }
    }
}
