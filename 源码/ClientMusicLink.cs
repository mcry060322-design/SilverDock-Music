using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace SilverDock {
    static class ClientMusicLink {
        [ComImport,Guid("2e941141-7f97-4756-ba1d-9decde894a3d"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]interface IActivationManager {
            [PreserveSig]int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)]string app,[MarshalAs(UnmanagedType.LPWStr)]string arguments,uint options,out uint pid);
            [PreserveSig]int ActivateForFile(IntPtr items,[MarshalAs(UnmanagedType.LPWStr)]string verb,out uint pid);
            [PreserveSig]int ActivateForProtocol(IntPtr items,out uint pid);
        }
        const int Port=19263;
        static ClientWebSocket socket;
        static SemaphoreSlim gate=new SemaphoreSlim(1,1);
        static DateTime reconnectAfter;
        static int serial;
        static string exePath;
        static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
        static async Task<bool> Connect(){
            if(socket!=null&&socket.State==WebSocketState.Open)return true;
            if(DateTime.UtcNow<reconnectAfter)return false;
            reconnectAfter=DateTime.UtcNow.AddSeconds(3);
            try{
                var request=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:"+Port+"/json/list");request.Proxy=null;request.Timeout=1000;
                string body=await Task.Factory.StartNew(delegate{using(var response=request.GetResponse())using(var reader=new StreamReader(response.GetResponseStream()))return reader.ReadToEnd();});
                var targets=Json.DeserializeObject(body) as IEnumerable;if(targets==null)return false;
                foreach(var value in targets){var target=value as Dictionary<string,object>;if(target==null)continue;
                    string url=WidgetHttp.Text(target,"url"),endpoint=WidgetHttp.Text(target,"webSocketDebuggerUrl");
                    if(WidgetHttp.Text(target,"type")!="page"||!url.ToLowerInvariant().Contains("app.html"))continue;
                    Uri uri;if(!Uri.TryCreate(endpoint,UriKind.Absolute,out uri)||!(uri.Host=="127.0.0.1"||uri.Host=="localhost")||uri.Port!=Port)continue;
                    Reset();socket=new ClientWebSocket();using(var cancel=new CancellationTokenSource(2000))await socket.ConnectAsync(uri,cancel.Token);return true;
                }
            }catch{Reset();}return false;
        }
        static void Reset(){if(socket!=null){socket.Abort();socket.Dispose();socket=null;}}
        static async Task<Dictionary<string,object>> Command(string method,object parameters){
            await gate.WaitAsync();
            try{
                if(!await Connect())return null;
                int id=++serial;var bytes=Encoding.UTF8.GetBytes(Json.Serialize(new{id=id,method=method,@params=parameters}));
                using(var cancel=new CancellationTokenSource(2500)){
                    await socket.SendAsync(new ArraySegment<byte>(bytes),WebSocketMessageType.Text,true,cancel.Token);
                    var buffer=new byte[8192];
                    while(true){using(var output=new MemoryStream()){
                        WebSocketReceiveResult fragment;
                        do{fragment=await socket.ReceiveAsync(new ArraySegment<byte>(buffer),cancel.Token);if(fragment.MessageType==WebSocketMessageType.Close)throw new IOException("Client disconnected");output.Write(buffer,0,fragment.Count);if(output.Length>1048576)throw new IOException("Client response too large");}while(!fragment.EndOfMessage);
                        var response=Json.Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(output.ToArray()));
                        if(!response.ContainsKey("id")||Convert.ToInt32(response["id"])!=id)continue;
                        object nested;if(!response.TryGetValue("result",out nested))return null;
                        return nested as Dictionary<string,object>;
                    }}
                }
            }catch{Reset();return null;}finally{gate.Release();}
        }
        public static async Task<object> Evaluate(string expression){var envelope=await Command("Runtime.evaluate",new{expression=expression,returnByValue=true,awaitPromise=true});if(envelope==null||envelope.ContainsKey("exceptionDetails")||!envelope.ContainsKey("result"))return null;var result=envelope["result"] as Dictionary<string,object>;return result!=null&&result.ContainsKey("value")?result["value"]:null;}
        public static async Task<bool> Seek(double seconds,string title,double duration){
            string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"服务","网易云","client-seek.js");
            if(!File.Exists(path))return false;
            var result=await Evaluate("("+File.ReadAllText(path)+")("+Json.Serialize(new{seconds=seconds,title=title,duration=duration})+")") as Dictionary<string,object>;
            if(result==null||!result.ContainsKey("ok")||!(bool)result["ok"])return false;
            await Task.Delay(600);var state=await Read();
            return state!=null&&WidgetHttp.Text(state,"title")==title&&Math.Abs(Convert.ToDouble(state["position"])-seconds)<4;
        }
        public static async Task<Dictionary<string,object>> Read(){
            string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"服务","网易云","client-reader.js");
            if(!File.Exists(path))return null;return await Evaluate(File.ReadAllText(path)) as Dictionary<string,object>;
        }
        public static string Executable(){
            if(exePath!=null&&File.Exists(exePath))return exePath;
            foreach(var process in Process.GetProcessesByName("cloudmusic"))using(process)try{exePath=process.MainModule.FileName;return exePath;}catch{}
            return null;
        }
        public static bool Launch(string savedPath=null){string path=Executable();if(path==null&&savedPath!=null&&File.Exists(savedPath))path=savedPath;if(path==null)return false;
            string args="--remote-debugging-port="+Port+" --remote-debugging-address=127.0.0.1";
            if(path.IndexOf("WindowsApps",StringComparison.OrdinalIgnoreCase)>=0){var activation=(IActivationManager)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")));try{uint pid;int result=activation.ActivateApplication("1F8B0F94.122165AE053F_j2p0p5q0044a6!CLOUDMUSIC",args,0,out pid);Marshal.ThrowExceptionForHR(result);}finally{Marshal.FinalReleaseComObject(activation);}return true;}
            Process.Start(new ProcessStartInfo(path,args){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(path)});return true;}
        public static async Task<bool> Restart(){
            string path=Executable();if(path==null)return false;
            foreach(var process in Process.GetProcessesByName("cloudmusic"))using(process)try{process.Kill();}catch{}
            await Task.Delay(700);reconnectAfter=DateTime.MinValue;Reset();return Launch();
        }
    }
    public partial class DockWindow {
        bool clientLinkConnecting;
        bool clientTimeline;
        void AddClientLyricsSettings(Panel panel){
            var button=new Button{Content="连接客户端同步歌词",Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,10,0,0)};
            button.Click+=delegate{ConnectClientLyrics();};panel.Children.Add(button);
            panel.Children.Add(new TextBlock{Text="首次连接会重启网易云。连接后跟随客户端显示歌词和真实进度，可点击或拖动歌曲进度圆点，不需要扫码。试听歌曲受客户端自身限制。连接仅供本机使用。",TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Brush("#607084"),Margin=new Thickness(0,5,0,0)});
        }
        async void ConnectClientLyrics(){
            if(clientLinkConnecting)return;clientLinkConnecting=true;SetMusicStatus("正在连接客户端歌词…");
            try{config.Widgets.ClientLyricsExecutable=ClientMusicLink.Executable();if(!await ClientMusicLink.Restart()){SetMusicStatus("请先启动网易云，再连接客户端歌词");return;}
                StopDirectPlayer();config.Widgets.MusicSource="client";if(musicSourceBox!=null)musicSourceBox.SelectedIndex=0;
                config.Widgets.ClientLyricsLink=true;Save();SetMusicStatus("客户端已重启，正在等待歌词连接");
            }catch(Exception ex){SetMusicStatus("客户端连接失败："+ex.Message);}finally{clientLinkConnecting=false;}
        }
        async Task<bool> UpdateClientLyrics(){
            if(!config.Widgets.ClientLyricsLink)return false;
            var data=await ClientMusicLink.Read();if(WidgetClosing||config.Widgets.MusicSource!="client"||data==null||!data.ContainsKey("ok")||!(bool)data["ok"])return false;
            string title=WidgetHttp.Text(data,"title"),artist=WidgetHttp.Text(data,"artist");
            double duration=Convert.ToDouble(data["duration"]),position=Convert.ToDouble(data["position"]);bool playing=(bool)data["playing"];
            lyricPlaying=playing;
            string key="linked:"+title+"\n"+artist+"\n"+Math.Round(duration);
            if(activeTrack!=key){BeginMusicTransition();lyricGeneration++;activeTrack=key;lyrics.Clear();lyricCurrent.Text="";lyricNext.Text="";nextLyricAttempt=DateTime.MinValue;}
            trackName=title;artistName=artist;songTitle.Text=title;songArtist.Text=artist;
            if(musicBackend!="client-linked")SetMusicStatus("客户端歌词与进度已连接");
            clientTimeline=true;musicBackend="client-linked";SetPlayMark(playing?"pause":"play");SetTransport(true,true,true);
            SetMusicToolTip(playButton,"播放 / 暂停网易云");SetTimeline(true,duration,position,"点击或拖动进度条调整网易云歌曲进度");
            EnsureTrackLyrics(key,title,artist,duration);ShowTimedLyrics(position);return true;
        }
    }
}
