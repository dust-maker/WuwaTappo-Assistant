using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace TappoChest
{
    // All times are taken from a monotonic clock, not the desktop clock.
    internal sealed class ClaimEngine
    {
        public const int Cost = 1000;
        public const int Settle = 3200;
        const int ConfirmTimeout = 18000;
        const int Gap = 12000;
        readonly Action<string> report;
        string session;
        long lastSeen = -10000, canAct;
        int pendingCount;
        string pendingSide;
        long clickedAt;
        int failures;
        long emptySince = -1;
        readonly Dictionary<string,long> firstSeen = new Dictionary<string,long>();
        readonly HashSet<string> claimed = new HashSet<string>();
        internal string State { get; private set; }
        internal int NextDelay { get; private set; }
        internal int ObservedClaims { get; private set; }
        internal int Attempts { get; private set; }
        internal long LastSuccessMs { get; private set; }

        internal ClaimEngine(Action<string> log)
        {
            report = log;
            State = "正在寻找桌宠";
            NextDelay = 1000;
        }

        void Set(string state, int delay) { State = state; NextDelay = delay; }

        internal void Sleep(string reason, int delay)
        {
            firstSeen.Clear();
            emptySince = -1;
            Set(reason, delay);
        }

        internal void Pause()
        {
            Sleep("已暂停自动领取", 1000);
        }

        void DelayRetry(long now)
        {
            failures++;
            int wait = failures == 1 ? 60 : failures == 2 ? 300 : 900;
            canAct = now + wait * 1000;
            firstSeen.Clear();
            report("未确认扣减，暂停尝试 " + wait + " 秒，之后重新核对宝箱");
            Set("未确认领取，稍后再检查", 5000);
        }

        internal void Step(Frame f, long now, Func<Chest,bool> invoke)
        {
            if (f == null || f.Block != null)
            {
                Sleep(f == null ? "暂时读不到桌宠" : f.Block, 8000);
                return;
            }
            if (f.Session != session)
            {
                if (pendingSide != null) report("桌宠已重启，上一次点击结果未知");
                pendingSide = null;
                session = f.Session;
                claimed.Clear();
                failures = 0;
                firstSeen.Clear();
                emptySince = -1;
                report("已连接 Wuwa Tappo");
            }
            if (now - lastSeen > 8000) firstSeen.Clear();
            // A slot can complete another full cooldown while the pet is hidden.
            if (now - LastSuccessMs >= 1800000) claimed.Clear();
            lastSeen = now;
            claimed.RemoveWhere(delegate(string s) {
                return !f.Chests.Exists(delegate(Chest chest) { return chest.Side == s; });
            });

            // A successful Invoke just means the click was dispatched. Wait for
            // a visible charge and let the animation finish before the other slot.
            if (pendingSide != null)
            {
                long elapsed = now - clickedAt;
                int decrease = pendingCount - f.Count;
                if (f.Count >= 0 && elapsed <= 30000 && decrease >= 900 && decrease <= 1100)
                {
                    ObservedClaims++;
                    LastSuccessMs = now;
                    report(pendingSide + "宝箱已点击，观察到计数扣减 " + decrease);
                    if (f.Chests.Exists(delegate(Chest c){return c.Side==pendingSide;}))
                        claimed.Add(pendingSide);
                    pendingSide = null;
                    failures = 0;
                    firstSeen.Clear();
                    Set("计数已扣减，等待开箱动画结束", 1600);
                    return;
                }
                if (elapsed < ConfirmTimeout)
                {
                    Set("已点击，正在核对计数", 850);
                    return;
                }
                pendingSide = null;
                DelayRetry(now);
                return;
            }

            if (f.Chests.Count == 0)
            {
                firstSeen.Clear();
                if (emptySince < 0) emptySince = now;
                if (now - emptySince >= 30000) failures = 0;
                Set(f.Count < 0 ? "等待读取桌宠计数" :
                    f.Count < Cost ? "计数不足 1000，等待积累" : "已连接，等待宝箱刷新", 3800);
                return;
            }
            emptySince = -1;
            if (f.Count < Cost)
            {
                Sleep(f.Count < 0 ? "等待读取桌宠计数" : "计数不足 1000，等待积累", 6000);
                return;
            }
            if (now < canAct)
            {
                Sleep(failures > 0 ? "未确认领取，稍后再检查" : "等待上次开箱结束", failures > 0 ? 5000 : 1400);
                return;
            }
            if (f.Chests.Count > 2)
            {
                Sleep("宝箱数量不明，已跳过", 5000);
                return;
            }

            var keep = new HashSet<string>();
            Chest choice = null;
            foreach (Chest c in f.Chests)
            {
                if (claimed.Contains(c.Side)) continue;
                string key = c.Side + "/" + c.Css;
                if (!keep.Add(key))
                {
                    Sleep("宝箱位置不明确，已跳过", 5000);
                    return;
                }
                if (!firstSeen.ContainsKey(key)) firstSeen[key] = now;
                if (choice == null && now - firstSeen[key] >= Settle) choice = c;
            }
            foreach (string key in new List<string>(firstSeen.Keys))
                if (!keep.Contains(key)) firstSeen.Remove(key);
            if (choice == null)
            {
                if (keep.Count == 0) { Set("本轮已处理，等待下一轮", 3800); return; }
                Set("发现 " + f.Chests.Count + " 个宝箱，正在复核", 850);
                return;
            }

            // Set the guard before Invoke. An exception or sender timeout
            // does not prove that the UI action was cancelled.
            firstSeen.Clear();
            canAct = now + Gap;
            pendingSide = choice.Side;
            pendingCount = f.Count;
            clickedAt = now;
            try
            {
                if (!invoke(choice))
                {
                    pendingSide = null;
                    Set("界面状态变化，已取消本次点击", 3000);
                    return;
                }
                Attempts++;
                report("已调用" + choice.Side + "宝箱按钮，等待桌宠反馈");
            }
            catch (Exception e)
            {
                report("按钮调用结果未知（" + e.GetType().Name + "），先核对计数");
            }
            Set("正在核对开箱结果", 850);
        }
    }
}
