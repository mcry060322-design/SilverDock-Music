using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SilverDock {
    // Reads only the player's Windows audio-session meter. No microphone or recording.
    public sealed class AudioRhythmMeter : IDisposable {
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator {}
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Devices {void EnumAudioEndpoints(int flow,int state,out Collection devices);}
        [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Collection {void GetCount(out uint count);void Item(uint index,out Device device);}
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Device {void Activate(ref Guid iid,int context,IntPtr parameters,[MarshalAs(UnmanagedType.IUnknown)] out object result);}
        [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Manager {
            void GetAudioSessionControl(IntPtr guid,uint flags,out IntPtr control);
            void GetSimpleAudioVolume(IntPtr guid,uint flags,out IntPtr volume);
            void GetSessionEnumerator(out Sessions sessions);
        }
        [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Sessions {void GetCount(out int count);void GetSession(int index,[MarshalAs(UnmanagedType.IUnknown)] out object session);}
        [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Control {
            void GetState(out int state);void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name,IntPtr context);
            void GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
            void SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path,IntPtr context);
            void GetGroupingParam(out Guid group);void SetGroupingParam(ref Guid group,IntPtr context);
            void RegisterAudioSessionNotification(IntPtr notification);void UnregisterAudioSessionNotification(IntPtr notification);
            void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
            void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
            void GetProcessId(out uint pid);
        }
        [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Meter {void GetPeakValue(out float peak);}
        readonly List<object> meters=new List<object>();
        DateTime nextScan=DateTime.MinValue;
        bool client;
        public int SessionCount {get{return meters.Count;}}
        public string LastError {get;private set;}
        static void Release(object value){if(value!=null&&Marshal.IsComObject(value))Marshal.ReleaseComObject(value);}
        void Scan(bool clientMode){
            Dispose();client=clientMode;nextScan=DateTime.UtcNow.AddSeconds(2);LastError="";
            var pids=new HashSet<uint>();
            if(clientMode){foreach(var process in Process.GetProcessesByName("cloudmusic")){using(process)pids.Add((uint)process.Id);}}
            else {using(var process=Process.GetCurrentProcess())pids.Add((uint)process.Id);}
            object enumerator=null;Collection devices=null;
            try {
                enumerator=new Enumerator();((Devices)enumerator).EnumAudioEndpoints(0,1,out devices);
                uint deviceCount;devices.GetCount(out deviceCount);
                for(uint d=0;d<deviceCount;d++){
                    Device device=null;object manager=null;Sessions sessions=null;
                    try {
                        devices.Item(d,out device);Guid iid=typeof(Manager).GUID;device.Activate(ref iid,23,IntPtr.Zero,out manager);
                        ((Manager)manager).GetSessionEnumerator(out sessions);int count;sessions.GetCount(out count);
                        for(int i=0;i<count;i++){
                            object session=null;
                            try {
                                sessions.GetSession(i,out session);uint pid;((Control)session).GetProcessId(out pid);
                                if(pids.Contains(pid)){var meter=(Meter)session;meters.Add(meter);session=null;}
                            }catch(Exception ex){LastError=ex.Message;}finally {Release(session);}
                        }
                    }catch(Exception ex){LastError=ex.Message;}finally {Release(sessions);Release(manager);Release(device);}
                }
            }catch(Exception ex){LastError=ex.Message;}finally {Release(devices);Release(enumerator);}
        }
        public double ReadPeak(bool clientMode){
            if(client!=clientMode||DateTime.UtcNow>=nextScan)Scan(clientMode);
            double peak=0;
            foreach(object item in meters){try {float value;((Meter)item).GetPeakValue(out value);if(!Single.IsNaN(value))peak=Math.Max(peak,value);}catch{nextScan=DateTime.MinValue;}}
            return Math.Max(0,Math.Min(1,peak));
        }
        public void Dispose(){foreach(object meter in meters)Release(meter);meters.Clear();}
    }
}

