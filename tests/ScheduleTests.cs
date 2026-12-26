using System;
using System.IO;
using TappoChest;
class ScheduleTests
{
    static void Check(bool condition, string detail) {
        if(!condition)throw new Exception(detail);
        Console.WriteLine("PASS "+detail);
    }
    static int Main(){
        string file=Path.Combine(Path.GetTempPath(),"TappoTest-"+Guid.NewGuid().ToString("N")+".txt");
        try{
            var now=DateTime.UtcNow;
            Schedule s=new Schedule(file);
            Check(s.Next==DateTime.MinValue,"no timer when first run");
            var f=new Frame();
            f.Timers.Add(480);f.Timers.Add(58); s.Timers(f,now);
            Check(s.Next==now.AddSeconds(62),"earlier timer plus four seconds");
            s=new Schedule(file);
            Check(s.Next==now.AddSeconds(62),"timers persist through restart");
            s.Charged(now.AddSeconds(64));
            Check(s.Next==now.AddSeconds(484),"independent timers for two chests");
            s.Charged(now.AddSeconds(486));
            Check(s.Next==now.AddSeconds(1868),"first slot ready after own cooldown");
            s.WaitForCheck(now.AddSeconds(1869),120);
            Check(s.Next==now.AddSeconds(1989),"unconfirmed action waits before waking");
            var single=new Frame();
            single.Timers.Add(120);single.Chests.Add(new Chest{Side="右"});
            s.Timers(single,now);
            Check(s.Next==now,"one ready and one waiting");
            s.Charged(now);
            Check(s.Next==now.AddSeconds(124),"keep timer of other slot");
            File.WriteAllText(file,"not valid");
            Check(new Schedule(file).Next==DateTime.MinValue,"ignore corrupted timer file");
            Check(TappoWindow.ReadyClass("reward-btn","开启宝箱",true,true,true),"reward button");
            Check(!TappoWindow.ReadyClass("reward-countdown","00:00",true,true,true),"zero timer is not an open button");
            Check(!TappoWindow.ReadyClass("reward-btn","00:00",true,true,true),"timer name blocks call");
            Console.WriteLine("12/12 passed");return 0;
        }finally{if(File.Exists(file))File.Delete(file);}
    }
}
