using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace SilverDock {
    public partial class DockWindow {
        static readonly string[] LocalAudioExtensions={".mp3",".wav",".m4a",".aac",".wma",".flac"};
        MediaPlayer localPlayer;
        readonly List<string> localFiles=new List<string>();
        string localFolderLoaded="";
        DateTime nextEmptyFolderScan=DateTime.MinValue;
        int localIndex=-1,localFailures;bool localAutoPlayTried;
        bool localStarted,localPlaying,localContinuationChecked;
        string localLyricKey="";bool localAwaitingId;readonly Dictionary<string,string[]> localMeta=new Dictionary<string,string[]>();
        DateTime nextLocalLyricAttempt=DateTime.MinValue;
        TextBlock localFolderStatus,localVpnStatus;

        void OpenLocalMedia(string file,double resumePosition,bool playImmediately){
            StopLocalPlayer();
            var player=new MediaPlayer {Volume=.7};
            localPlayer=player;
            player.MediaOpened+=delegate{
                if(localPlayer!=player)return;
                double total=player.NaturalDuration.HasTimeSpan?player.NaturalDuration.TimeSpan.TotalSeconds:0;
                if(resumePosition>0&&total>1)player.Position=TimeSpan.FromSeconds(Math.Min(resumePosition,total-1));
                localStarted=true;localPlaying=playImmediately;localFailures=0;
                if(localPlaying)player.Play();
                SetPlayMark(localPlaying?"pause":"play");
                if(!localAwaitingId&&localIndex>=0&&localIndex<localFiles.Count)BeginLocalLyrics(localFiles[localIndex],trackName,artistName,total);
            };
            player.MediaEnded+=delegate{if(localPlayer==player)LocalStep(1);};
            player.MediaFailed+=delegate{
                if(localPlayer!=player)return;
                localStarted=false;localPlaying=false;SetPlayMark("play");
                string name=localIndex>=0&&localIndex<localFiles.Count?Path.GetFileName(localFiles[localIndex]):"选中的文件";
                localFailures++;
                bool retry=localFailures<Math.Min(3,localFiles.Count);
                SetMusicStatus("这个文件播不了（"+name+"）"+(retry?"，正在尝试下一首":"，已停止自动跳歌"));
                if(retry)LocalStep(1,true);
            };
            player.Open(new Uri(file));
        }
        void StopLocalPlayer(){var previous=localPlayer;localPlayer=null;localStarted=false;localPlaying=false;if(previous!=null)previous.Close();}
        void ReloadLocalFiles(bool force){
            string folder=config.Widgets.LocalFolder;
            if(!force && folder==localFolderLoaded && (localFiles.Count>0||DateTime.UtcNow<nextEmptyFolderScan))return;
            localFolderLoaded=folder;localFiles.Clear();
            if(!String.IsNullOrWhiteSpace(folder) && Directory.Exists(folder)){
                try{
                    var found=Directory.GetFiles(folder,"*.*",SearchOption.AllDirectories)
                        .Where(path=>LocalAudioExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()))
                        .OrderBy(path=>Path.GetFileName(path),StringComparer.CurrentCultureIgnoreCase)
                        .Take(800).ToList();
                    localFiles.AddRange(found);
                }catch(Exception ex){SetMusicStatus("读取本地音乐文件夹失败："+ex.Message);}
            }
            nextEmptyFolderScan=DateTime.UtcNow.AddSeconds(15);
            if(localIndex>=localFiles.Count)localIndex=localFiles.Count-1;
            if(localFolderStatus!=null){
                int count=localFiles.Count;
                localFolderStatus.Text=String.IsNullOrWhiteSpace(folder)?"还没有选择本地音乐文件夹（建议 E:\\Music）":folder+"　共 "+count+" 首";
            }
        }
        void LocalPlay(int index,bool retry=false,double resumePosition=0,bool playImmediately=true){
            ReloadLocalFiles(false);
            if(localFiles.Count==0){SetMusicStatus(String.IsNullOrWhiteSpace(config.Widgets.LocalFolder)?"请先在设置里选择本地音乐文件夹，之后离线也能播":"这个文件夹里没有 mp3/wav/m4a 等音频文件");return;}
            if(index<0||index>=localFiles.Count)index=0;
            localIndex=index;if(!retry)localFailures=0;localAwaitingId=false;localAutoPlayTried=true;
            string file=localFiles[index];
            BeginMusicTransition();
            trackName=LocalTitle(file);artistName=LocalArtist(file);
            activeTrack="local:"+file;lyricGeneration++;musicBackend="local";
            LoadLocalMusicGenre(file,activeTrack);
            songTitle.Text=trackName;songTitle.Visibility=Visibility.Visible;
            songArtist.Text=artistName;songArtist.Visibility=Visibility.Visible;
            lyrics=LoadLocalLyrics(file);lyricCurrent.Text="";lyricNext.Text="";
            string bare=Path.GetFileNameWithoutExtension(file);
            if(artistName=="本地音乐" && lyrics.Count==0 && bare.Length>4 && bare.All(Char.IsDigit) && MusicBridge.Connected){
                localAwaitingId=true;
                BeginIdLookup(bare,index);
                SetMusicStatus("正在按歌曲 ID 查询歌名与歌词…");
            }
            try{OpenLocalMedia(file,resumePosition,playImmediately);if(!localAwaitingId)SetMusicStatus("本地播放："+trackName+(lyrics.Count>0?"（已载入本地歌词）":"（同目录放一个同名 .lrc 就会显示歌词）"));}
            catch(Exception ex){SetMusicStatus("打不开这个文件："+ex.Message);}
        }
        void BeginIdLookup(string id,int index){
            string[] cached;
            if(localMeta.TryGetValue(id,out cached)){ApplyLocalMeta(cached[0],cached[1]);localAwaitingId=false;return;}
            string requestedTrack=activeTrack;int generation=lyricGeneration;
            MusicBridge.Call("meta",new{id=id}).ContinueWith(delegate(Task<Dictionary<string,object>> task){
                try{
                    if(WidgetClosing||config.Widgets.MusicSource!="local"||activeTrack!=requestedTrack||generation!=lyricGeneration||index!=localIndex)return;
                    localAwaitingId=false;
                    if(task.IsFaulted){
                        SetMusicStatus("这个缓存文件没有歌名标签，联网查询也没成功（"+(task.Exception==null?"未知原因":task.Exception.GetBaseException().Message)+"）");
                        return;
                    }
                    var result=task.Result;
                    string title=WidgetHttp.Text(result,"title"),artist=WidgetHttp.Text(result,"artist");
                    if(String.IsNullOrWhiteSpace(title)){SetMusicStatus("联网查询没拿到歌名");return;}
                    localMeta[id]=new[]{title,artist};
                    ApplyLocalMeta(title,artist);
                    string lrc=WidgetHttp.Text(result,"lyric");
                    var parsed=LrcParser.Parse(lrc);
                    if(parsed.Count>0){
                        lyrics=parsed;lyricCurrent.Text="";lyricNext.Text="";
                        try{File.WriteAllText(LyricCache("local\n"+title+"\n"+artist),lrc,Encoding.UTF8);}catch{}
                    }
                    if(lyrics.Count==0){double total=0;try{total=Convert.ToDouble(result["duration"]);}catch{}BeginLocalLyrics(index>=0&&index<localFiles.Count?localFiles[index]:"",title,artist,total);}SetMusicStatus("已按歌曲 ID 查到："+title+" - "+artist);
                }catch{}
            },TaskScheduler.FromCurrentSynchronizationContext());
        }
        void ApplyLocalMeta(string title,string artist){
            if(String.IsNullOrWhiteSpace(title))return;
            trackName=title;artistName=String.IsNullOrWhiteSpace(artist)?"本地音乐":artist;
            songTitle.Text=trackName;songArtist.Text=artistName;
        }
        void LocalStep(int delta,bool retry=false){
            ReloadLocalFiles(false);
            if(localFiles.Count==0){SetMusicStatus("本地音乐列表是空的");return;}
            int next=localIndex+delta;
            if(next>=localFiles.Count)next=0;
            if(next<0)next=localFiles.Count-1;
            LocalPlay(next,retry);
        }
        void LocalCommand(string command){
            if(command=="next"){LocalStep(1);return;}
            if(command=="previous"){LocalStep(-1);return;}
            if(!localStarted){LocalPlay(localIndex>=0?localIndex:0);return;}
            if(localPlaying){localPlayer.Pause();localPlaying=false;}else{localPlayer.Play();localPlaying=true;}
            SetPlayMark(localPlaying?"pause":"play");
        }
        bool ContinueLocalPlayback(string[] args) {
            int argument=Array.IndexOf(args,"--continue-local");
            if(argument<0||argument+1>=args.Length)return false;
            string[] data;
            try {data=Encoding.UTF8.GetString(Convert.FromBase64String(args[argument+1])).Split('\0');}
            catch(FormatException){return false;}
            double position;
            bool playing;
            if(data.Length!=4||!Double.TryParse(data[2],NumberStyles.Float,CultureInfo.InvariantCulture,out position)||
                position<0||Double.IsNaN(position)||Double.IsInfinity(position)||!Boolean.TryParse(data[3],out playing))return false;
            int index=localFiles.FindIndex(file=>LocalTitle(file)==data[0]&&LocalArtist(file)==data[1]);
            if(index<0)return false;
            LocalPlay(index,false,position,playing);
            return true;
        }

        void UpdateLocalMusic(){
            clientTimeline=false;lyricPlaying=localPlaying;mediaSession=null;musicBackend="local";
            ReloadLocalFiles(false);
            if(!localContinuationChecked) {
                localContinuationChecked=true;
                if(ContinueLocalPlayback(Environment.GetCommandLineArgs()))return;
            }
            if(!localStarted && !localAutoPlayTried && config.Widgets.AutoPlayLocal && localFiles.Count>0){localAutoPlayTried=true;LocalPlay(localIndex>=0?localIndex:0);return;}
            SetTransport(localFiles.Count>0,localFiles.Count>0,localFiles.Count>0);
            SetMusicToolTip(playButton,"播放 / 暂停本地音乐（不经过网络，VPN 开着也能用）");
            SetMusicToolTip(previousButton,"上一首（本地）");SetMusicToolTip(nextButton,"下一首（本地）");
            if(localPlayer==null || !localStarted){SetTimeline(false,0,0,"选择本地文件夹后即可离线播放；音乐组件本身不走网络，不受 VPN 影响");return;}
            SetPlayMark(localPlaying?"pause":"play");
            double total=localPlayer.NaturalDuration.HasTimeSpan?localPlayer.NaturalDuration.TimeSpan.TotalSeconds:0;
            double position=localPlayer.Position.TotalSeconds;
            SetTimeline(true,total,position,"点击或拖动进度条调整播放位置");
            ShowTimedLyrics(position);
        }
        List<LyricLine> LoadLocalLyrics(string file){
            try{
                string lrc=Path.ChangeExtension(file,".lrc");
                if(!File.Exists(lrc)){
                    string folder=Path.GetDirectoryName(file);
                    string name=Path.GetFileNameWithoutExtension(file);
                    var match=Directory.GetFiles(folder,name+".*").FirstOrDefault(path=>path.ToLowerInvariant().EndsWith(".lrc"));
                    if(match!=null)lrc=match;
                }
                if(!File.Exists(lrc))return new List<LyricLine>();
                var parsed=LrcParser.Parse(File.ReadAllText(lrc,Encoding.UTF8));
                if(parsed.Count==0)parsed=LrcParser.Parse(File.ReadAllText(lrc,Encoding.Default));
                return parsed;
            }catch{return new List<LyricLine>();}
        }
        void BeginLocalLyrics(string file,string title,string artist,double duration){
            try{
                if(lyrics.Count>0||String.IsNullOrWhiteSpace(title))return;
                string key="local\n"+title+"\n"+artist;
                string cached=LyricCache(key);
                if(File.Exists(cached)){
                    try{var parsed=LrcParser.Parse(File.ReadAllText(cached,Encoding.UTF8));if(parsed.Count>0){lyrics=parsed;lyricCurrent.Text="";lyricNext.Text="";return;}}catch{}
                }
                if(key==localLyricKey && DateTime.UtcNow<nextLocalLyricAttempt)return;
                localLyricKey=key;
                if(!config.Widgets.AutoLyrics||String.IsNullOrWhiteSpace(artist)||artist=="本地音乐"){
                    nextLocalLyricAttempt=DateTime.UtcNow.AddMinutes(10);
                    SetMusicStatus("这首歌没有本地歌词；把同名 .lrc 放到歌曲旁边即可显示（或者补全歌手标签后自动匹配）");
                    return;
                }
                nextLocalLyricAttempt=DateTime.UtcNow.AddSeconds(45);
                int generation=lyricGeneration;string searchTitle=title,searchArtist=artist;
                MusicBridge.Call("lyrics",new{title=searchTitle,artist=searchArtist,duration=duration}).ContinueWith(delegate(Task<Dictionary<string,object>> task){
                    try{
                        if(WidgetClosing||generation!=lyricGeneration)return;
                        if(task.IsFaulted){
                            SetMusicStatus("本地歌词没匹配上（"+(task.Exception==null?"未知原因":task.Exception.GetBaseException().Message)+"）；把同名 .lrc 放到歌曲旁边最稳");
                            return;
                        }
                        var result=task.Result;
                        string content=WidgetHttp.Text(result,"lyric");
                        var parsed=LrcParser.Parse(content);
                        if(parsed.Count>0){
                            lyrics=parsed;lyricCurrent.Text="";lyricNext.Text="";
                            try{Directory.CreateDirectory(Path.GetDirectoryName(cached));File.WriteAllText(cached,content,Encoding.UTF8);}catch{}
                            SetMusicStatus("已从网易云匹配到歌词："+searchTitle+" - "+searchArtist);
                        }else if(result.ContainsKey("instrumental")&&(bool)result["instrumental"]){
                            SetMusicStatus("这首是纯音乐，没有歌词");
                        }else{
                            SetMusicStatus("没找到匹配的歌词；把同名 .lrc 放到歌曲旁边即可");
                        }
                    }catch{}
                },TaskScheduler.FromCurrentSynchronizationContext());
            }catch{}
        }
        static string LocalTitle(string file){
            string tagTitle,tagArtist;ReadTags(file,out tagTitle,out tagArtist);
            if(!String.IsNullOrWhiteSpace(tagTitle))return tagTitle.Trim();
            string name=Path.GetFileNameWithoutExtension(file);
            int split=name.IndexOf(" - ",StringComparison.Ordinal);
            return split>0?name.Substring(split+3).Trim():name;
        }
        static string LocalArtist(string file){
            string tagTitle,tagArtist;ReadTags(file,out tagTitle,out tagArtist);
            if(!String.IsNullOrWhiteSpace(tagArtist))return tagArtist.Trim();
            if(!String.IsNullOrWhiteSpace(tagTitle))return "本地音乐";
            string name=Path.GetFileNameWithoutExtension(file);
            int split=name.IndexOf(" - ",StringComparison.Ordinal);
            return split>0?name.Substring(0,split).Trim():"本地音乐";
        }
        static void ReadTags(string file,out string title,out string artist){
            title="";artist="";
            try{
                if(Path.GetExtension(file).ToLowerInvariant()!=".mp3")return;
                using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){
                    var header=new byte[10];
                    if(stream.Read(header,0,10)==10 && header[0]==(byte)'I' && header[1]==(byte)'D' && header[2]==(byte)'3'){
                        int major=header[3];
                        int size=((header[6]&0x7F)<<21)|((header[7]&0x7F)<<14)|((header[8]&0x7F)<<7)|(header[9]&0x7F);
                        var data=new byte[Math.Min(size,262144)];int read=0;
                        while(read<data.Length){int count=stream.Read(data,read,data.Length-read);if(count<=0)break;read+=count;}
                        int position=0;
                        while(position+10<=read){
                            string id=Encoding.ASCII.GetString(data,position,4);
                            if(id[0]=='\0')break;
                            int frameSize=major>=4
                                ?((data[position+4]&0x7F)<<21)|((data[position+5]&0x7F)<<14)|((data[position+6]&0x7F)<<7)|(data[position+7]&0x7F)
                                :(data[position+4]<<24)|(data[position+5]<<16)|(data[position+6]<<8)|data[position+7];
                            if(frameSize<=0 || position+10+frameSize>read)break;
                            if(id=="TIT2")title=DecodeTagText(data,position+10,frameSize);
                            else if(id=="TPE1")artist=DecodeTagText(data,position+10,frameSize);
                            position+=10+frameSize;
                            if(title.Length>0 && artist.Length>0)break;
                        }
                    }
                    if(title.Length==0 && stream.Length>128){
                        stream.Seek(-128,SeekOrigin.End);var tail=new byte[128];
                        if(stream.Read(tail,0,128)==128 && Encoding.ASCII.GetString(tail,0,3)=="TAG"){
                            title=Encoding.Default.GetString(tail,3,30).TrimEnd('\0',' ');
                            artist=Encoding.Default.GetString(tail,33,30).TrimEnd('\0',' ');
                        }
                    }
                }
            }catch{}
        }
        static string DecodeTagText(byte[] data,int offset,int length){
            if(length<=1)return "";
            byte encoding=data[offset];int start=offset+1,count=length-1;
            try{
                if(encoding==1||encoding==2){
                    bool bigEndian=encoding==2;
                    if(count>1 && data[start]==0xFF && data[start+1]==0xFE){start+=2;count-=2;bigEndian=false;}
                    else if(count>1 && data[start]==0xFE && data[start+1]==0xFF){start+=2;count-=2;bigEndian=true;}
                    return (bigEndian?Encoding.BigEndianUnicode:Encoding.Unicode).GetString(data,start,count).TrimEnd('\0');
                }
                if(encoding==3)return Encoding.UTF8.GetString(data,start,count).TrimEnd('\0');
                return Encoding.GetEncoding(28591).GetString(data,start,count).TrimEnd('\0');
            }catch{return "";}
        }
        public static bool VpnLooksActive(){
            try{
                foreach(var address in Dns.GetHostAddresses("music.163.com")){
                    if(address.AddressFamily!=AddressFamily.InterNetwork)continue;
                    string ip=address.ToString();
                    if(ip.StartsWith("198.18.")||ip.StartsWith("198.19."))return true;
                }
            }catch{}
            try{
                using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings")){
                    if(key!=null && Convert.ToInt32(key.GetValue("ProxyEnable",0))==1)return true;
                }
            }catch{}
            return false;
        }
        public static string VpnHintText(){
            return VpnLooksActive()
                ?"检测到 VPN / 系统代理：网易云接口按出口 IP 风控，在线播放可能报「网络环境存在风险」。改用上面的「本地音乐」来源即可离线播放。"
                :"当前未检测到 VPN / 系统代理。若在线播放仍报风险，通常是出口 IP 被风控，可改用「本地音乐」离线播放。";
        }
        void AddLocalMusicSettings(Panel panel){
            panel.Children.Add(new Separator {Margin=new Thickness(0,12,0,10)});
            panel.Children.Add(new TextBlock {Text="本地音乐（离线播放，开着 VPN 也能用）",FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
            localFolderStatus=new TextBlock {Text="",TextWrapping=TextWrapping.Wrap,Foreground=Brush("#607084"),Margin=new Thickness(0,2,0,7)};
            panel.Children.Add(localFolderStatus);
            var row=new WrapPanel();
            var choose=new Button {Content="选择音乐文件夹",Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,8,6)};
            choose.Click+=delegate{
                var dialog=new System.Windows.Forms.FolderBrowserDialog {Description="选择本地音乐文件夹（支持子文件夹，mp3/wav/m4a/aac/wma/flac）",ShowNewFolderButton=false};
                if(!String.IsNullOrWhiteSpace(config.Widgets.LocalFolder) && Directory.Exists(config.Widgets.LocalFolder))dialog.SelectedPath=config.Widgets.LocalFolder;
                if(dialog.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
                config.Widgets.LocalFolder=dialog.SelectedPath;config.Widgets.MusicSource="local";
                if(musicSourceBox!=null)musicSourceBox.SelectedIndex=3;
                StopDirectPlayer();StopLocalPlayer();localIndex=-1;
                lyrics.Clear();activeTrack="";songTitle.Text="";songArtist.Text="";lyricCurrent.Text="";lyricNext.Text="";
                ReloadLocalFiles(true);Save();
                SetMusicStatus("本地音乐已就绪："+localFiles.Count+" 首，可直接点播放");
            };row.Children.Add(choose);
            var rescan=new Button {Content="重新扫描",Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,8,6)};
            rescan.Click+=delegate{ReloadLocalFiles(true);Save();SetMusicStatus("已重新扫描："+localFiles.Count+" 首");};row.Children.Add(rescan);
            var playLocal=new Button {Content="播放本地音乐",Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,8,6)};
            playLocal.Click+=delegate{config.Widgets.MusicSource="local";if(musicSourceBox!=null)musicSourceBox.SelectedIndex=3;Save();LocalPlay(localIndex>=0?localIndex:0);};row.Children.Add(playLocal);
            panel.Children.Add(row);
            var autoPlay=new CheckBox {Content="打开 SilverDock 时自动播放本地音乐",IsChecked=config.Widgets.AutoPlayLocal,Margin=new Thickness(0,0,0,4)};
            autoPlay.Checked+=delegate{config.Widgets.AutoPlayLocal=true;Save();SetMusicStatus("已开启：启动时自动播放本地音乐");};
            autoPlay.Unchecked+=delegate{config.Widgets.AutoPlayLocal=false;Save();SetMusicStatus("已关闭：启动时不再自动播放");};
            panel.Children.Add(autoPlay);
            panel.Children.Add(new TextBlock {Text="把同名 .lrc 歌词放在歌曲旁边，就能显示同步歌词；文件名写成「歌手 - 歌名.mp3」会自动拆出歌手。",TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Brush("#728298"),Margin=new Thickness(0,0,0,8)});
            localVpnStatus=new TextBlock {Text=VpnHintText(),TextWrapping=TextWrapping.Wrap,Foreground=Brush("#B4693C"),Margin=new Thickness(0,0,0,6)};
            panel.Children.Add(localVpnStatus);
            var recheck=new Button {Content="重新检测 VPN / 代理",Padding=new Thickness(12,6,12,6)};
            recheck.Click+=delegate{if(localVpnStatus!=null)localVpnStatus.Text=VpnHintText();};panel.Children.Add(recheck);
            ReloadLocalFiles(true);
        }
    }
}
