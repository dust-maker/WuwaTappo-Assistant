using System;
using System.Threading;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace TappoChest
{
    internal sealed class Runner
    {
        internal enum Route { Visible, StayHidden, RetryLater, Waiting, Reveal }
        internal static Route Decide(bool hidden,bool allowF9,bool retry,bool waiting)
        {
            if(!hidden)return Route.Visible;
            if(!allowF9)return Route.StayHidden;
            if(retry)return Route.RetryLater;
            return waiting ? Route.Waiting : Route.Reveal;
        }
        readonly TappoWindow bridge=new TappoWindow();
        readonly Schedule schedule;
        ClaimEngine engine;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly AutoResetEvent wake=new AutoResetEvent(false);
        readonly object logLock=new object();
        readonly string logPath;
        readonly System.Collections.Generic.Queue<string> events=new System.Collections.Generic.Queue<string>();
        internal volatile bool Paused, Stopping, HiddenMode, ResetPending, SuspendHotkey;
        internal volatile string Status="正在检查桌宠", Latest="尚未领取",Next="等待读取倒计时";
        internal volatile int Count;
        DateTime nextTry=DateTime.MinValue;
        DateTime lastAction=DateTime.MinValue;
        internal Runner(string folder,bool hidden)
        {
            logPath=string.IsNullOrEmpty(folder)?null:Path.Combine(folder,"助手日志.txt");
            HiddenMode=hidden;
            schedule=new Schedule(string.IsNullOrEmpty(folder)?null:Path.Combine(folder,"timers.txt"));
            engine=new ClaimEngine(Log);
            Next=schedule.Summary;
        }
        internal void Log(string text)
        {
            lock(logLock){
                string line=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss  ")+text;
                events.Enqueue(line);
                while(events.Count>300)events.Dequeue();
                if(logPath==null)return;
                try{
                    if(File.Exists(logPath) && new FileInfo(logPath).Length>262144)
                        File.WriteAllText(logPath,"",Encoding.UTF8);
                    File.AppendAllText(logPath,line+Environment.NewLine,Encoding.UTF8);
                }catch(Exception){}
            }
        }
        internal string History(){lock(logLock){return string.Join(Environment.NewLine,events.ToArray());}}
        internal void RequestReset(){Paused=true;ResetPending=true;Wake();}
        internal void ApplyPendingReset()
        {
            if(!ResetPending)return;
            Paused=true;
            nextTry=DateTime.MinValue;
            lastAction=DateTime.MinValue;
            engine=new ClaimEngine(Log);
            Count=0;Latest="尚未领取";
            schedule.Reset();
            Next=schedule.Summary;
            Status="已清空旧计时，等待继续";
            Log(Status);
            ResetPending=false;
        }
        internal void Wake(){wake.Set();}
        internal void RequestStop(){Stopping=true;Wake();}
        internal void Run()
        {
            Log("助手启动"+(HiddenMode?"，允许 F9 短暂唤出":"，仅处理可见桌宠")+"。预计检查 "+Next);
            string previous="", lastError="";
            while(!Stopping){
                int delay=2000;
                try{
                    ApplyPendingReset();
                    if(Paused){engine.Pause();Status="已暂停自动领取";delay=30000;}
                    else if(!PetHotkey.DesktopReady()){engine.Sleep("等待桌面解锁",8000);Status=engine.State;delay=8000;}
                    else
                    {
                        var f=bridge.Read();
                        Route route=Decide(f.Hidden,HiddenMode,DateTime.UtcNow<nextTry,
                            DateTime.UtcNow<schedule.Next || clock.ElapsedMilliseconds<5500);
                        if(route!=Route.Visible){
                            engine.Sleep("桌宠已隐藏",1800);
                            delay=1800;
                            if(route==Route.StayHidden)Status="已隐藏，等待你显示桌宠";
                            else if(route==Route.RetryLater)Status="已隐藏，稍后重试";
                            else if(route==Route.Waiting)
                                Status="已隐藏，等待下一次检查";
                            else HiddenCheck(f);
                        }
                        else
                        {
                            Check(f);
                            if(f.Block==null&&!ResetPending)schedule.Timers(f,DateTime.UtcNow);
                            Status=engine.State; delay=engine.NextDelay;
                        }
                        Next=schedule.Summary;
                    }
                    lastError="";
                }catch(Exception e){
                    Status="界面暂不可用，稍后再试";delay=5000;
                    if(lastError!=e.GetType().Name){lastError=e.GetType().Name;Log("读取暂时失败 "+lastError);}
                }
                if(Status!=previous){previous=Status;Log(Status);}
                wake.WaitOne(delay);
            }
            Log("助手已退出");
        }

        void Check(Frame f)
        {
            int successes=engine.ObservedClaims;
            engine.Step(f,clock.ElapsedMilliseconds,delegate(Chest chest){
                if(Paused || Stopping || !PetHotkey.DesktopReady())return false;
                lastAction=DateTime.UtcNow;
                return TappoWindow.Invoke(chest);
            });
            if(engine.ObservedClaims>successes)
            {
                Count=engine.ObservedClaims;
                Latest=DateTime.Now.ToString("HH:mm:ss")+"  已观察到计数扣减";
                schedule.Charged(DateTime.UtcNow);
            }
        }

        void HiddenCheck(Frame hidden)
        {
            if(Paused || Stopping || !HiddenMode)return;
            if(!PetHotkey.Toggle(hidden.Main,0)){
                Status="暂不能唤出，稍后再试";nextTry=DateTime.UtcNow.AddSeconds(20);return;
            }
            var watch=Stopwatch.StartNew();
            Log("到达预计时间，已发送 F9，等待按钮");
            Status="检查隐藏桌宠的宝箱";
            int successes=engine.ObservedClaims;
            bool shown=false, found=false;
            int retry=120;
            try{
                while(watch.ElapsedMilliseconds<7800 && !Stopping && !Paused && HiddenMode)
                {
                    Thread.Sleep(160);
                    var f=bridge.Read();
                    if(Paused||Stopping||!HiddenMode||ResetPending)break;
                    if(f.Main!=hidden.Main && f.Main!=IntPtr.Zero)break;
                    if(f.Hidden && shown)break;
                    if(f.Block!=null){if(watch.ElapsedMilliseconds>2600)break;continue;}
                    shown=true;
                    if(f.Chests.Count>0)found=true;
                    Check(f);
                    if(!ResetPending)schedule.Timers(f,DateTime.UtcNow);
                    if(engine.ObservedClaims>successes){retry=18;break;}
                    if(!found && watch.ElapsedMilliseconds>1150)break;
                    if(f.Count>=0 && f.Count<ClaimEngine.Cost && (DateTime.UtcNow-lastAction).TotalSeconds>15){retry=180;break;}
                }
            }finally{
                if(!PetHotkey.Restore(hidden.Main))
                {
                    HiddenMode=false; SuspendHotkey=true;
                    Log("未能确认恢复隐藏，已停止自动切换。请检查 F9");
                }
                else if(!shown){
                    HiddenMode=false; SuspendHotkey=true;
                    Log("未检测到唤出，已停用自动切换。请检查 F9");
                }
                else Log("已恢复隐藏，本次检查耗时 "+watch.ElapsedMilliseconds+" 毫秒");
                if(!shown)retry=120;
                schedule.WaitForCheck(DateTime.UtcNow,retry);
                nextTry=DateTime.UtcNow.AddSeconds(12);
                Status=!shown?"F9 未唤出，已停用自动切换":found?engine.State:"本次未发现可领取按钮";
            }
        }
    }
}
