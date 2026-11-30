using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SilverDock {
    static class MusicBridge {
        static string Home {get{return AppDomain.CurrentDomain.BaseDirectory;}}
        static string TokenPath {get{return Path.Combine(MusicPaths.Data,"netease-auth.bin");}}
        public static bool Connected {get{return File.Exists(TokenPath);}}
        public static string Cookie(){try{return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(TokenPath),null,DataProtectionScope.CurrentUser));}catch{return "";}}
        public static void Save(string cookie){if(String.IsNullOrWhiteSpace(cookie))throw new Exception("没有收到有效的登录授权");Directory.CreateDirectory(Path.GetDirectoryName(TokenPath));File.WriteAllBytes(TokenPath,ProtectedData.Protect(Encoding.UTF8.GetBytes(cookie),null,DataProtectionScope.CurrentUser));}
        public static void Disconnect(){if(File.Exists(TokenPath))File.Delete(TokenPath);}
        public static Task<Dictionary<string,object>> Call(string op,object payload=null){return Task.Factory.StartNew(delegate {
            string node=Path.Combine(Home,"服务","运行时","node.exe");
            string bridge=Path.Combine(Home,"服务","网易云","bridge.cjs");
            if(!File.Exists(node)||!File.Exists(bridge))throw new Exception("本地音乐连接组件不完整，请使用含服务文件的完整版本");
            var start=new ProcessStartInfo(node,"\""+bridge+"\""){WorkingDirectory=Path.GetDirectoryName(bridge),UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
            using(var process=Process.Start(start)){
                var json=new JavaScriptSerializer();string outbound=json.Serialize(new{op=op,payload=payload,cookie=op=="theme"?"":Cookie()});byte[] outboundBytes=Encoding.UTF8.GetBytes(outbound);process.StandardInput.BaseStream.Write(outboundBytes,0,outboundBytes.Length);process.StandardInput.BaseStream.Flush();process.StandardInput.Close();
                Task<string> output=process.StandardOutput.ReadToEndAsync();Task<string> error=process.StandardError.ReadToEndAsync();
                if(!process.WaitForExit(34000)){process.Kill();throw new Exception("音乐连接超时，请稍后重试");}
                string text=output.GetAwaiter().GetResult();error.GetAwaiter().GetResult();
                if(text.Length==0)throw new Exception("音乐连接组件未返回结果");
                var response=json.Deserialize<Dictionary<string,object>>(text);
                if(!response.ContainsKey("ok") || !(bool)response["ok"])throw new Exception(WidgetHttp.Text(response,"error"));return response;
            }
        });}
    }
    public partial class DockWindow {
        MediaPlayer directPlayer;
        bool directStreaming;
        bool directRecovering;
        double lastDirectPosition;
        DateTime lastDirectAdvance=DateTime.UtcNow;
        bool directBusy,directStarted,directPlaying;
        int directPlaybackFailures;
        int directRetryPendingGeneration=-1;
        string directId="";
        sealed class PreparedSong {
            internal Dictionary<string,object> Data;
            internal Uri Url;
            internal Task<string> Audio;
            internal CancellationTokenSource Transfer;
            internal DateTime Created=DateTime.UtcNow;
            internal void CancelTransfer(){var current=Transfer;if(current!=null)try{current.Cancel();}catch(ObjectDisposedException){}}
        }
        PreparedSong openingDirectSong;
        Task<PreparedSong> nextDirectSong;
        MediaPlayer queuedPlayer;
        PreparedSong queuedSong;
        bool queuedOpened;
        void ReleaseQueuedMedia() {
            var player=queuedPlayer;
            queuedPlayer=null;queuedSong=null;queuedOpened=false;
            if(player!=null)player.Close();
        }
        void PrimeDirectMedia(PreparedSong song,string local) {
            ReleaseQueuedMedia();
            var player=queuedPlayer=new MediaPlayer();
            queuedSong=song;
            player.MediaOpened+=delegate{if(queuedPlayer==player)queuedOpened=true;};
            player.MediaFailed+=delegate{if(queuedPlayer==player)ReleaseQueuedMedia();};
            try {player.Open(new Uri(local));}catch{ReleaseQueuedMedia();}
        }
        DateTime nextPreparedAt,candidateTime;
        object candidates;
        string candidateSource="";
        int sourceEpoch;
        readonly List<PreparedSong> recentDirectSongs=new List<PreparedSong>();

        async Task<PreparedSong> PrepareDirectSong(string id,string source,string exclude) {
            int epoch=sourceEpoch;
            var reusable=source==candidateSource&&candidateTime.Date==DateTime.Today&&DateTime.Now-candidateTime<TimeSpan.FromMinutes(15)?candidates:null;
            bool deferLyrics=config.Widgets.AutoLyrics;
            var data=await MusicBridge.Call(id==null?"random":"track",id==null?(object)new{source=source,exclude=exclude,candidates=reusable,deferLyrics=deferLyrics}:new{id=id,deferLyrics=deferLyrics});
            object list;
            if(epoch==sourceEpoch&&source==config.Widgets.MusicSource&&data.TryGetValue("candidates",out list)){
                candidates=list;candidateSource=source;candidateTime=DateTime.Now;data.Remove("candidates");
            }
            var url=new Uri(WidgetHttp.Text(data,"url"));
            if(url.Scheme!="https"&&url.Scheme!="http")throw new Exception("歌曲地址不可用");
            return new PreparedSong {Data=data,Url=url};
        }
        static async Task<string> CacheDirectAudio(PreparedSong song) {
            using(var transfer=new CancellationTokenSource()){
                song.Transfer=transfer;
                try{return await DirectAudioCache.Fetch(song.Url,WidgetHttp.Text(song.Data,"id"),transfer.Token);}
                catch{return null;} // Playback can use the original stream if a complete file is unavailable.
                finally{song.Transfer=null;}
            }
        }
        async void PrepareNextDirectSong() {
            if(!DirectMode||WidgetClosing||nextDirectSong!=null)return;
            string source=config.Widgets.MusicSource;
            nextPreparedAt=DateTime.UtcNow;
            var pending=nextDirectSong=PrepareDirectSong(null,source,directId);
            try {
                var ready=await pending;
                if(pending!=nextDirectSong||!DirectMode||WidgetClosing||source!=config.Widgets.MusicSource)return;
                var local=await (ready.Audio=CacheDirectAudio(ready));
                if(local!=null&&pending==nextDirectSong)PrimeDirectMedia(ready,local);
            }catch{if(pending==nextDirectSong)nextDirectSong=null;}
        }
        void PrepareFirstDirectSong() {
            if(WidgetClosing||!config.Widgets.Music.Visible||directBusy||directPlayer!=null||directId.Length!=0||!DirectMode)return;
            // Refresh an expired idle selection on interaction, without streaming new songs all day.
            var age=DateTime.UtcNow-nextPreparedAt;
            if(nextPreparedAt!=DateTime.MinValue&&(!musicSurface.IsMouseOver||age<TimeSpan.FromSeconds(30)))return;
            if(nextDirectSong!=null){
                if(age<TimeSpan.FromMinutes(8))return;
                DiscardNextDirectSong();
            }
            PrepareNextDirectSong();
        }
        Task<PreparedSong> TakeDirectSong(string id) {
            var pending=nextDirectSong;
            if(id==null&&pending!=null&&!pending.IsFaulted&&DateTime.UtcNow-nextPreparedAt<TimeSpan.FromMinutes(8)){
                nextDirectSong=null;return pending;
            }
            DiscardNextDirectSong();
            var previous=id==null?null:recentDirectSongs.FindLast(song=>WidgetHttp.Text(song.Data,"id")==id&&DateTime.UtcNow-song.Created<TimeSpan.FromMinutes(8));
            return previous!=null?Task.FromResult(previous):PrepareDirectSong(id,config.Widgets.MusicSource,directId);
        }
        TextBlock musicConnectionStatus;
        ComboBox musicSourceBox;
        Window musicLoginWindow;
        List<string> directHistory=new List<string>();
        int directHistoryIndex=-1;
        int directGeneration;
        bool DirectMode {get{return (config.Widgets.MusicSource=="recommend" || config.Widgets.MusicSource=="liked") && MusicBridge.Connected;}}
        bool CurrentDirectRequest(int generation){return !WidgetClosing && generation==directGeneration && DirectMode;}
        void DiscardNextDirectSong(){
            var pending=nextDirectSong;nextDirectSong=null;
            if(pending!=null&&pending.Status==TaskStatus.RanToCompletion)pending.Result.CancelTransfer();
            ReleaseQueuedMedia();
        }
        void CloseDirectMedia(){
            var previous=directPlayer;
            directPlayer=null;directStarted=false;directPlaying=false;directStreaming=false;directRecovering=false;
            if(previous!=null)previous.Close();
        }
        void OpenDirectMedia(Uri source,MediaPlayer primed=null,int generation=0,bool alreadyOpened=false,double resumeAt=0){
            CloseDirectMedia();
            var player=primed??new MediaPlayer();
            player.Volume=config.Widgets.MusicVolume;directPlayer=player;directStreaming=!source.IsFile;
            lastDirectPosition=resumeAt;lastDirectAdvance=DateTime.UtcNow;
            Action begin=delegate{
                if(directPlayer!=player||directStarted)return;
                directStarted=true;directPlaying=true;directPlaybackFailures=0;
                if(resumeAt>0)player.Position=TimeSpan.FromSeconds(resumeAt);
                player.Play();SetPlayMark("pause");SetMusicStatus("正在播放："+trackName);
                if(source.IsFile)PrepareNextDirectSong();
            };
            player.MediaOpened+=delegate{begin();};
            player.MediaEnded+=delegate{if(directPlayer==player)StartDirectTrack(null,true);};
            player.MediaFailed+=delegate{
                if(directPlayer!=player)return;
                directStarted=false;directPlaying=false;SetPlayMark("play");
                RetryDirectPlayback(generation);
            };
            if(alreadyOpened)begin();else if(primed==null)player.Open(source);
        }
        void StopDirectPlayer(){directGeneration++;DiscardNextDirectSong();if(openingDirectSong!=null)openingDirectSong.CancelTransfer();openingDirectSong=null;sourceEpoch++;candidates=null;nextPreparedAt=DateTime.MinValue;recentDirectSongs.Clear();directBusy=false;directPlaybackFailures=0;CloseDirectMedia();}
        void RetryDirectPlayback(int generation) {
            if(!CurrentDirectRequest(generation)||directStarted||directRetryPendingGeneration==generation)return;
            directRetryPendingGeneration=generation;
            CloseDirectMedia();
            if(++directPlaybackFailures>2){SetMusicStatus("音乐线路暂时无法播放，请稍后按播放键重试");return;}
            SetMusicStatus("音乐线路未响应，正在尝试另一首…");
            Dispatcher.BeginInvoke(new Action(delegate {if(CurrentDirectRequest(generation))StartDirectTrack(null,true);}));
        }
        void SetMusicStatus(string value){if(musicConnectionStatus!=null)musicConnectionStatus.Text=value;try{File.WriteAllText(Path.Combine(MusicPaths.Data,"music-connection-status.txt"),value);}catch{}}
        void AddDirectMusicSettings(Panel panel){
            panel.Children.Add(new Separator {Margin=new Thickness(0,12,0,10)});
            panel.Children.Add(new TextBlock {Text="网易云播放来源",FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
            musicSourceBox=new ComboBox {ItemsSource=new[]{"网易云客户端当前歌单","我的每日推荐 · 随机播放","我喜欢的音乐 · 随机播放","本地音乐文件夹 · 离线播放"},
                SelectedIndex=config.Widgets.MusicSource=="liked"?2:config.Widgets.MusicSource=="local"?3:config.Widgets.MusicSource=="recommend"?1:0,Padding=new Thickness(6)};
            musicSourceBox.SelectionChanged+=delegate {StopDirectPlayer();StopLocalPlayer();directHistory.Clear();directHistoryIndex=-1;directId="";config.Widgets.MusicSource=new[]{"client","recommend","liked","local"}[musicSourceBox.SelectedIndex];activeTrack="";lyrics.Clear();songTitle.Text="";songArtist.Text="";lyricCurrent.Text="";lyricNext.Text="";Save();if(config.Widgets.MusicSource=="local")ReloadLocalFiles(true);};panel.Children.Add(musicSourceBox);
            musicConnectionStatus=new TextBlock {Text=MusicBridge.Connected?"账号已连接":"推荐和喜欢列表需要单独扫码连接",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,7,0,7),Foreground=Brush("#607084")};panel.Children.Add(musicConnectionStatus);
            var row=new WrapPanel();var connect=new Button {Content="扫码连接网易云",Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,8,0)};
            connect.Click+=delegate{ConnectMusicAccount();};row.Children.Add(connect);
            var disconnect=new Button {Content="断开组件账号",Padding=new Thickness(12,6,12,6)};
            disconnect.Click+=delegate{if(musicLoginWindow!=null)musicLoginWindow.Close();StopDirectPlayer();MusicBridge.Disconnect();config.Widgets.MusicSource="client";musicSourceBox.SelectedIndex=0;Save();SetMusicStatus("已断开组件账号");};row.Children.Add(disconnect);panel.Children.Add(row);
            AddClientLyricsSettings(panel);
            var checkNetwork=new Button {Content="检查国内直连",Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,10,0,0)};
            checkNetwork.Click+=async delegate {
                checkNetwork.IsEnabled=false;SetMusicStatus("正在检查天气、歌词和音乐直连…");
                string folder=Path.Combine(MusicPaths.Data,"NetworkCheck");
                try{int result=await Task.Run(async delegate{return await NetworkChecks.Run(folder);});string report=File.ReadAllText(Path.Combine(folder,"direct-network.txt"));SetMusicStatus(result==0?"直连检查通过":"直连检查未通过，详细原因见检查结果");MessageBox.Show(report,"国内直连检查");}
                catch(Exception ex){SetMusicStatus(ex.Message);}finally{checkNetwork.IsEnabled=true;}
            };panel.Children.Add(checkNetwork);
            AddLocalMusicSettings(panel);
            panel.Children.Add(new TextBlock {Text="使用网易云 App 扫码确认。本机通过社区接口连接，仅播放当前账号可用的歌曲。",TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Brush("#728298"),Margin=new Thickness(0,7,0,0)});
            panel.Children.Add(new TextBlock {Text="客户端连接后可直接跟随当前播放，显示同步歌词和进度。推荐与喜欢的独立随机播放使用扫码账号。",TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Brush("#607084"),Margin=new Thickness(0,7,0,0)});
        }
        async void ConnectMusicAccount(){
            if(musicLoginWindow!=null){musicLoginWindow.Activate();return;}
            var window=new Window {Title="连接网易云",Width=370,Height=440,Owner=widgetSettings,Topmost=true,WindowStartupLocation=WindowStartupLocation.CenterScreen,
                FontFamily=FontFamily,Background=Brush("#F7F9FC"),ResizeMode=ResizeMode.NoResize};musicLoginWindow=window;
            var root=new StackPanel {Margin=new Thickness(24)};window.Content=root;
            root.Children.Add(new TextBlock {Text="用网易云音乐 App 扫码",FontSize=19,FontWeight=FontWeights.SemiBold,TextAlignment=TextAlignment.Center});
            var image=new Image {Width=235,Height=235,Margin=new Thickness(0,16,0,10)};root.Children.Add(image);
            var status=new TextBlock {Text="正在生成二维码…",TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap};root.Children.Add(status);
            var close=new Button {Content="关闭",Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,14,0,0)};close.Click+=delegate{window.Close();};root.Children.Add(close);
            var polling=new DispatcherTimer {Interval=TimeSpan.FromSeconds(3)};bool busy=false;string key="";
            window.Closed+=delegate{polling.Stop();musicLoginWindow=null;};window.Show();window.Activate();
            try {
                var qr=await MusicBridge.Call("qr");if(musicLoginWindow!=window)return;key=WidgetHttp.Text(qr,"key");string data=WidgetHttp.Text(qr,"image");
                byte[] bytes=Convert.FromBase64String(data.Substring(data.IndexOf(',')+1));var bitmap=new BitmapImage();
                using(var stream=new MemoryStream(bytes)){bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();}image.Source=bitmap;
                status.Text="请扫码，并在手机上确认连接";
                polling.Tick+=async delegate {
                    if(busy)return;busy=true;
                    try {
                        var result=await MusicBridge.Call("check",new{key=key});if(musicLoginWindow!=window)return;
                        int code=Convert.ToInt32(result["code"]);
                        if(code==803){polling.Stop();MusicBridge.Save(WidgetHttp.Text(result,"cookie"));
                            bool wasClient=config.Widgets.MusicSource=="client";
                            if(wasClient){config.Widgets.MusicSource="recommend";if(musicSourceBox!=null)musicSourceBox.SelectedIndex=1;}
                            Save();SetMusicStatus(wasClient?"网易云已连接，可选择推荐或喜欢并点击组件播放":"网易云已连接（当前仍使用本地音乐，可在来源里切换）");window.Close();}
                        else if(code==800){polling.Stop();status.Text="二维码已过期，请关闭后重新连接";}
                        else status.Text=code==802?"已扫码，请在手机上确认":"请扫码，并在手机上确认连接";
                    }catch(Exception ex){status.Text=ex.Message;}finally{busy=false;}
                };polling.Start();
            }catch(Exception ex){status.Text=ex.Message;SetMusicStatus(ex.Message);}
        }
        async void StartDirectTrack(string id,bool addToHistory){
            if(directBusy || WidgetClosing)return;
            if(!MusicBridge.Connected){ShowWidgetSettings();SetMusicStatus("请先扫码连接网易云账号");return;}
            directBusy=true;SetTransport(false,false,false);SetTimeline(false,0,0,"正在加载歌曲");
            int generation=++directGeneration;
            SetMusicStatus(directId.Length==0?"正在连接首曲…":"正在切歌…");ShowDirectLoading();
            try {
                var ready=await TakeDirectSong(id);
                var song=ready.Data;
                if(!CurrentDirectRequest(generation))return;
                if(mediaSession!=null)try{await mediaSession.TryPauseAsync();}catch{}
                if(!CurrentDirectRequest(generation))return;
                BeginMusicTransition();
                directId=WidgetHttp.Text(song,"id");trackName=WidgetHttp.Text(song,"title");artistName=WidgetHttp.Text(song,"artist");activeTrack="direct:"+directId;
                lyricGeneration++;songTitle.Text=trackName;songArtist.Text=artistName;lyrics=LrcParser.Parse(WidgetHttp.Text(song,"lyric"));lyricCurrent.Text="";lyricNext.Text="";
                nextLyricAttempt=DateTime.MinValue;
                EnsureTrackLyrics(activeTrack,trackName,artistName,0);
                if(addToHistory){if(directHistoryIndex<directHistory.Count-1)directHistory.RemoveRange(directHistoryIndex+1,directHistory.Count-directHistoryIndex-1);directHistory.Add(directId);directHistoryIndex=directHistory.Count-1;}
                else if(directHistoryIndex>0 && directHistory[directHistoryIndex-1]==directId){directHistoryIndex--;}
                recentDirectSongs.Remove(ready);recentDirectSongs.Add(ready);
                if(recentDirectSongs.Count>5)recentDirectSongs.RemoveAt(0);
                string local=DirectAudioCache.Find(ready.Url,directId);
                if(local==null&&ready.Audio!=null){
                    await Task.WhenAny(ready.Audio,Task.Delay(1800));
                    if(!CurrentDirectRequest(generation))return;
                    local=DirectAudioCache.Find(ready.Url,directId);
                }
                openingDirectSong=ready;
                SetMusicStatus("正在连接："+trackName);
                var primed=queuedSong==ready?queuedPlayer:null;
                bool alreadyOpened=primed!=null&&queuedOpened;
                if(primed!=null)queuedPlayer=null;
                ReleaseQueuedMedia();
                if(!alreadyOpened&&local!=null&&File.Exists(local)){
                    if(primed!=null)primed.Close();
                    OpenDirectMedia(new Uri(local),null,generation);
                }
                else {
                    // A second full download competes with the stream and can starve playback.
                    ready.CancelTransfer();
                    OpenDirectMedia(ready.Url,primed,generation,alreadyOpened);
                    if(!alreadyOpened)StartStreamWatchdog(generation,directPlayer);
                }
            }catch(Exception ex){if(CurrentDirectRequest(generation)){SetPlayMark(directPlaying?"pause":"play");SetMusicStatus(ex.Message);}}
            finally{if(generation==directGeneration){directBusy=false;if(!WidgetClosing)UpdateMusic();}}
        }
        void ShowDirectLoading() {
            mediaTime.TextAlignment=TextAlignment.Center;
            durationTime.Visibility=Visibility.Hidden;
            mediaTime.Text=directId.Length==0?"正在连接首曲…":"正在切歌…";mediaTime.Visibility=Visibility.Visible;
        }
        async void StartStreamWatchdog(int generation,MediaPlayer player){
            await Task.Delay(10000);
            if(CurrentDirectRequest(generation)&&directPlayer==player&&!directStarted)
                RetryDirectPlayback(generation);
        }
        void DirectCommand(string command){
            if(!MusicBridge.Connected){ShowWidgetSettings();SetMusicStatus("请先扫码连接网易云账号");return;}
            if(command=="next"){StartDirectTrack(null,true);return;}
            if(command=="previous"){if(directHistoryIndex>0)StartDirectTrack(directHistory[directHistoryIndex-1],false);else StartDirectTrack(null,true);return;}
            if(!directStarted){StartDirectTrack(null,true);return;}
            if(directPlaying){directPlayer.Pause();directPlaying=false;}else{directPlayer.Play();directPlaying=true;}SetPlayMark(directPlaying?"pause":"play");
        }
        void UpdateDirectMusic(){
            if(directBusy){ShowDirectLoading();return;}
            PrepareFirstDirectSong();
            clientTimeline=false;
            lyricPlaying=directPlaying;
            mediaSession=null;musicBackend=MusicBridge.Connected?"direct":"authorization-required";
            SetTransport(directHistoryIndex>0,MusicBridge.Connected,MusicBridge.Connected);
            SetMusicToolTip(playButton,MusicBridge.Connected?"播放 / 暂停":"请在音乐设置中扫码连接网易云");
            if(directPlayer==null || !directStarted){SetTimeline(false,0,0,"扫码直连后，歌曲载入完成即可调整进度");return;}
            SetPlayMark(directPlaying?"pause":"play");
            double total=directPlayer.NaturalDuration.HasTimeSpan?directPlayer.NaturalDuration.TimeSpan.TotalSeconds:0;
            double position=directPlayer.Position.TotalSeconds;
            if(directPlaying&&directStreaming){
                if(position>lastDirectPosition+.12){lastDirectPosition=position;lastDirectAdvance=DateTime.UtcNow;}
                else if(DateTime.UtcNow-lastDirectAdvance>TimeSpan.FromSeconds(2.5)&&openingDirectSong!=null){
                    string local=DirectAudioCache.Find(openingDirectSong.Url,directId);
                    if(local!=null){
                        SetMusicStatus("网络播放停顿，正在从完整缓存继续");
                        OpenDirectMedia(new Uri(local),null,directGeneration,false,position);
                        return;
                    }
                    if(!directRecovering)RecoverDirectStream(openingDirectSong,directPlayer,directGeneration);
                }
            }
            SetTimeline(true,total,position,"点击或拖动进度条调整播放位置");
            EnsureTrackLyrics(activeTrack,trackName,artistName,total);ShowTimedLyrics(position);
        }
        async void RecoverDirectStream(PreparedSong song,MediaPlayer player,int generation){
            directRecovering=true;
            SetMusicStatus("网络播放停顿，正在准备完整音频");
            double stalledAt=player.Position.TotalSeconds;
            string local=await CacheDirectAudio(song);
            if(!CurrentDirectRequest(generation)||directPlayer!=player)return;
            directRecovering=false;
            if(local==null){
                SetMusicStatus("网络连接不稳定，音乐正在继续缓冲");
                return;
            }
            if(directPlaying&&player.Position.TotalSeconds<stalledAt+2)
                OpenDirectMedia(new Uri(local),null,generation,false,player.Position.TotalSeconds);
        }
    }
}
