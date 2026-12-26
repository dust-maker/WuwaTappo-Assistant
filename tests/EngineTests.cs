// Offline .NET Framework tests. Compile alongside ClaimEngine.cs and TappoWindow.cs.
// UI elements are always null. Only the pure predicates on TappoWindow are used.
using System;
using System.Collections.Generic;

namespace TappoChest
{
    internal static class EngineTests
    {
        const string L = "左", R = "右";
        const long S = ClaimEngine.Settle;
        static int tests, errors;

        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static void Run(string name, Action test)
        {
            tests++;
            try { test(); Console.WriteLine("PASS " + name); }
            catch (Exception e) { errors++; Console.WriteLine("FAIL " + name + " -- " + e.Message); }
        }

        static Frame View(int count, params string[] sides)
        {
            var frame = new Frame { Session = "session-1", Count = count };
            foreach (string side in sides)
                frame.Chests.Add(new Chest { Side = side, Css = "chest-btn" });
            return frame;
        }

        sealed class Rig
        {
            internal readonly List<string> Events = new List<string>();
            internal readonly List<string> Calls = new List<string>();
            internal readonly ClaimEngine Engine;
            internal Func<Chest, bool> Result = delegate { return true; };
            long previous = -1;

            internal Rig() { Engine = new ClaimEngine(Events.Add); }

            internal void Poll(long ms, Frame frame)
            {
                Check(ms >= previous, "fake clock moved backwards");
                previous = ms;
                Engine.Step(frame, ms, delegate(Chest chest) {
                    Calls.Add(chest.Side);
                    return Result(chest);
                });
                Check(Engine.NextDelay > 0, "busy loop");
            }

            internal void Expect(string sides, int confirmed)
            {
                string actual = string.Concat(Calls);
                Check(actual == sides, "invoked [" + actual + "], expected [" + sides + "]");
                Check(Engine.ObservedClaims == confirmed, "confirmed " + Engine.ObservedClaims + " instead of " + confirmed);
            }

            internal void First(Frame frame)
            {
                Poll(0, frame);
                Poll(S - 1, frame);
                Expect("", 0);
                Poll(S, frame);
                Expect(frame.Chests[0].Side, 0);
            }
        }

        public static int Main()
        {
            Run("parse counts and reject unrelated text", delegate {
                Check(TappoWindow.ReadCount(" 1,023+ ") == 1023, "formatted count");
                Check(TappoWindow.ReadCount("1000") == 1000, "threshold count");
                foreach (string s in new[] { null, "", "-12", "0:09", "1000x", "1,2", "1.000", "counter" })
                    Check(TappoWindow.ReadCount(s) == -1, "accepted [" + s + "]");
            });
            Run("only visible enabled chest buttons", delegate {
                Check(TappoWindow.ReadyClass("foo chest-btn ready", "", true, true, true), "valid button rejected");
                foreach (string s in new[] { "settings-btn", "no-chest-btn", "chest-btn locked", "chest-btn pending",
                    "chest-btn cooldown", "chest-btn opening", "chest-btn disabled", "chest-btn countdown" })
                    Check(!TappoWindow.ReadyClass(s, "", true, true, true), "accepted " + s);
                foreach (string name in new[] { "剩余 10 秒", "01:40", "5：00", "冷却", "locked", "倒计时" })
                    Check(!TappoWindow.ReadyClass("chest-btn", name, true, true, true), "accepted " + name);
                for (int n = 0; n < 7; n++)
                    Check(!TappoWindow.ReadyClass("chest-btn", "", (n&4)!=0, (n&2)!=0, (n&1)!=0), "invalid state " + n);
            });
            Run("cooldown, blocked, missing, unreadable or insufficient", delegate {
                foreach (Frame f in new[] { View(5000), null, Frame.Wait("hidden"), View(-1,L,R),
                    View(0,L), View(999,L,R), View(1200,L,L), View(3500,L,R,"上") })
                {
                    var t = new Rig();
                    for (long ms = 0; ms <= 60000; ms += 1000) t.Poll(ms, f);
                    t.Expect("", 0);
                }
            });
            Run("threshold transition requires fresh observations", delegate {
                var t = new Rig();
                t.Poll(0, View(999,L));
                t.Poll(S, View(1000,L));
                t.Expect("", 0);
                t.Poll(2*S, View(1000,L));
                t.Expect(L, 0);
                t.Poll(2*S+1000, View(0));
                t.Expect(L, 1);
                Check(t.Engine.Attempts == 1, "dispatch count");
            });
            Run("single right, repeated polling while pending", delegate {
                var t = new Rig();
                t.First(View(1450,R));
                for (long ms = 5000; ms < 18000; ms += 500) t.Poll(ms, View(1450,R));
                t.Expect(R,0);
                t.Poll(18000, View(468));
                t.Poll(22000, View(470));
                t.Expect(R,1);
            });
            Run("two buttons, staggered clicks and separate confirmations", delegate {
                var t = new Rig();
                t.First(View(2600,L,R));
                t.Poll(4500, View(1603,R));
                for (long ms = 5000; ms < S+12000; ms += 1000) t.Poll(ms, View(1603,R));
                t.Expect(L,1);
                t.Poll(S+12000, View(1603,R));
                t.Poll(2*S+12000, View(1603,R));
                t.Expect(L+R,1);
                t.Poll(2*S+13000, View(603));
                t.Expect(L+R,2);
            });
            Run("second button waits for enough points", delegate {
                var t = new Rig();
                t.First(View(1500,L,R));
                t.Poll(4500, View(500,R));
                for (long ms = 6000; ms <= 60000; ms += 2000) t.Poll(ms, View(999,R));
                t.Expect(L,1);
                t.Poll(61000, View(1000,R));
                t.Poll(61000+S, View(1000,R));
                t.Expect(L+R,1);
            });
            Run("pause clears prior readiness, caller suppresses polling until resume", delegate {
                var t = new Rig();
                t.Poll(0, View(2400,L));
                t.Engine.Pause();
                t.Expect("",0);
                t.Poll(S+1000, View(2400,L));
                t.Expect("",0);
                t.Poll(2*S+1000, View(2400,L));
                t.Expect(L,0);
            });
            Run("hidden, unreadable, changed or missing item resets readiness", delegate {
                foreach (Frame f in new[] { null, Frame.Wait("hidden"), View(-1,L), View(2400,R), View(2400) })
                {
                    var t = new Rig();
                    t.Poll(0, View(2400,L));
                    t.Poll(2000, f);
                    t.Poll(4000, View(2400,L));
                    t.Expect("",0);
                    t.Poll(4000+S, View(2400,L));
                    t.Expect(L,0);
                }
            });
            Run("suspended polling invalidates readiness", delegate {
                var t = new Rig();
                t.Poll(0, View(2400,L));
                t.Poll(60000, View(2400,L));
                t.Expect("",0);
            });
            Run("restart while pending cannot confirm old charge", delegate {
                var t = new Rig();
                t.First(View(2500,L));
                var restarted = View(1500,R);
                restarted.Session = "session-2";
                t.Poll(5000, restarted);
                t.Poll(6000, restarted);
                t.Expect(L,0);
                t.Poll(20000, restarted);
                t.Poll(20000+S, restarted);
                t.Expect(L+R,0);
            });
            Run("false return cancels action and prevents instant repeat", delegate {
                var t = new Rig();
                t.Result = delegate { return false; };
                t.First(View(2300,L));
                t.Poll(5000, View(1300,L));
                t.Poll(9000, View(1300,L));
                t.Expect(L,0);
                Check(t.Engine.Attempts == 0, "reported a cancelled invoke");
            });
            Run("throw after dispatch, late point change confirms once", delegate {
                var t = new Rig();
                t.Result = delegate { throw new TimeoutException(); };
                t.First(View(2500,R));
                t.Poll(6000, View(2500,R));
                t.Poll(8000, View(1500));
                t.Poll(9000, View(1500));
                t.Expect(R,1);
            });
            Run("timeout backoff and fresh settling before retry", delegate {
                var t = new Rig();
                t.First(View(2500,R));
                t.Poll(S+18000, View(2500,R));
                for (long ms = S+20000; ms < S+78000; ms += 2000) t.Poll(ms, View(2500,R));
                t.Poll(S+78000, View(2500,R));
                t.Expect(R,0);
                t.Poll(2*S+78000, View(2500,R));
                t.Expect(R+R,0);
                t.Poll(2*S+96000, View(2500,R));
                for (long ms = 110000; ms < 400000; ms += 5000) t.Poll(ms, View(2500,R));
                t.Expect(R+R,0);
            });
            Run("unknown, stale or unrelated count changes do not confirm", delegate {
                var t = new Rig();
                t.First(View(3600,L));
                foreach (int count in new[] { -1, 3601, 3200, 1000 })
                    t.Poll(5000, View(count,L));
                t.Expect(L,0);
                t.Poll(6000, Frame.Wait("hidden"));
                t.Poll(65000, View(2600,L));
                t.Expect(L,0);
            });
            Run("unchanged confirmed slot cannot be invoked repeatedly", delegate {
                var t = new Rig();
                t.First(View(3700,L));
                t.Poll(4500, View(2700,L));
                for (long ms = 5000; ms < 30000; ms += 1000) t.Poll(ms, View(2700,L));
                t.Expect(L,1);
            });
            Run("stale first button must not starve second button", delegate {
                var t = new Rig();
                t.First(View(3700,L,R));
                t.Poll(4500, View(2700,L,R));
                for (long ms = 5000; ms < 30000; ms += 1000) t.Poll(ms, View(2700,L,R));
                t.Expect(L+R,1);
            });
            Run("same slot eligible again after cooldown and reappearance", delegate {
                var t = new Rig();
                t.First(View(3000,L));
                t.Poll(4500, View(2000));
                for (long ms = 5000; ms < 60000; ms += 2000) t.Poll(ms, View(2000));
                t.Poll(60000, View(2000,L));
                t.Poll(60000+S, View(2000,L));
                t.Expect(L+L,1);
            });
            Console.WriteLine("{0}/{1} passed", tests - errors, tests);
            return errors == 0 ? 0 : 1;
        }
    }
}
