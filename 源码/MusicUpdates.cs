using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SilverDock {
    internal sealed class MusicUpdateWindow : Window {
        readonly TextBlock message;
        readonly Button action,close;
        readonly ProgressBar bar;
        Action selected;
        internal bool HandingOff;

        internal MusicUpdateWindow(bool activate) {
            Title="SilverDock Music · 软件更新";
            Width=390;SizeToContent=SizeToContent.Height;ResizeMode=ResizeMode.NoResize;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;ShowActivated=activate;
            var panel=new StackPanel {Margin=new Thickness(20)};
            message=new TextBlock {TextWrapping=TextWrapping.Wrap,FontSize=15,MaxHeight=160};
            bar=new ProgressBar {Height=7,Minimum=0,Maximum=100,Margin=new Thickness(0,14,0,0),Visibility=Visibility.Collapsed};
            var buttons=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,18,0,0)};
            action=new Button{Padding=new Thickness(14,5,14,5),MinWidth=82,Margin=new Thickness(0,0,8,0)};
            close=new Button{Padding=new Thickness(14,5,14,5),MinWidth=68};
            action.Click+=delegate{if(selected!=null)selected();};
            close.Click+=delegate{Close();};
            buttons.Children.Add(action);buttons.Children.Add(close);
            panel.Children.Add(message);panel.Children.Add(bar);panel.Children.Add(buttons);Content=panel;
            Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(HandingOff)e.Cancel=true;};
        }
        internal void Display(string text,string button,Action click,string dismiss) {
            message.Text=text;selected=click;
            action.Content=button;action.Visibility=click==null?Visibility.Collapsed:Visibility.Visible;
            close.Content=dismiss;close.IsEnabled=!HandingOff;
            bar.Visibility=Visibility.Collapsed;
        }
        internal void Progress(int percent) {
            bar.Visibility=Visibility.Visible;bar.Value=percent;
        }
    }

    public partial class DockWindow {
        readonly DispatcherTimer updateTimer=new DispatcherTimer();
        MusicUpdateWindow updateWindow;
        CancellationTokenSource updateRequest;
        Version postponedVersion;

        void StartUpdateChecks() {
            updateTimer.Interval=TimeSpan.FromSeconds(5);
            updateTimer.Tick+=delegate{
                updateTimer.Interval=TimeSpan.FromHours(8);
                if(updateWindow==null && updateRequest==null)CheckForMusicUpdate(false);
            };
            updateTimer.Start();
            string error=Path.Combine(MusicPaths.Data,"update-error.txt");
            try{
                if(File.Exists(error)){
                    string detail=File.ReadAllText(error);
                    ShowUpdateWindow(true).Display("上次更新未完成。\n"+detail,"重新检查",delegate {CheckForMusicUpdate(true);},"关闭");
                    File.Delete(error);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        MusicUpdateWindow ShowUpdateWindow(bool activate) {
            if(updateWindow!=null){
                if(activate){if(updateWindow.WindowState==WindowState.Minimized)updateWindow.WindowState=WindowState.Normal;updateWindow.Activate();}
                return updateWindow;
            }
            var window=new MusicUpdateWindow(activate);
            updateWindow=window;
            window.Closed+=delegate{
                updateWindow=null;
                if(updateRequest!=null)updateRequest.Cancel();
            };
            window.Show();
            return window;
        }
        async void CheckForMusicUpdate(bool manual) {
            if(WidgetClosing)return;
            if(updateRequest!=null || (manual && updateWindow!=null && updateWindow.HandingOff)){
                if(manual){
                    if(updateWindow==null)ShowUpdateWindow(true).Display("正在检查更新…",null,null,"关闭");
                    else ShowUpdateWindow(true);
                }
                return;
            }
            if(manual)ShowUpdateWindow(true).Display("正在检查更新…",null,null,"关闭");
            var request=new CancellationTokenSource(TimeSpan.FromSeconds(20));
            updateRequest=request;
            try{
                MusicRelease release=await UpdateClient.Check(request.Token);
                if(WidgetClosing || (manual && updateWindow==null))return;
                if(release==null){
                    if(updateWindow!=null)updateWindow.Display("当前版本 "+UpdateClient.Installed+"，已是最新版本。",null,null,"关闭");
                }else if(updateWindow!=null || manual || !release.Version.Equals(postponedVersion)){
                    var window=ShowUpdateWindow(manual);
                    postponedVersion=release.Version;
                    window.Display("发现新版本 "+release.Version+"（当前 "+UpdateClient.Installed+"）。\n\n下载完成后将重启音乐组件。设置和登录信息会保留。",
                        "立即更新",delegate {InstallMusicUpdate(release);},"稍后");
                }
            }catch(Exception ex){
                if(!WidgetClosing && updateWindow!=null)
                    updateWindow.Display("暂时无法检查更新。\n"+(request.IsCancellationRequested?"请求超时，请稍后重试。":ex.Message),
                        "重试",delegate {CheckForMusicUpdate(true);},"关闭");
            }finally{
                updateRequest=null;request.Dispose();
            }
        }
        async void InstallMusicUpdate(MusicRelease release) {
            if(updateRequest!=null || updateWindow==null || WidgetClosing)return;
            var window=updateWindow;
            var request=new CancellationTokenSource(TimeSpan.FromMinutes(12));
            updateRequest=request;
            string work=null;
            try{
                window.Display("正在下载 "+release.Version+"（"+Math.Ceiling(release.Size/1048576.0)+" MB）…",null,null,"取消下载");
                window.Progress(0);
                work=UpdateClient.NewWorkDirectory();
                var progress=new Progress<int>(value=>{if(updateWindow==window && !window.HandingOff)window.Progress(value);});
                await UpdateClient.Download(release,Path.Combine(work,"release.zip"),progress,request.Token);
                request.Token.ThrowIfCancellationRequested();
                if(updateWindow!=window || WidgetClosing)return;
                window.HandingOff=true;
                window.Display("下载校验通过，正在准备安装。组件将自动重新打开。",null,null,"准备安装");
                Save();
                await UpdateClient.StartInstaller(release,work);
                work=null; // The helper owns cleanup and restart after the ready signal.
                window.HandingOff=false;
                ExitPlayer();
            }catch(Exception ex){
                window.HandingOff=false;
                if(!WidgetClosing && updateWindow==window)
                    window.Display("更新未完成，当前版本仍可使用。\n"+(request.IsCancellationRequested?"下载超时，请重试。":ex.Message),
                        "重新更新",delegate{InstallMusicUpdate(release);},"关闭");
            }finally{
                updateRequest=null;request.Dispose();
                UpdateClient.DiscardDownload(work);
            }
        }
        void StopUpdateChecks() {
            updateTimer.Stop();
            if(updateRequest!=null)updateRequest.Cancel();
            if(updateWindow!=null){updateWindow.HandingOff=false;updateWindow.Close();}
        }
        void OpenUpdateCheck(){
            if(updateWindow!=null){ShowUpdateWindow(true);return;}
            CheckForMusicUpdate(true);
        }
    }
}
