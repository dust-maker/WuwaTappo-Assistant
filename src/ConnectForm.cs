using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;

namespace TappoChest
{
    internal sealed class ConnectForm : Form
    {
        internal RadioButton Hotkey;
        internal CheckBox Login;
        readonly Label status,path,mode;
        readonly Button begin;
        readonly Timer timer=new Timer();
        readonly bool demo;
        readonly float zoom;
        static readonly Color Navy=Color.FromArgb(18,40,68);
        static readonly Color Muted=Color.FromArgb(72,91,112);
        static readonly Color Gold=Color.FromArgb(255,213,110);
        static readonly Color Paper=Color.FromArgb(244,247,251);
        static readonly Color Good=Color.FromArgb(9,113,89);
        int D(int x){return (int)Math.Round(x*zoom);}
        T Put<T>(T c,Control parent,int x,int y,int w,int h) where T:Control
        {
            c.SetBounds(D(x),D(y),D(w),D(h));parent.Controls.Add(c);return c;
        }
        Label Txt(Control parent,string value,int x,int y,int w,int h,float size,Color ink,bool bold)
        {
            return Put(new Label{Text=value,ForeColor=ink,BackColor=Color.Transparent,TextAlign=ContentAlignment.MiddleLeft,
                Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular),UseMnemonic=false},parent,x,y,w,h);
        }
        Button Btn(string caption,int x,int y,int width,int height,Color bg,Color fg)
        {
            var b=Put(new Button{Text=caption,FlatStyle=FlatStyle.Flat,BackColor=bg,ForeColor=fg,
                Cursor=Cursors.Hand,Font=new Font("Microsoft YaHei UI",9.5F,FontStyle.Bold)},this,x,y,width,height);
            b.FlatAppearance.BorderSize=0;
            return b;
        }
        internal ConnectForm(bool f9,bool login,bool preview)
        {
            demo=preview;
            AutoScaleMode=AutoScaleMode.None;
            using(var g=CreateGraphics())zoom=g.DpiX/96f;
            Text=StartUp.Title;
            Icon=Program.LoadIcon();
            BackColor=Paper;
            Font=new Font("Microsoft YaHei UI",10F);
            ClientSize=new Size(D(550),D(605));
            StartPosition=FormStartPosition.CenterScreen;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=false;
            var header=Put(new Panel{BackColor=Navy},this,0,0,550,97);
            Put(new PictureBox{Image=Program.LoadIcon(64).ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom},header,24,18,58,58);
            Txt(header,StartUp.Title,96,13,330,40,17,Color.White,true);
            Txt(header,"Wuwa Tappo  /  Windows    ·    v1.1.0",98,51,400,28,10,Gold,false);
            Txt(this,"连接桌宠",24,112,120,28,11.5F,Navy,true);
            mode=Txt(this,"自动识别",150,112,375,28,9.5F,Muted,false);
            mode.TextAlign=ContentAlignment.MiddleRight;
            var info=Put(new Panel{BackColor=Color.White},this,24,148,502,80);
            status=Txt(info,"正在检查桌宠…",14,7,474,30,10,Navy,true);
            path=Txt(info,"",14,37,474,34,9.5F,Muted,false);
            path.AutoEllipsis=true;
            var choose=Btn("选择程序…",24,238,120,34,Color.FromArgb(223,232,243),Navy);
            choose.Click+=delegate{
                using(var dlg=new OpenFileDialog{Title="选择桌宠程序",Filter="桌宠程序 (WuwaTappo.exe)|WuwaTappo.exe",CheckFileExists=true,RestoreDirectory=true})
                {
                    if(dlg.ShowDialog(this)==DialogResult.OK){
                        if(!String.Equals(Path.GetFileName(dlg.FileName),"WuwaTappo.exe",StringComparison.OrdinalIgnoreCase)){
                            Program.Error("请选择 WuwaTappo.exe。");return;
                        }
                        TappoWindow.PreferredPath=dlg.FileName;Detect();
                    }
                }
            };
            var auto=Btn("改用自动识别",154,238,132,34,Color.FromArgb(223,232,243),Navy);
            auto.Click+=delegate{TappoWindow.PreferredPath="";Detect();};
            var refresh=Btn("重新检测",415,238,111,34,Color.FromArgb(223,232,243),Navy);
            refresh.Click+=delegate{Detect();};
            Txt(this,"请先在官方桌宠里确认账号。助手会为当前登录的账号开箱，",24,287,505,25,10,Navy,false);
            Txt(this,"每箱消耗 1000 计数。助手无需账号或密码。",24,312,505,25,10,Navy,false);
            Txt(this,"领取模式",24,349,220,28,11.5F,Navy,true);
            Put(new RadioButton{Text="仅显示时领取",Checked=!f9,ForeColor=Navy},this,26,381,170,28);
            Hotkey=Put(new RadioButton{Text="显示和隐藏时都领取",Checked=f9,ForeColor=Navy},this,207,381,310,28);
            Txt(this,"两种模式在桌宠显示时都会直接开箱。若要在隐藏时领取，",24,413,510,23,9,Muted,false);
            Txt(this,"请先确认 F9 能显示和隐藏桌宠，助手会短暂唤出再隐藏。",24,436,510,23,9,Muted,false);
            Login=Put(new CheckBox{Text="安装到 Program Files，并在当前 Windows 用户登录时启动",Checked=login,ForeColor=Navy},this,26,473,505,30);
            Txt(this,"不勾选安装选项时，助手仅在本次运行期间工作。",24,504,504,24,9,Muted,false);
            begin=Btn("开始自动领取",24,535,502,48,Gold,Navy);
            begin.Click+=delegate{
                if(demo)return;
                Detect();
                if(!begin.Enabled)return;
                DialogResult=DialogResult.OK; Close();
            };
            timer.Interval=2500;
            timer.Tick+=delegate{Detect();};
            if(!demo)timer.Start();
            Detect();
        }
        void Detect()
        {
            try{
                string reason="";
                string matched=demo?@"C:\Apps\WuwaTappo\WuwaTappo.exe":TappoWindow.FindPetPath(out reason);
                bool ok=matched.Length!=0;
                mode.Text=string.IsNullOrEmpty(TappoWindow.PreferredPath)?"自动识别":"仅匹配指定路径";
                status.Text=ok?"已识别 Wuwa Tappo   ·   "+(demo?"1.0.6":FileVersionInfo.GetVersionInfo(matched).ProductVersion):reason;
                status.ForeColor=ok?Good:Color.FromArgb(146,78,17);
                path.Text=ok?matched:string.IsNullOrEmpty(TappoWindow.PreferredPath)?"请先打开并登录官方桌宠，再点「重新检测」。":TappoWindow.PreferredPath;
                begin.Enabled=ok;
            }catch(Exception){status.Text="请重新检测桌宠";path.Text="";begin.Enabled=false;}
        }
        protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
    }
}
