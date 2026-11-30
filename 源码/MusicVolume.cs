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
        bool musicVolumeChanged;
        bool CanAdjustMusicVolume {
            get{
                string source=config.Widgets.MusicSource;
                return source=="local" || source=="liked" || source=="recommend";
            }
        }
        bool UsesMusicVolume {get{return CanAdjustMusicVolume && config.Widgets.MusicOnlyVolume;}}

        void AddVolumeTargetMenu(ContextMenu menu) {
            var target=new MenuItem {Header="半圆音量调节对象"};
            var music=new MenuItem {Header="仅调音乐音量",IsCheckable=true};
            var system=new MenuItem {Header="系统音量",IsCheckable=true};
            target.Items.Add(music);
            target.Items.Add(system);
            menu.Items.Add(target);
            music.Click+=delegate {SelectVolumeTarget(true);};
            system.Click+=delegate {SelectVolumeTarget(false);};
            menu.Opened+=delegate {
                music.IsEnabled=CanAdjustMusicVolume;
                music.IsChecked=UsesMusicVolume;
                system.IsChecked=!UsesMusicVolume;
                target.Header=CanAdjustMusicVolume?"半圆音量调节对象":"半圆音量调节对象（网易云客户端）";
            };
        }
        void SelectVolumeTarget(bool musicOnly) {
            if(!CanAdjustMusicVolume || config.Widgets.MusicOnlyVolume==musicOnly)return;
            config.Widgets.MusicOnlyVolume=musicOnly;
            Save();
            RefreshOrbitVolume();
        }
        void SetOrbitVolume(double value) {
            if(Double.IsNaN(value)||Double.IsInfinity(value))return;
            if(UsesMusicVolume) {
                var settings=config.Widgets;
                double gain=Math.Round(Math.Max(0,Math.Min(1,value))*100)/100;
                if(settings.MusicVolume!=gain){
                    settings.MusicVolume=gain;
                    if(directPlayer!=null)directPlayer.Volume=gain;
                    if(localPlayer!=null)localPlayer.Volume=gain;
                    musicVolumeChanged=true;
                    if(musicOrbit==null||!musicOrbit.IsMouseCaptured)SaveMusicVolumeIfChanged();
                }
            }else{
                double actual;bool muted;
                DesktopVolume.Access(value,out actual,out muted);
            }
            RefreshOrbitVolume();
        }
        void SaveMusicVolumeIfChanged() {
            if(!musicVolumeChanged)return;
            Save();
            musicVolumeChanged=false;
        }
        void RefreshOrbitVolume() {
            if(musicOrbit==null)return;
            bool music=UsesMusicVolume;
            double value=config.Widgets.MusicVolume;
            bool mute=value==0;
            bool available=music || DesktopVolume.Access(null,out value,out mute);
            string target=music?"音乐音量":"系统音量";
            musicOrbit.Fraction=mute?0:value;
            musicOrbit.CanSeek=available;
            SetMusicToolTip(musicOrbit,available?target+" · "+(mute?"静音":Math.Round(value*100)+"%")+"（点击或拖动半圆调节）":"未找到声音输出设备");
            if(musicLogoButton!=null){
                System.Windows.Automation.AutomationProperties.SetName(musicLogoButton,"展开或收起"+target);
                SetMusicToolTip(musicLogoButton,"点击调节"+target+"，右键可选择音量调节对象、皮肤或移动组件");
            }
            musicOrbit.InvalidateVisual();
        }
        void AddVolumeControl() {
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(700)};
            timer.Tick+=delegate {if(musicWidget.IsVisible)RefreshOrbitVolume();};
            musicWidget.Closed+=delegate {timer.Stop();SaveMusicVolumeIfChanged();};
            RefreshOrbitVolume();timer.Start();
        }
    }
}
