using System;
using System.Threading;
using System.Runtime.InteropServices;
using System.Text;

namespace TappoChest
{
    // F9 is the user-confirmed global shortcut in this installation.
    // Refuse to send it when the shortcut is not registered or ambiguous.
    internal static class PetHotkey
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Input
        {
            public uint type;
            public InputValue value;
        }
        [StructLayout(LayoutKind.Explicit)]
        struct InputValue
        {
            [FieldOffset(0)] public MouseSize layout;
            [FieldOffset(0)] public Key keyboard;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct MouseSize { public int x, y; public uint data, flags, time; public UIntPtr info; }
        [StructLayout(LayoutKind.Sequential)]
        struct Key { public ushort code, scan; public uint flags, time; public UIntPtr info; }
        [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint n,Input[] data,int bytes);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int v);
        [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint v);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
        [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr obj, int index, StringBuilder value, int bytes, out int needed);

        static bool IsRegistered()
        {
            const int id = 0x337A;
            if(!RegisterHotKey(IntPtr.Zero,id,0x4000,0x78)) return Marshal.GetLastWin32Error()==1409;
            UnregisterHotKey(IntPtr.Zero,id);
            return false;
        }

        internal static bool DesktopReady()
        {
            IntPtr desktop=OpenInputDesktop(0,false,1);
            if(desktop==IntPtr.Zero)return false;
            try {
                int needed;
                var s=new StringBuilder(128);
                return GetUserObjectInformation(desktop,2,s,256,out needed)
                    && String.Equals(s.ToString(),"Default",StringComparison.OrdinalIgnoreCase);
            }
            finally { CloseDesktop(desktop); }
        }

        static bool IdleModifiers()
        {
            foreach(int v in new[]{0x10,0x11,0x12,0x5b,0x5c,0x78,1,2,4})
                if (GetAsyncKeyState(v)<0)return false;
            return true;
        }

        internal static bool Toggle(IntPtr main, int expected)
        {
            if(!DesktopReady() || !IdleModifiers() || !IsRegistered())return false;
            if(TappoWindow.PetVisibility(main)!=expected || !IdleModifiers())return false;
            var keys=new Input[2];
            for(int i=0;i<2;i++)
            {
                keys[i].type=1;
                keys[i].value.keyboard.code=0x78;
                keys[i].value.keyboard.scan=0x43;
                keys[i].value.keyboard.flags=(uint)(i*2);
            }
            uint sent=SendInput(2,keys,Marshal.SizeOf(typeof(Input)));
            if(sent==1)SendInput(1,new[]{keys[1]},Marshal.SizeOf(typeof(Input)));
            return sent>0;
        }

        internal static bool Restore(IntPtr main)
        {
            // Never toggle again once a key pair was sent. Wait for acknowledgement.
            for(int i=0;i<40;i++)
            {
                int value=TappoWindow.PetVisibility(main);
                if(value==0)return true;
                if(value==1 && Toggle(main,1))
                {
                    for(int j=0;j<30;j++)
                    {
                        Thread.Sleep(80);
                        if(TappoWindow.PetVisibility(main)==0)return true;
                    }
                    return false;
                }
                Thread.Sleep(100);
            }
            return false;
        }
    }
}
