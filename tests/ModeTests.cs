using System;
namespace TappoChest
{
    class ModeTests
    {
        static int total;
        static void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException(label);
            total++;
            Console.WriteLine("PASS "+label);
        }
        static int Main()
        {
            for(int i=0;i<8;i++)
            {
                bool f9=(i&1)!=0, retry=(i&2)!=0, waiting=(i&4)!=0;
                Check(Runner.Decide(false,f9,retry,waiting)==Runner.Route.Visible,"visible pet never uses hotkey "+i);
                Runner.Route expected=!f9?Runner.Route.StayHidden:retry?Runner.Route.RetryLater:waiting?Runner.Route.Waiting:Runner.Route.Reveal;
                Check(Runner.Decide(true,f9,retry,waiting)==expected,"hidden pet honors selected mode and cooldown "+i);
            }
            Check(!TappoWindow.ReadyClass("reward-btn reward-btn--press","",true,true,true),"do not click during press animation");
            Check(!TappoWindow.ReadyClass("reward-btn reward-btn--open","",true,true,true),"do not click opened chest");
            var s=new Schedule(null);
            var f=new Frame{Count=3000};
            f.Chests.Add(new Chest{Side="左"});f.Chests.Add(new Chest{Side="右"});
            DateTime now=DateTime.UtcNow;
            s.Timers(f,now);
            s.Charged(now);
            s.WaitForCheck(now,18);
            Check(s.Next==now.AddSeconds(18),"second ready slot follows first after animation");
            s.Charged(now.AddSeconds(20));
            Check(s.Next==now.AddSeconds(1804),"next first slot stays independent");
            Console.WriteLine("{0}/{0} passed",total);
            return 0;
        }
    }
}
