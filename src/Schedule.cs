using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;

namespace TappoChest
{
    // These are wake-up hints only. A real enabled button and sufficient count
    // must still be present for each click. No account information is stored.
    internal sealed class Schedule
    {
        readonly string path;
        readonly List<DateTime> due = new List<DateTime>();
        internal DateTime Next {get {return due.Count==0 ? DateTime.MinValue : due[0];}}
        internal string Summary { get {
            if(due.Count==0)return "未读到倒计时";
            string a = due[0].ToLocalTime().ToString("HH:mm:ss");
            return due.Count==1 ? a : a+"  /  "+due[1].ToLocalTime().ToString("HH:mm:ss");
        }}
        internal Schedule(string cache)
        {
            path=cache;
            try
            {
                if(!File.Exists(cache) || new FileInfo(cache).Length>160)return;
                foreach(string item in File.ReadAllLines(cache))
                {
                    DateTime t;
                    if(DateTime.TryParseExact(item,"o",CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out t) &&
                        t.Kind==DateTimeKind.Utc && t < DateTime.UtcNow.AddMinutes(31) && due.Count<2)due.Add(t);
                }
                due.Sort();
            }catch(Exception){}
        }
        void Save()
        {
            due.Sort();
            if(String.IsNullOrEmpty(path))return;
            try { File.WriteAllLines(path,due.ConvertAll(t=>t.ToString("o",CultureInfo.InvariantCulture))); }catch(Exception){}
        }
        internal void Reset()
        {
            due.Clear();
            if(!String.IsNullOrEmpty(path) && File.Exists(path))
                File.WriteAllText(path,"");
        }
        internal void Timers(Frame f, DateTime now)
        {
            if(f.Chests.Count==2 && f.Timers.Count==0)
            {
                if(due.Count==2 && due[1]<=now)return;
                due.Clear();due.Add(now);due.Add(now);Save();
            }
            else if (f.Timers.Count==2)
            {
                int a=Math.Min(f.Timers[0],f.Timers[1]),b=Math.Max(f.Timers[0],f.Timers[1]);
                var t=now.AddSeconds(a+4); var u=now.AddSeconds(b+4);
                if (due.Count==2 && Math.Abs((due[0]-t).TotalSeconds)<2 && Math.Abs((due[1]-u).TotalSeconds)<2)return;
                due.Clear();
                due.Add(t);due.Add(u);
                Save();
            }
            else if(f.Timers.Count==1 && f.Chests.Count==1)
            {
                var t=now.AddSeconds(f.Timers[0]+4);
                if(due.Count==2 && due[0]<=now && Math.Abs((due[1]-t).TotalSeconds)<2)return;
                due.Clear();due.Add(now);due.Add(t);Save();
            }
        }

        internal void Charged(DateTime now)
        {
            if(due.Count>0 && due[0]<now.AddSeconds(30))due.RemoveAt(0);
            if(due.Count==2)due.RemoveAt(0);
            if(due.Count==0)due.Add(now.AddMinutes(3)); // Unknown second slot
            due.Add(now.AddSeconds(1804));
            Save();
        }
        internal void WaitForCheck(DateTime now, int seconds)
        {
            DateTime retry=now.AddSeconds(seconds);
            if(due.Count==0)due.Add(retry);
            for(int i=0;i<due.Count;i++) if(due[i]<=now)due[i]=retry;
            Save();
        }
    }
}
