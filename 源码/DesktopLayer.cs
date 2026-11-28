using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace SilverDock {
    static class DesktopLayer {
        delegate bool EnumProc(IntPtr hwnd,IntPtr data);
        [StructLayout(LayoutKind.Sequential)]public struct POINT {public int X,Y;}
        [StructLayout(LayoutKind.Sequential)]struct RECT {public int Left,Top,Right,Bottom;}
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string name,string title);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string name,string title);
        [DllImport("user32.dll")]static extern bool EnumWindows(EnumProc callback,IntPtr data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,StringBuilder text,int count);
        [DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint msg,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);
        [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SetParent(IntPtr child,IntPtr parent);
        [DllImport("user32.dll")]public static extern IntPtr GetParent(IntPtr child);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out RECT rect);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
        [DllImport("user32.dll")]public static extern bool GetCursorPos(out POINT point);
        [DllImport("user32.dll")]static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")]static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr hwnd,int command);
        [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr hwnd,uint command);
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);
        [DllImport("user32.dll")]static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hwnd);
        [DllImport("user32.dll")]static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")]static extern bool AreDpiAwarenessContextsEqual(IntPtr a,IntPtr b);
        public static void ConfigureDpi(){try{IntPtr shell=FindWindow("Progman",null);if(shell!=IntPtr.Zero)SetProcessDpiAwarenessContext(GetWindowDpiAwarenessContext(shell));}catch{}}
        public static void KeepDockAboveApps(Window window){IntPtr hwnd=new WindowInteropHelper(window).Handle;if(hwnd!=IntPtr.Zero)SetWindowPos(hwnd,new IntPtr(-1),0,0,0,0,0x13);}
        public static void Resize(Window window,double dpi){IntPtr hwnd=new WindowInteropHelper(window).Handle;if(hwnd!=IntPtr.Zero)SetWindowPos(hwnd,IntPtr.Zero,0,0,(int)Math.Ceiling(window.Width*dpi),(int)Math.Ceiling(window.Height*dpi),0x16);}
        public static IntPtr Host;
        static IntPtr FindHost(){
            if(Host!=IntPtr.Zero && IsWindow(Host))return Host;
            IntPtr progman=FindWindow("Progman",null),result;
            if(progman!=IntPtr.Zero)SendMessageTimeout(progman,0x052C,IntPtr.Zero,IntPtr.Zero,2,1000,out result);
            IntPtr host=IntPtr.Zero,iconHost=IntPtr.Zero;
            EnumWindows(delegate(IntPtr hwnd,IntPtr data){
                if(FindWindowEx(hwnd,IntPtr.Zero,"SHELLDLL_DefView",null)!=IntPtr.Zero){
                    iconHost=hwnd;host=FindWindowEx(IntPtr.Zero,hwnd,"WorkerW",null);
                }return true;
            },IntPtr.Zero);
            Host=host!=IntPtr.Zero?host:iconHost!=IntPtr.Zero?iconHost:progman;return Host;
        }
        public static bool Attach(Window window,double dpi){
            IntPtr hwnd=new WindowInteropHelper(window).Handle;if(hwnd==IntPtr.Zero)return false;
            // Keep an independent compositor surface above wallpaper. Parenting under Progman
            // can hide layered WPF content behind dynamic-wallpaper renderers.
            int style=Native.GetWindowLong(hwnd,-16);
            if((style&0x40000000)!=0)SetParent(hwnd,IntPtr.Zero);
            Native.SetWindowLong(hwnd,-16,(style&~0x40000000)|unchecked((int)0x80000000));
            Native.SetWindowLong(hwnd,-20,(Native.GetWindowLong(hwnd,-20)&~0x00040000)|0x08000080);
            SetWindowPos(hwnd,new IntPtr(-2),(int)Math.Round(window.Left*dpi),(int)Math.Round(window.Top*dpi),0,0,0x0231);
            MaintainDesktopBand(window);return IsWindowVisible(hwnd);
        }
        static bool IsWorkWindow(IntPtr hwnd,uint ownPid){
            if(!IsWindowVisible(hwnd)||IsIconic(hwnd)||GetWindow(hwnd,4)!=IntPtr.Zero)return false;
            uint pid;GetWindowThreadProcessId(hwnd,out pid);if(pid==ownPid)return false;
            int ext=Native.GetWindowLong(hwnd,-20);if((ext&0x88)!=0)return false;
            string name=Class(hwnd);if(name=="Progman"||name=="WorkerW"||name=="Shell_TrayWnd"||name=="Shell_SecondaryTrayWnd")return false;
            int cloaked;if(DwmGetWindowAttribute(hwnd,14,out cloaked,sizeof(int))==0 && cloaked!=0)return false;
            RECT rect;return GetWindowRect(hwnd,out rect)&&rect.Right-rect.Left>80&&rect.Bottom-rect.Top>40;
        }
        public static void MaintainDesktopBand(Window window){
            IntPtr hwnd=new WindowInteropHelper(window).Handle;if(hwnd==IntPtr.Zero)return;
            if(IsIconic(hwnd))ShowWindow(hwnd,4);else if(!IsWindowVisible(hwnd))ShowWindow(hwnd,8);
            uint ownPid;GetWindowThreadProcessId(hwnd,out ownPid);IntPtr after=new IntPtr(-2);
            EnumWindows(delegate(IntPtr candidate,IntPtr data){if(IsWorkWindow(candidate,ownPid))after=candidate;return true;},IntPtr.Zero);
            SetWindowPos(hwnd,after,0,0,0,0,0x0213);
        }
        public static string BandStatus(Window window){
            IntPtr hwnd=new WindowInteropHelper(window).Handle;uint ownPid;GetWindowThreadProcessId(hwnd,out ownPid);
            bool seen=false,allAppsAbove=true,aboveDesktop=true;
            EnumWindows(delegate(IntPtr candidate,IntPtr data){if(candidate==hwnd){seen=true;return true;}
                if(seen&&IsWorkWindow(candidate,ownPid))allAppsAbove=false;
                string name=Class(candidate);if(!seen&&IsWindowVisible(candidate)&&(name=="Progman"||name=="WorkerW"))aboveDesktop=false;
                return true;},IntPtr.Zero);
            return "visible="+IsWindowVisible(hwnd)+" appsAbove="+allAppsAbove+" wallpaperBelow="+aboveDesktop+" noActivate="+((Native.GetWindowLong(hwnd,-20)&0x08000000)!=0);
        }
        public static void Detach(Window window,double x,double y,double dpi){
            IntPtr hwnd=new WindowInteropHelper(window).Handle;if(hwnd==IntPtr.Zero)return;
            SetParent(hwnd,IntPtr.Zero);
            int style=Native.GetWindowLong(hwnd,-16);Native.SetWindowLong(hwnd,-16,(style & ~0x40000000)|unchecked((int)0x80000000));
            int extended=Native.GetWindowLong(hwnd,-20)&~0x08000000;
            if(Environment.GetCommandLineArgs().Length>1 && Array.IndexOf(Environment.GetCommandLineArgs(),"--inspect")>=0)extended=(extended&~0x80)|0x00040000;
            Native.SetWindowLong(hwnd,-20,extended);
            SetWindowPos(hwnd,new IntPtr(-1),(int)Math.Round(x*dpi),(int)Math.Round(y*dpi),0,0,0x0031);
        }
        public static string Class(IntPtr hwnd){var text=new StringBuilder(128);GetClassName(hwnd,text,text.Capacity);return text.ToString();}
        public static void Log(Window window,string mode){
            try {IntPtr hwnd=new WindowInteropHelper(window).Handle;IntPtr parent=GetParent(hwnd);
                string path=Path.Combine(MusicPaths.Data,"desktop-layer.log");
                RECT rect;GetWindowRect(hwnd,out rect);
                File.AppendAllText(path,DateTime.Now.ToString("HH:mm:ss")+" "+window.Title+" "+mode+" parent="+Class(parent)+"("+parent+") dpiMatch="+AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(hwnd),GetWindowDpiAwarenessContext(parent))+" bounds="+rect.Left+","+rect.Top+","+rect.Right+","+rect.Bottom+Environment.NewLine);
            }catch{}
        }
    }
}
