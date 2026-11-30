using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Windows.Media.Control;

namespace SilverDock {
    public partial class DockWindow {
        static readonly FontFamily MusicFontFamily=new FontFamily("KaiTi, SimSun, Microsoft YaHei UI");
        GlobalSystemMediaTransportControlsSessionManager mediaManager;
        GlobalSystemMediaTransportControlsSession mediaSession;
        TextBlock songTitle,songArtist,lyricCurrent,lyricNext,mediaTime,durationTime;
        Button playButton,previousButton,nextButton;Slider seek;
        bool mediaBusy,seekDragging,commandBusy,canSeek;
        string seekTrack="",musicBackend="idle";
        string lastMusicState="",lastMusicCommand="none";
        int lyricGeneration;
        string activeTrack="",trackName="",artistName="";
        DateTime nextProperties=DateTime.MinValue;
        DateTime nextLyricAttempt=DateTime.MinValue;
        int lyricCacheGeneration=-1, lyricRequestGeneration=-1;
        bool lyricCacheComplete, legacyLyricsLoaded;
        string onlineLyricPath, legacyLyricPath;
        double lyricPosition;
        int shownLyricIndex=-1;
        bool lyricPlaying;
        List<LyricLine> lyrics=new List<LyricLine>();
        void BuildMusicWidget(double x,double y){
            musicWidget=new DesktopWidget(this,config.Widgets.Music,"网易云音乐 · SilverDock",MusicWaterVisual.WidthDip+32,x,y) {
                FontFamily=MusicFontFamily
            };
            musicSurface=CreateMusicSurface();
            musicWidget.Add(musicSurface);
            BuildOrbitHeader();

            previousButton=MusicButton("上一首",delegate{MediaCommand("previous");},39,38,19,false);
            playButton=MusicButton("播放或暂停",delegate{MediaCommand("toggle");},46,46,23,false,false);
            musicPlayVisual=new MusicPlayVisual();
            playButton.Content=musicPlayVisual;
            nextButton=MusicButton("下一首",delegate{MediaCommand("next");},39,38,19,false);
            previousButton.Content=TransportMark("previous");
            nextButton.Content=TransportMark("next");
            SetPlayMark("play");
            var controls=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            playButton.Margin=new Thickness(13,0,13,0);
            controls.Children.Add(previousButton);controls.Children.Add(playButton);controls.Children.Add(nextButton);
            AddMusicElement(controls,88);
            AddVolumeControl();

            seek=new Slider {Minimum=0,Maximum=1,Value=0,SmallChange=1,LargeChange=5};
            System.Windows.Automation.AutomationProperties.SetName(seek,"播放进度");
            StyleMusicProgress(seek);
            BindMusicSeek();
            AddMusicElement(seek,MusicWaterVisual.SeekTop);
            double railWidth=MusicWaterVisual.SeekWidth-MusicWaterVisual.SeekThumbWidth;
            mediaTime=MusicText(10.5,1,railWidth);
            durationTime=MusicText(10.5,.93,railWidth);
            durationTime.TextAlignment=TextAlignment.Right;
            foreach(var label in new[]{mediaTime,durationTime}){
                Typography.SetNumeralAlignment(label,FontNumeralAlignment.Tabular);
                AddMusicElement(label,154);
            }
            songTitle=MusicText(19,1,251);songTitle.FontWeight=FontWeights.SemiBold;AddMusicElement(songTitle,176);
            songArtist=MusicText(12,.94,220);AddMusicElement(songArtist,202);
            BuildLyricPanel();
            BindMusicMotion();
            ShowMusicTheme(MusicTheme.Find(config.Widgets.MusicTheme)??MusicTheme.Default);
            SetTimeline(false,0,0,"等待真实播放进度；客户端未提供进度时，请在音乐设置中扫码直连");
            UpdateMusicSpacing();
            musicWidget.KeepVisible();
        }

        void AddMusicElement(FrameworkElement element,double top){
            element.VerticalAlignment=VerticalAlignment.Top;
            var margin=element.Margin;
            element.Margin=new Thickness(margin.Left,top,margin.Right,margin.Bottom);
            musicSurface.Children.Add(element);
        }

        TextBlock MusicText(double size,double opacity,double width){
            return new TextBlock {Width=width,FontSize=size,Opacity=opacity,TextAlignment=TextAlignment.Center,
                TextTrimming=TextTrimming.CharacterEllipsis,HorizontalAlignment=HorizontalAlignment.Center,IsHitTestVisible=false};
        }
        static void SetMusicToolTip(FrameworkElement element,string text){
            var tip=element.ToolTip as ToolTip;
            if(tip==null)element.ToolTip=new ToolTip {Content=text,FontFamily=MusicFontFamily};
            else tip.Content=text;
        }
        void SetTransport(bool previous,bool toggle,bool next){bool busy=commandBusy||(config.Widgets.MusicSource!="client"&&config.Widgets.MusicSource!="local"&&directBusy);previousButton.IsEnabled=previous&&!busy;playButton.IsEnabled=toggle&&!busy;nextButton.IsEnabled=next&&!busy;foreach(var button in new[]{previousButton,playButton,nextButton})button.Opacity=button.IsEnabled?1:.35;}
        void SetTimeline(bool enabled,double total,double position,string hint){
            canSeek=enabled&&total>0;seek.IsEnabled=canSeek;seek.Opacity=canSeek?1:.35;SetMusicToolTip(seek,hint);
            System.Windows.Controls.ToolTipService.SetShowOnDisabled(seek,true);
            if(seekDragging&&(!canSeek||seekTrack!=activeTrack))seekDragging=false;
            mediaTime.Visibility=durationTime.Visibility=total>0?Visibility.Visible:Visibility.Hidden;
            seekHead.Visibility=total>0?Visibility.Visible:Visibility.Hidden;
            if(!seekDragging){seek.Maximum=Math.Max(1,total);seek.Value=Math.Max(0,Math.Min(seek.Maximum,position));}
            if(total>0){
                mediaTime.TextAlignment=TextAlignment.Left;
                durationTime.Text=TimeText(total);
                mediaTime.Text=TimeText(seekDragging?seek.Value:position);
            }
            RefreshMusicProgress();
        }

        void RefreshMusicProgress(){
            bool hasTime=durationTime!=null&&durationTime.Visibility==Visibility.Visible;
            musicWater.SetProgress(seek.Maximum>0?seek.Value/seek.Maximum:0,hasTime,
                canSeek&&(seek.IsMouseOver||seekDragging||seek.IsKeyboardFocused));
        }

        void BindMusicSeek(){
            seek.ValueChanged+=delegate{
                if(seekDragging)mediaTime.Text=TimeText(seek.Value);
                RefreshMusicProgress();
            };
            seek.MouseEnter+=delegate{RefreshMusicProgress();};
            seek.MouseLeave+=delegate{RefreshMusicProgress();};
            seek.IsKeyboardFocusedChanged+=delegate{RefreshMusicProgress();};
            seek.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(!canSeek)return;
                var track=(Track)seek.Template.FindName("PART_Track",seek);
                seekTrack=activeTrack;seekDragging=true;
                if(track.Thumb.IsMouseOver)return;
                seek.Focus();
                if(!seek.CaptureMouse()){seekDragging=false;return;}
                seek.Value=track.ValueFromPoint(e.GetPosition(track));
                e.Handled=true;
            };
            seek.MouseMove+=delegate(object sender,MouseEventArgs e){
                if(!seekDragging||!seek.IsMouseCaptured)return;
                var track=(Track)seek.Template.FindName("PART_Track",seek);
                seek.Value=track.ValueFromPoint(e.GetPosition(track));
            };
            seek.PreviewMouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                if(!seek.IsMouseCaptured)return;
                var track=(Track)seek.Template.FindName("PART_Track",seek);
                if(seekDragging)seek.Value=track.ValueFromPoint(e.GetPosition(track));
                CommitMusicSeek();seek.ReleaseMouseCapture();e.Handled=true;
            };
            seek.AddHandler(Thumb.DragCompletedEvent,new DragCompletedEventHandler(delegate{CommitMusicSeek();}));
            seek.LostMouseCapture+=delegate{CommitMusicSeek();};
            seek.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(canSeek&&IsSeekKey(e.Key)){seekTrack=activeTrack;seekDragging=true;}
            };
            seek.PreviewKeyUp+=delegate(object sender,KeyEventArgs e){if(IsSeekKey(e.Key))CommitMusicSeek();};
        }

        static bool IsSeekKey(Key key){
            return key==Key.Left||key==Key.Right||key==Key.Up||key==Key.Down
                ||key==Key.Home||key==Key.End||key==Key.PageUp||key==Key.PageDown;
        }

        async void CommitMusicSeek(){
            if(!seekDragging)return;seekDragging=false;if(!canSeek||seekTrack!=activeTrack)return;
            double position=seek.Value;
            try {if(config.Widgets.MusicSource=="local"&&localPlayer!=null&&localStarted){localPlayer.Position=TimeSpan.FromSeconds(position);return;}
                if(DirectMode&&directPlayer!=null&&directStarted){directPlayer.Position=TimeSpan.FromSeconds(position);return;}
                if(clientTimeline){if(!await ClientMusicLink.Seek(position,trackName,seek.Maximum))SetMusicStatus("网易云未确认跳转，请重试；试听歌曲可能限制可调整范围");return;}
                var session=mediaSession;if(session!=null&&!await session.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(position).Ticks))SetMusicStatus("网易云未接受进度调整，可切换扫码直连播放");
            }catch(Exception ex){SetMusicStatus("进度调整失败："+ex.Message);}
        }
        void UpdateClientFallback(){
            clientTimeline=false;
            lyricPlaying=false;shownLyricIndex=-1;lyricPosition=0;
            bool running;string title=ClientMusicControl.CurrentTitle(out running);var parts=ClientMusicControl.SplitTitle(title);
            string key=title.Length>0?"client:"+title:"";
            if(activeTrack!=key){lyricGeneration++;activeTrack=key;lyrics.Clear();lyricCurrent.Text="";lyricNext.Text="";}
            trackName=parts[0];artistName=parts[1];songTitle.Text=trackName;songArtist.Text=artistName;
            musicBackend=running?"client-shortcuts":"idle";SetPlayMark("toggle");SetTransport(running,running,running);
            SetMusicToolTip(playButton,running?"播放 / 暂停网易云（Ctrl+Alt+P）":"请先点击网易云图标启动客户端");
            SetMusicToolTip(previousButton,"上一首（Ctrl+Alt+←）");SetMusicToolTip(nextButton,"下一首（Ctrl+Alt+→）");
            SetTimeline(false,0,0,"当前网易云未开放进度接口。音乐设置 → 扫码连接网易云后，可调整进度并同步歌词。");
        }
        void WriteMusicState(){try{
            string state="backend="+musicBackend+" skin="+(displayedMusicTheme==null?"":displayedMusicTheme.Key)+" previous="+previousButton.IsEnabled+" toggle="+playButton.IsEnabled+" next="+nextButton.IsEnabled+" canSeek="+canSeek+" duration="+seek.Maximum+" title="+trackName+" artist="+artistName+" lyricLines="+lyrics.Count+" lyricTiming="+(shownLyricIndex>=0 && shownLyricIndex<lyrics.Count?(lyrics[shownLyricIndex].HasWordTiming?"word":"line"):"none")+" lyricIndex="+shownLyricIndex+" position5s="+(5*Math.Floor(lyricPosition/5))+" playing="+lyricPlaying+" lyricVisible="+(!String.IsNullOrWhiteSpace(lyricCurrent.Text))+" lastCommand="+lastMusicCommand;
            if(state==lastMusicState)return;lastMusicState=state;File.WriteAllText(Path.Combine(MusicPaths.Data,"music-control-state.txt"),state);
        }catch{}}
        void OpenNetEase(){try{if(config.Widgets.ClientLyricsLink&&ClientMusicLink.Launch(config.Widgets.ClientLyricsExecutable))return;System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe","shell:AppsFolder\\1F8B0F94.122165AE053F_j2p0p5q0044a6!CLOUDMUSIC"){UseShellExecute=true});}catch(Exception ex){MessageBox.Show("网易云暂时无法打开："+ex.Message,"SilverDock");}}
        async void InitMedia(){try{mediaManager=await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();}catch{}}
        async void UpdateMusic(){
            if(config.Widgets.MusicSource=="local"){UpdateLocalMusic();return;}
            if(config.Widgets.MusicSource!="client"){UpdateDirectMusic();return;}
            if(mediaBusy || WidgetClosing)return;mediaBusy=true;
            try {
                if(await UpdateClientLyrics())return;
                if(WidgetClosing||config.Widgets.MusicSource!="client")return;
                clientTimeline=false;
                GlobalSystemMediaTransportControlsSession selected=null;var sessions=mediaManager==null?null:mediaManager.GetSessions();
                for(int i=0;sessions!=null&&i<sessions.Count;i++) {
                    string source=sessions[i].SourceAppUserModelId.ToLowerInvariant();
                    if(source.Contains("cloudmusic") || source.Contains("netease") || source.Contains("1f8b0f94.122165ae053f")){selected=sessions[i];break;}
                }
                mediaSession=selected;
                if(selected==null){UpdateClientFallback();return;}
                var info=selected.GetPlaybackInfo();bool playing=info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                lyricPlaying=playing;
                musicBackend="smtc";SetPlayMark(playing?"pause":"play");SetTransport(info.Controls.IsPreviousEnabled,info.Controls.IsPlayPauseToggleEnabled,info.Controls.IsNextEnabled);
                var timeline=selected.GetTimelineProperties();double total=timeline.EndTime.TotalSeconds;
                double position=timeline.Position.TotalSeconds;
                if(playing)position+=Math.Max(0,(DateTimeOffset.UtcNow-timeline.LastUpdatedTime).TotalSeconds);
                position=Math.Max(0,Math.Min(Math.Max(total,0),position));
                SetTimeline(info.Controls.IsPlaybackPositionEnabled,total,position,info.Controls.IsPlaybackPositionEnabled?"点击或拖动进度条调整播放位置":"当前媒体会话仅提供进度显示");
                if(DateTime.UtcNow>=nextProperties){
                    nextProperties=DateTime.UtcNow.AddSeconds(2);var properties=await selected.TryGetMediaPropertiesAsync();
                    if(WidgetClosing || config.Widgets.MusicSource!="client")return;
                    string key=properties.Title+"\n"+properties.Artist;
                    if(key!=activeTrack){BeginMusicTransition();lyricGeneration++;activeTrack=key;trackName=properties.Title;artistName=properties.Artist;songTitle.Text=String.IsNullOrWhiteSpace(trackName)?"网易云音乐":trackName;songArtist.Text=artistName;
                        lyrics.Clear();lyricCurrent.Text="";lyricNext.Text="";nextLyricAttempt=DateTime.MinValue;
                    }
                }
                EnsureTrackLyrics(activeTrack,trackName,artistName,total);ShowTimedLyrics(position);
            }catch{if(!WidgetClosing&&config.Widgets.MusicSource=="client"){mediaSession=null;UpdateClientFallback();}}finally{mediaBusy=false;}
        }
        void ShowTimedLyrics(double position){
            lyricPosition=position;
            SampleLyricFlow(position);
        }
        bool LoadCachedLyrics(string path) {
            try {
                if(!File.Exists(path))return false;
                var parsed=LrcParser.Parse(File.ReadAllText(path,Encoding.UTF8));
                if(parsed.Count==0)return false;
                lyrics=parsed;
                return true;
            }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        }
        static bool MatchesLegacyLyrics(List<LyricLine> cached,string content) {
            if(String.IsNullOrWhiteSpace(content))return false;
            var rows=LrcParser.Parse(content);
            if(rows.Count!=cached.Count)return false;
            for(int i=0;i<rows.Count;i++)
                if(rows[i].Text!=cached[i].Text || Math.Abs(rows[i].Seconds-cached[i].Seconds)>.0005)return false;
            return true;
        }
        static void SaveLyricFile(string path,string content) {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                File.WriteAllText(temporary,content,Encoding.UTF8);
                if(File.Exists(path))File.Replace(temporary,path,null);
                else File.Move(temporary,path);
            }finally{if(File.Exists(temporary))File.Delete(temporary);}
        }
        async void EnsureTrackLyrics(string key,string title,string artist,double duration,string cacheKey=null,string id=null){
            if(String.IsNullOrEmpty(key))return;
            int generation=lyricGeneration;
            if(lyricCacheGeneration!=generation) {
                legacyLyricPath=LyricCache(cacheKey??key);
                string trackPath=cacheKey==null?legacyLyricPath:LyricCache(key);
                onlineLyricPath=Path.ChangeExtension(legacyLyricPath,".online.lrc");
                lyricCacheGeneration=generation;
                nextLyricAttempt=DateTime.MinValue;
                legacyLyricsLoaded=false;
                lyricCacheComplete=LoadCachedLyrics(Path.ChangeExtension(trackPath,".import.lrc"))
                    || lyrics.Count>0 || (trackPath!=legacyLyricPath && LoadCachedLyrics(trackPath));
                if(!lyricCacheComplete) {
                    if(LoadCachedLyrics(onlineLyricPath))
                        lyricCacheComplete=lyrics.Any(line=>line.HasWordTiming)
                            || File.GetLastWriteTimeUtc(onlineLyricPath)>DateTime.UtcNow.AddDays(-7);
                    else {
                        legacyLyricsLoaded=LoadCachedLyrics(legacyLyricPath);
                        lyricCacheComplete=legacyLyricsLoaded && lyrics.Any(line=>line.HasWordTiming);
                    }
                }
            }
            if(lyricCacheComplete||lyricRequestGeneration==generation||DateTime.UtcNow<nextLyricAttempt)return;
            if(!config.Widgets.AutoLyrics||String.IsNullOrWhiteSpace(title)||String.IsNullOrWhiteSpace(artist))return;
            lyricRequestGeneration=generation;
            nextLyricAttempt=DateTime.UtcNow.AddSeconds(45);
            try{
                if(id==null)id=key.StartsWith("direct:",StringComparison.Ordinal)?key.Substring(7):"";
                var result=await MusicBridge.Call("lyrics",new{id=id,title=title,artist=artist,duration=duration,compareLegacy=legacyLyricsLoaded});
                if(WidgetClosing||activeTrack!=key||generation!=lyricGeneration)return;
                string content=WidgetHttp.Text(result,"lyric");var parsed=LrcParser.Parse(content);
                if(parsed.Count>0){
                    bool timed=parsed.Any(line=>line.HasWordTiming);
                    bool checkedTiming=result.ContainsKey("checkedWordTiming") && Object.Equals(result["checkedWordTiming"],true);
                    if(legacyLyricsLoaded) {
                        // Older releases stored automatic downloads and user imports at the same path.
                        if(!timed || (!MatchesLegacyLyrics(lyrics,WidgetHttp.Text(result,"legacyLyric"))
                            && !MatchesLegacyLyrics(lyrics,WidgetHttp.Text(result,"plainLyric")))) {
                            lyricCacheComplete=timed?!String.IsNullOrWhiteSpace(WidgetHttp.Text(result,"legacyLyric")):checkedTiming;
                            if(!timed && checkedTiming && MatchesLegacyLyrics(lyrics,content))
                                SaveLyricFile(onlineLyricPath,content);
                            return;
                        }
                    }
                    lyrics=parsed;
                    lyricCacheComplete=timed||checkedTiming;
                    if(lyricCacheComplete)SaveLyricFile(onlineLyricPath,content);
                    else if(!File.Exists(legacyLyricPath)){
                        SaveLyricFile(legacyLyricPath,content);
                        legacyLyricsLoaded=true;
                    }
                }
                else if(result.ContainsKey("instrumental")&&(bool)result["instrumental"]){nextLyricAttempt=DateTime.UtcNow.AddHours(1);}
            }catch{if(!WidgetClosing&&activeTrack==key&&generation==lyricGeneration && lyrics.Count==0)SetMusicStatus("歌词暂时无法获取，将自动重试");}
            finally{if(lyricRequestGeneration==generation)lyricRequestGeneration=-1;}
        }
        static string TimeText(double seconds){var t=TimeSpan.FromSeconds(Math.Max(0,seconds));return ((int)t.TotalMinutes).ToString("00")+":"+t.Seconds.ToString("00");}
        async void MediaCommand(string command){
            if(commandBusy||(config.Widgets.MusicSource!="client"&&config.Widgets.MusicSource!="local"&&directBusy))return;
            if(config.Widgets.MusicSource=="local"){LocalCommand(command);return;}
            if(config.Widgets.MusicSource!="client"){DirectCommand(command);return;}
            commandBusy=true;SetTransport(false,false,false);
            try{var session=mediaSession;bool accepted=false;
                if(session!=null){if(command=="previous")accepted=await session.TrySkipPreviousAsync();else if(command=="next")accepted=await session.TrySkipNextAsync();else accepted=await session.TryTogglePlayPauseAsync();}
                if(!accepted)accepted=ClientMusicControl.Send(command);
                lastMusicCommand=command+" accepted="+accepted;
                if(!accepted)SetMusicStatus("控制未发出：请确认网易云已启动，并松开键盘修饰键");
                else {SetMusicStatus("已控制网易云客户端");await Task.Delay(220);}
            }catch(Exception ex){SetMusicStatus("音乐控制失败："+ex.Message);}finally{commandBusy=false;nextProperties=DateTime.MinValue;UpdateMusic();}
        }
        string LyricCache(string key){using(var sha=SHA256.Create()){string name=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-","");return Path.Combine(MusicPaths.Data,"Lyrics",name+".lrc");}}
        void ImportLyrics(){
            var dialog=new Microsoft.Win32.OpenFileDialog {Title="导入当前歌曲的歌词",Filter="同步歌词|*.lrc;*.yrc"};
            if(dialog.ShowDialog(musicWidget)!=true)return;
            try {
                string text=File.ReadAllText(dialog.FileName,Encoding.UTF8);var parsed=LrcParser.Parse(text);
                if(parsed.Count==0){MessageBox.Show("这个文件没有可识别的时间标签，例如 [00:12.50]。","SilverDock");return;}
                lyricGeneration++;lyrics=parsed;lyricCurrent.Text="";lyricNext.Text="";
                if(activeTrack.Length>0)SaveLyricFile(Path.ChangeExtension(LyricCache(activeTrack),".import.lrc"),text);
            }catch(Exception ex){MessageBox.Show("歌词无法读取："+ex.Message,"SilverDock");}
        }
    }
}
