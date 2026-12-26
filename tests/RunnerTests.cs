using System;
using System.IO;
using System.Reflection;

namespace TappoChest
{
    // Offline only. No runner thread, live windows, account data, or F9.
    internal static class RunnerTests
    {
        static int total;
        static void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException(name);
            Console.WriteLine("PASS " + name);
            total++;
        }

        // Inspect worker state without expanding the production API for tests.
        static FieldInfo Field(string name)
        {
            var field = typeof(Runner).GetField(name,
                BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            if (field == null) throw new InvalidOperationException("missing field " + name);
            return field;
        }

        static Frame View(int count, params string[] sides)
        {
            var f = new Frame { Session = "unchanged-window", Count = count };
            foreach (string side in sides)
                f.Chests.Add(new Chest { Side = side, Css = "reward-btn" });
            return f;
        }

        static void SwitchAccount(string folder)
        {
            string path = Path.Combine(folder, "timers.txt");
            DateTime now = DateTime.UtcNow;
            var previous = new Schedule(path);
            var countdowns = View(5000);
            countdowns.Timers.Add(55);
            countdowns.Timers.Add(820);
            previous.Timers(countdowns, now);
            var r = new Runner(folder, false);
            Check(r.Next == previous.Summary && previous.Next > now, "previous timer cache was loaded");

            int actions = 0;
            Func<Chest, bool> fake = delegate { actions++; return true; };
            var engine = (ClaimEngine)Field("engine").GetValue(r);
            engine.Step(View(5000, "左"), 0, fake);
            engine.Step(View(5000, "左"), ClaimEngine.Settle, fake);
            engine.Step(View(4000), 4500, fake);
            engine.Step(View(4000, "右"), 16000, fake);
            engine.Step(View(4000, "右"), 16000 + ClaimEngine.Settle, fake);
            Check(actions == 2 && engine.ObservedClaims == 1, "one confirmed charge and one pending");

            Field("nextTry").SetValue(r, now.AddMinutes(2));
            Field("lastAction").SetValue(r, now);
            r.Count = 1;
            r.Latest = "previous";
            r.Paused = false;
            r.RequestReset();
            Check(r.Paused && r.ResetPending, "reset immediately pauses the runner");
            r.ApplyPendingReset();
            Check(!r.ResetPending && r.Paused, "reset waits for manual resume");
            Check(r.Count == 0 && r.Latest == "尚未领取" && r.Next == "未读到倒计时", "clear previous display");
            Check((DateTime)Field("nextTry").GetValue(r) == DateTime.MinValue &&
                  (DateTime)Field("lastAction").GetValue(r) == DateTime.MinValue, "clear pending wake and click clocks");
            Check(((Schedule)Field("schedule").GetValue(r)).Next == DateTime.MinValue,
                "no previous timer remains in memory");
            Check(new Schedule(path).Next == DateTime.MinValue, "no previous timer remains after restart");

            // The window and session stay identical across a sign-out/sign-in.
            // A lower count on first read must not confirm the prior click.
            var next = (ClaimEngine)Field("engine").GetValue(r);
            next.Step(View(3000, "右"), 20000, fake);
            Check(actions == 2 && next.ObservedClaims == 0 && next.Attempts == 0,
                "ignore prior pending charge even if next count is lower by exactly 1000");
            next.Step(View(3000, "右"), 20000 + ClaimEngine.Settle - 1, fake);
            Check(actions == 2, "fresh account still needs a full settle interval");
            next.Step(View(3000, "右"), 20000 + ClaimEngine.Settle, fake);
            Check(actions == 3, "prior action delay does not block fresh session");
            next.Step(View(2000), 25000, fake);
            Check(next.ObservedClaims == 1, "new account only counts its own charge");
        }

        static void HiddenCycle(bool staleAtConfirmation)
        {
            int actions = 0;
            Func<Chest, bool> fake = delegate { actions++; return true; };
            var engine = new ClaimEngine(delegate { });
            engine.Step(View(3500, "右上"), 0, fake);
            engine.Step(View(3500, "右上"), ClaimEngine.Settle, fake);
            engine.Step(staleAtConfirmation ? View(2500, "右上") : View(2500), 4500, fake);
            Check(actions == 1 && engine.ObservedClaims == 1, "first hidden cycle confirmed");
            engine.Sleep("hidden", 1800);
            const long afterCooldown = 4500 + 1804000;
            engine.Step(View(2500, "右上"), afterCooldown, fake);
            Check(actions == 1, "wake does not skip stability checks");
            engine.Step(View(2500, "右上"), afterCooldown + ClaimEngine.Settle, fake);
            Check(actions == 2, staleAtConfirmation ?
                "stale confirmed button cannot lock next hidden cycle" :
                "same slot usable after hidden cooldown without another empty read");
        }

        public static int Main()
        {
            string dir = Path.Combine(Path.GetTempPath(), "TappoRunner-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                SwitchAccount(dir);
                HiddenCycle(false);
                HiddenCycle(true);
                Console.WriteLine("{0}/{0} passed", total);
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL after {0} checks ({1})", total,
                    ex is InvalidOperationException ? ex.Message : ex.GetType().Name);
                return 1;
            }
            finally
            {
                foreach (string name in new[] { "timers.txt", "助手日志.txt" })
                {
                    string file = Path.Combine(dir, name);
                    if (File.Exists(file)) File.Delete(file);
                }
                if (Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir);
            }
        }
    }
}
