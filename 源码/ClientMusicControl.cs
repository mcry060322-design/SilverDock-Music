using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace SilverDock {
    // NetEase versions without an SMTC session still register these global shortcuts.
    static class ClientMusicControl {
        delegate bool EnumProc(IntPtr hwnd,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback,IntPtr data);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int count);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Input[] inputs,int size);
        [StructLayout(LayoutKind.Sequential)] struct MouseInput {public int X,Y;public uint Data,Flags,Time;public UIntPtr Extra;}
        [StructLayout(LayoutKind.Sequential)] struct KeyboardInput {public ushort Key,Scan;public uint Flags,Time;public UIntPtr Extra;}
        [StructLayout(LayoutKind.Explicit)] struct InputUnion {[FieldOffset(0)]public MouseInput Mouse;[FieldOffset(0)]public KeyboardInput Keyboard;}
        [StructLayout(LayoutKind.Sequential)] struct Input {public uint Type;public InputUnion Data;}
        public static string CurrentTitle(out bool running){
            var ids=new HashSet<uint>();
            foreach(var process in Process.GetProcessesByName("cloudmusic"))using(process)ids.Add((uint)process.Id);
            running=ids.Count>0;string result="";
            if(!running)return result;
            EnumWindows(delegate(IntPtr hwnd,IntPtr data){uint pid;GetWindowThreadProcessId(hwnd,out pid);
                if(!ids.Contains(pid)||!IsWindowVisible(hwnd))return true;
                var text=new StringBuilder(1024);GetWindowText(hwnd,text,text.Capacity);string title=text.ToString();
                if(title.Contains(" - ")){result=title;return false;}return true;
            },IntPtr.Zero);return result;
        }
        public static string[] SplitTitle(string title){int split=(title??"").LastIndexOf(" - ",StringComparison.Ordinal);return split>0?new[]{title.Substring(0,split),title.Substring(split+3)}:new[]{"",""};}
        public static bool Send(string command){
            bool running;CurrentTitle(out running);if(!running)return false;
            // Never release modifiers the user is currently holding.
            foreach(int key in new[]{0x10,0x11,0x12,0x5B,0x5C})if((GetAsyncKeyState(key)&0x8000)!=0)return false;
            ushort action=command=="previous"?(ushort)0x25:command=="next"?(ushort)0x27:(ushort)0x50;
            ushort[] keys={0x11,0x12,action,action,0x12,0x11};var inputs=new Input[keys.Length];
            for(int i=0;i<inputs.Length;i++)inputs[i]=new Input {Type=1,Data=new InputUnion {Keyboard=new KeyboardInput {Key=keys[i],Flags=i>=3?2u:0u}}};
            return SendInput((uint)inputs.Length,inputs,Marshal.SizeOf(typeof(Input)))==inputs.Length;
        }
    }
}
