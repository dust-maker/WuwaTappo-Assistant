using System;
using System.IO;
using System.Security.Principal;
using System.Windows.Forms;

namespace TappoChest
{
    // Portable by default. Optional logon uses a fixed, administrator-owned
    // program directory and a task restricted to the current interactive user.
    internal static class StartUp
    {
        internal const string Title="Tappo 宝箱助手";
        internal const string Exe="TappoChestHelper.exe";
        static readonly string Sid=WindowsIdentity.GetCurrent().User.Value;
        static readonly string BaseDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"TappoAssistant");
        internal static readonly string Home=Path.Combine(BaseDir,Sid);
        static readonly string Target=Path.Combine(Home,Exe);
        static readonly string Options=Path.Combine(Home,"options.txt");
        static readonly string TaskName="TappoAssistant-"+Sid;
        internal static bool Installed {get{return String.Equals(Application.ExecutablePath,Target,StringComparison.OrdinalIgnoreCase);}}
        static dynamic Scheduler()
        {
            dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            service.Connect();
            return service;
        }
        internal static bool Enabled()
        {
            try{return (bool)Scheduler().GetFolder(@"\").GetTask(TaskName).Enabled;}
            catch(FileNotFoundException){return false;}
            catch(System.Runtime.InteropServices.COMException e) {
                if(e.ErrorCode==unchecked((int)0x80070002))return false;
                throw;
            }
        }

        static void SafeFolder(string folder)
        {
            Directory.CreateDirectory(folder);
            if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("不能使用重定向的安装目录。");
            var owner=new DirectoryInfo(folder).GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            if(owner==null || !(owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) ||
                owner.IsWellKnown(WellKnownSidType.LocalSystemSid)))
                throw new IOException("安装目录所有者异常。");
        }
        static void VerifyFolder()
        {
            SafeFolder(BaseDir);SafeFolder(Home);
            foreach(string name in new[]{Exe,"options.txt","timers.txt","助手日志.txt"})
            {
                string path=Path.Combine(Home,name);
                if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("安装目录内有重定向文件。");
            }
        }
        internal static bool Load(out bool hidden, out string selected)
        {
            hidden=false;selected="";
            if(!Directory.Exists(Home) || !File.Exists(Options))return false;
            VerifyFolder();
            if(new FileInfo(Options).Length>65536)return false;
            string[] rows=File.ReadAllLines(Options);
            if(rows.Length!=2 || (rows[0]!="F9" && rows[0]!="visible"))return false;
            hidden=rows[0]=="F9";selected=rows[1]=="auto"?"":rows[1];
            return !string.IsNullOrWhiteSpace(rows[1]);
        }
        internal static void Save(bool hidden)
        {
            VerifyFolder();
            File.WriteAllLines(Options,new[]{hidden?"F9":"visible",string.IsNullOrEmpty(TappoWindow.PreferredPath)?"auto":TappoWindow.PreferredPath});
        }
        internal static void Set(bool enabled,bool hidden)
        {
            if(!enabled)
            {
                if(Enabled())Scheduler().GetFolder(@"\").DeleteTask(TaskName,0);
                if(Directory.Exists(Home)) {
                    VerifyFolder();
                    if(File.Exists(Options))File.Delete(Options);
                }
                return;
            }
            VerifyFolder();
            if(!Installed)File.Copy(Application.ExecutablePath,Target,true);
            Save(hidden);
            dynamic service=Scheduler();
            dynamic task=service.NewTask(0);
            string account=WindowsIdentity.GetCurrent().Name;
            task.RegistrationInfo.Description="Tappo 宝箱助手，仅在当前用户登录时启动。";
            task.Principal.UserId=account;
            task.Principal.LogonType=3;
            task.Principal.RunLevel=1;
            task.Settings.Enabled=true;
            task.Settings.ExecutionTimeLimit="PT0S";
            task.Settings.DisallowStartIfOnBatteries=false;
            task.Settings.StopIfGoingOnBatteries=false;
            task.Settings.MultipleInstances=2;
            task.Settings.AllowDemandStart=true;
            dynamic trigger=task.Triggers.Create(9);
            trigger.UserId=account;
            trigger.Enabled=true;
            dynamic action=task.Actions.Create(0);
            action.Path=Target;
            action.WorkingDirectory=Home;
            action.Arguments="--tray";
            service.GetFolder(@"\").RegisterTaskDefinition(TaskName,task,6,account,null,3,null);
        }
    }
}
