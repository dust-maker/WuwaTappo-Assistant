using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Reflection;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;
[assembly: AssemblyTitle("Tappo 宝箱助手")]
[assembly: AssemblyProduct("Tappo 宝箱助手")]
[assembly: AssemblyDescription("Wuwa Tappo 本地托盘助手 · 非官方")]
[assembly: AssemblyVersion("1.1.0.0")]
namespace TappoChest
{
    internal sealed class Tray : ApplicationContext
    {
        readonly NotifyIcon icon;
        readonly Runner runner;
        readonly Thread worker;
        readonly ToolStripMenuItem state, next, history, pause, auto, visible, startup;
        readonly System.Windows.Forms.Timer timer;
        bool closing, login, resetting;
        static ToolStripMenuItem Row(ContextMenuStrip menu,string s,EventHandler click)
        {
            var item=new ToolStripMenuItem(s);
            if(click!=null)item.Click+=click;
            menu.Items.Add(item);
            return item;
        }
        internal Tray(bool f9, bool install)
        {
            login=install;
            runner=new Runner(install?StartUp.Home:null,f9);
            var menu=new ContextMenuStrip();
            menu.Font=new Font("Microsoft YaHei UI",9.5F);
            var title=Row(menu,StartUp.Title+"   ·   1.1.0",null);
            title.Font=new Font(menu.Font,FontStyle.Bold);
            title.ForeColor=Color.FromArgb(28,67,118);
            state=Row(menu,"正在启动",null);
            next=Row(menu,"",null);
            history=Row(menu,"",null);
            menu.Items.Add(new ToolStripSeparator());
            pause=Row(menu,"暂停自动领取",delegate{
                if(runner.ResetPending)return;
                runner.Paused=!runner.Paused;runner.Wake();Refresh();
            });
            Row(menu,"换号后重新识别",delegate{
                if(runner.ResetPending)return;
                runner.RequestReset();resetting=true;Refresh();
            });
            menu.Items.Add(new ToolStripSeparator());
            visible=Row(menu,"仅显示时领取",delegate{SetMode(false);});
            auto=Row(menu,"显示和隐藏时都领取",delegate{SetMode(true);});
            menu.Items.Add(new ToolStripSeparator());
            startup=Row(menu,"安装并在登录 Windows 后启动",delegate{
                try{
                    if(!login&&MessageBox.Show("助手将复制到 Program Files，并为当前用户建立管理员权限的登录任务。继续吗？",
                        StartUp.Title,MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
                    StartUp.Set(!login,runner.HiddenMode);
                    login=!login;Refresh();
                    Tip(login?"已启用登录自启。下次登录时使用安装目录里的助手。":"已移除登录任务，当前助手仍在运行。");
                }catch(Exception e){Program.Error(e.Message);}
            });
            Row(menu,"查看本次领取记录",delegate{
                var form=new Form {Text=StartUp.Title+" · 本次记录",StartPosition=FormStartPosition.CenterScreen,
                    Width=670,Height=450,BackColor=Color.White,Font=new Font("Microsoft YaHei UI",10F),Icon=Program.LoadIcon(32)};
                var text=new TextBox {Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,
                    BackColor=Color.White,BorderStyle=BorderStyle.None,Text=runner.History()};
                form.Padding=new Padding(18);
                form.Controls.Add(text);
                form.Shown+=delegate{text.SelectionStart=text.TextLength;text.ScrollToCaret();};
                form.Show();
            });
            menu.Items.Add(new ToolStripSeparator());
            Row(menu,"退出助手",delegate{Shutdown();});
            menu.Opening+=delegate{Refresh();};
            icon=new NotifyIcon{Icon=Program.LoadIcon(32),Visible=true,Text=StartUp.Title,ContextMenuStrip=menu};
            icon.MouseClick+=delegate(object o,MouseEventArgs e){if(e.Button==MouseButtons.Left)menu.Show(Cursor.Position);};
            timer=new System.Windows.Forms.Timer {Interval=500};
            timer.Tick+=delegate{
                if(runner.SuspendHotkey){
                    runner.SuspendHotkey=false;
                    if(login)try{StartUp.Save(false);}catch(Exception){Program.Error("无法保存模式，请检查登录设置。");}
                    Tip("无法确认 F9 已切换桌宠。已改为仅显示时领取，请检查桌宠快捷键。");
                }
                if(resetting && !runner.ResetPending){
                    resetting=false;
                    string reason;
                    bool match=TappoWindow.FindPetPath(out reason).Length!=0;
                    Tip((match?"已识别桌宠。":reason+"。")+"旧计时已清空，请确认账号后点「继续自动领取」。");
                }
                Refresh();
            };
            timer.Start();
            worker=new Thread(runner.Run){IsBackground=true,Name="Tappo UI Automation"};
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
            SystemEvents.SessionEnding+=SessionEnding;
            Tip(f9?"已开启自动识别。桌宠隐藏时会用 F9 短暂显示。":"仅在桌宠显示时自动领取。点击金色宝箱可切换模式。");
        }
        void Tip(string text){icon.ShowBalloonTip(4000,StartUp.Title,text,ToolTipIcon.Info);}
        void SetMode(bool useF9)
        {
            if(runner.HiddenMode==useF9)return;
            if(useF9 && MessageBox.Show("请先确认 F9 是桌宠的显示快捷键，且未与其他软件冲突。允许在隐藏时短暂显示并自动恢复吗？",
                StartUp.Title,MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
            try{if(login) StartUp.Save(useF9);}
            catch(Exception e){Program.Error(e.Message);if(useF9)return;}
            runner.HiddenMode=useF9;runner.Wake();Refresh();
        }
        void SessionEnding(object sender,SessionEndingEventArgs e){runner.RequestStop();}
        void Refresh()
        {
            string msg=runner.ResetPending?"正在清空旧计时":runner.Paused?"已暂停自动领取":runner.Status;
            state.Text=msg;
            next.Text="预计检查    "+runner.Next;
            history.Text="本次确认 "+runner.Count+" 箱    ·    "+runner.Latest;
            pause.Enabled=!runner.ResetPending;
            pause.Text=runner.Paused?"继续自动领取":"暂停自动领取";
            auto.Checked=runner.HiddenMode;visible.Checked=!runner.HiddenMode;
            startup.Checked=login;
            string tooltip=StartUp.Title+" · "+msg;
            if(icon.Text!=tooltip)icon.Text=tooltip.Substring(0,Math.Min(63,tooltip.Length));
        }
        void Shutdown()
        {
            if(closing)return;closing=true;
            SystemEvents.SessionEnding-=SessionEnding;
            timer.Stop();
            runner.RequestStop();
            worker.Join(8500);
            icon.Visible=false;icon.Dispose();ExitThread();
        }
    }
    static class Program
    {
        [DllImport("user32.dll")]static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        internal static void Error(string text){MessageBox.Show(text,StartUp.Title,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        internal static Icon LoadIcon(int size=32)
        {
            using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("TappoChest.ico"))
            using(var icon=new Icon(src,size,size))return (Icon)icon.Clone();
        }
        [STAThread] static int Main(string[] args)
        {
            try{
                try{SetProcessDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){}
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                bool background=args.Length==1 && args[0]=="--tray" && StartUp.Installed;
                string name=@"Local\TappoChestHelper."+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
                bool fresh;
                using(var mutex=new Mutex(true,name,out fresh))
                {
                    if(!fresh){
                        if(!background)MessageBox.Show("助手已运行。点击系统托盘的金色宝箱可切换领取模式。",StartUp.Title);
                        return 0;
                    }
                    bool login=StartUp.Enabled();
                    bool f9=false;string selected="";
                    bool loaded=login && StartUp.Load(out f9,out selected);
                    if(loaded)TappoWindow.PreferredPath=selected;
                    if(!background||!loaded)
                    {
                        using(var setup=new ConnectForm(f9,login,false))
                        {
                            if(setup.ShowDialog()!=DialogResult.OK)return 0;
                            f9=setup.Hotkey.Checked;
                            if(login||setup.Login.Checked)StartUp.Set(setup.Login.Checked,f9);
                            login=setup.Login.Checked;
                        }
                    }
                    Application.Run(new Tray(f9,login));
                    GC.KeepAlive(mutex);
                }
                return 0;
            }
            catch(Exception e){Error(e.Message);return 1;}
        }
    }
}
