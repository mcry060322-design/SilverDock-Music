using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SilverDock {
    // Core Audio controls the same output endpoint as the Windows volume control.
    static class DesktopVolume {
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator {}
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Devices {
            void EnumAudioEndpoints(int flow,int mask,out IntPtr devices);
            void GetDefaultAudioEndpoint(int flow,int role,out Device device);
        }
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Device {void Activate(ref Guid iid,int context,IntPtr parameters,[MarshalAs(UnmanagedType.IUnknown)] out object result);}
        [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Endpoint {
            void RegisterControlChangeNotify(IntPtr client);void UnregisterControlChangeNotify(IntPtr client);
            void GetChannelCount(out uint count);void SetMasterVolumeLevel(float level,ref Guid context);
            void SetMasterVolumeLevelScalar(float level,ref Guid context);void GetMasterVolumeLevel(out float level);
            void GetMasterVolumeLevelScalar(out float level);void SetChannelVolumeLevel(uint channel,float level,ref Guid context);
            void SetChannelVolumeLevelScalar(uint channel,float level,ref Guid context);void GetChannelVolumeLevel(uint channel,out float level);
            void GetChannelVolumeLevelScalar(uint channel,out float level);void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute,ref Guid context);
            void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }
        public static bool Access(double? value,out double level,out bool muted) {
            object enumerator=null,endpoint=null;Device device=null;level=0;muted=false;
            try {
                enumerator=new Enumerator();((Devices)enumerator).GetDefaultAudioEndpoint(0,0,out device);
                Guid iid=typeof(Endpoint).GUID;device.Activate(ref iid,23,IntPtr.Zero,out endpoint);
                var volume=(Endpoint)endpoint;Guid context=Guid.Empty;
                if(value.HasValue){volume.SetMasterVolumeLevelScalar((float)Math.Max(0,Math.Min(1,value.Value)),ref context);volume.SetMute(value.Value<=0,ref context);}
                float scalar;volume.GetMasterVolumeLevelScalar(out scalar);volume.GetMute(out muted);level=scalar;return true;
            }catch{return false;}
            finally {if(endpoint!=null)Marshal.ReleaseComObject(endpoint);if(device!=null)Marshal.ReleaseComObject(device);if(enumerator!=null)Marshal.ReleaseComObject(enumerator);}
        }
    }
    public partial class DockWindow {
        void AddVolumeControl() {
            Action refresh=delegate {
                double value;bool mute;bool available=DesktopVolume.Access(null,out value,out mute);
                if(musicOrbit!=null){
                    musicOrbit.Fraction=mute?0:value;musicOrbit.CanSeek=available;
                    SetMusicToolTip(musicOrbit,available?"系统音量 · "+(mute?"静音":Math.Round(value*100)+"%")+"（点击或拖动半圆调节）":"未找到声音输出设备");
                    musicOrbit.InvalidateVisual();
                }
            };
            refreshMusicVolume=refresh;
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(700)};
            timer.Tick+=delegate {if(musicWidget.IsVisible)refresh();};
            musicWidget.Closed+=delegate {timer.Stop();};refresh();timer.Start();
        }
    }
}
