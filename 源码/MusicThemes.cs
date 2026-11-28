using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media;

namespace SilverDock {
    public sealed class MusicThemePreference {
        public string Track { get; set; }
        public string Theme { get; set; }
    }

    sealed class MusicTheme {
        public readonly string Key, Name;
        public readonly Color Accent, Light, Shade, Reflection;
        public readonly int FocusBand;
        public readonly double Waves, WaveSpeed, Motion, Attack, Decay, ColorVividness;

        public MusicTheme(string key,string name,uint accent,uint light,uint shade,uint reflection,
            int focusBand,double waves,double waveSpeed,double motion,double attack,double decay)
            :this(key,name,FromRgb(accent),FromRgb(light),FromRgb(shade),FromRgb(reflection),
                focusBand,waves,waveSpeed,motion,attack,decay,0) {}

        MusicTheme(string key,string name,Color accent,Color light,Color shade,Color reflection,
            int focusBand,double waves,double waveSpeed,double motion,double attack,double decay,double vividness) {
            Key=key; Name=name; Accent=accent; Light=light; Shade=shade; Reflection=reflection;
            FocusBand=focusBand; Waves=waves; WaveSpeed=waveSpeed; Motion=motion; Attack=attack; Decay=decay;
            ColorVividness=vividness;
        }

        public MusicTheme WithVividness(double amount) {
            if(amount==0)return this;
            return new MusicTheme(Key,Name,WidgetColors.Vivid(Accent,amount,.19),WidgetColors.Vivid(Light,amount,.23),
                WidgetColors.Vivid(Shade,amount,.22),WidgetColors.Vivid(Reflection,amount,.21),
                FocusBand,Waves,WaveSpeed,Motion,Attack,Decay,amount);
        }

        static Color FromRgb(uint hex) {
            return Color.FromRgb((byte)(hex>>16),(byte)(hex>>8),(byte)hex);
        }

        public static readonly MusicTheme[] All = {
            new MusicTheme("sakura","治愈樱花风",0x84334f,0x9a4564,0x392138,0x964c39,   8,2.2,2.45, .81,.10,.45),
            new MusicTheme("astral","星海幻想风",0x404e96,0x5262a3,0x202445,0x286982,   6,2.9,3.23,1.01,.076,.34),
            new MusicTheme("cyber","赛博电子风",0x77299d,0x8646a0,0x2a1743,0x0e6e83,  10,4.6,5.7, 1.35,.029,.22),
            new MusicTheme("rain","伤感雨夜风",0x245782,0x316590,0x172a41,0x3a7193,  12,3.7,3.76, .85,.058,.42),
            new MusicTheme("rock","摇滚热血风",0x9d332b,0xad4036,0x3b171e,0xa44d28,    1,3.5,5.05,1.57,.023,.21),
            new MusicTheme("ink","古风水墨风",0x161616,0x4b4b4b,0x101010,0x717171,     5,1.85,2.1, .69,.115,.51)
        };

        public static MusicTheme Default { get { return All[1]; } }
        public static MusicTheme Find(string key) { return All.FirstOrDefault(theme=>theme.Key==key); }

        static readonly KeyValuePair<string,Regex>[] Rules = {
            Rule("ink", @"古风|国风|中国风|古琴|古筝|国乐|戏腔|民乐|武侠|chinese traditional|guzheng|guqin"),
            Rule("cyber", @"电子|电音|舞曲|赛博|浩室|电子舞曲|(?<![a-z])(?:electronic|electronica|edm|techno|trance|house|dubstep|dnb|synthwave|drum\s*(?:and|&)\s*bass|drum\s*'\s*n\s*'\s*bass)(?![a-z])"),
            Rule("rock", @"摇滚|朋克|重金属|金属乐|热血|燃曲|(?<![a-z])(?:rock|metal|punk|grunge|hardcore)(?![a-z])"),
            Rule("rain", @"悲伤|伤感|忧郁|心碎|失恋|emo歌|(?<![a-z])(?:sad|melancholy|heartbreak|blues|emo)(?![a-z])"),
            Rule("sakura", @"治愈|舒缓|轻柔|温柔|轻音乐|新世纪|民谣|放松|舒心|(?<![a-z])(?:acoustic|folk|chill|lo[\s-]*fi|healing|relax(?:ing)?|new age)(?![a-z])"),
            Rule("astral", @"梦幻|空灵|氛围音乐|太空|星空|星际|(?<![a-z])(?:ambient|dream[\s-]*pop|ethereal|space music)(?![a-z])")
        };

        static KeyValuePair<string,Regex> Rule(string key,string pattern) {
            return new KeyValuePair<string,Regex>(key,new Regex(pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant));
        }

        public static MusicTheme Match(string text) {
            if(String.IsNullOrWhiteSpace(text))return null;
            foreach(var rule in Rules)if(rule.Value.IsMatch(text))return Find(rule.Key);
            return null;
        }
    }

    public partial class DockWindow {
        string themeTrack="", themeSource="", themeTitle="";
        string localThemeTrack="";
        MusicTheme localTaggedTheme;

        async void LoadLocalMusicGenre(string file,string key) {
            localThemeTrack=key;
            string folder=Path.GetDirectoryName(file);
            string root=(config.Widgets.LocalFolder??"").TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            string subfolder=folder!=null&&folder.StartsWith(root,StringComparison.OrdinalIgnoreCase)?folder.Substring(root.Length):"";
            localTaggedTheme=MusicTheme.Match(subfolder);
            themeTrack="";
            try {
                var storedFile=await Windows.Storage.StorageFile.GetFileFromPathAsync(file);
                var properties=await storedFile.Properties.GetMusicPropertiesAsync();
                var genre=MusicTheme.Match(String.Join(" / ",properties.Genre));
                if(genre==null||WidgetClosing||activeTrack!=key||config.Widgets.MusicSource!="local")return;
                localTaggedTheme=genre;
                themeTrack="";
                RefreshMusicTheme();
            }catch{}
        }
        MusicTheme suggestedMusicTheme=MusicTheme.Default;
        readonly Dictionary<string,MusicTheme> onlineMusicThemes=new Dictionary<string,MusicTheme>(StringComparer.Ordinal);

        string MusicThemeTrackKey() {
            if(String.IsNullOrEmpty(activeTrack)||String.IsNullOrWhiteSpace(songTitle.Text))return "";
            if(String.IsNullOrWhiteSpace(songArtist.Text))return activeTrack;
            return "song\n"+songTitle.Text.Trim().ToLowerInvariant()+"\n"+songArtist.Text.Trim().ToLowerInvariant();
        }

        MusicThemePreference MusicPreference(string key) {
            var preferred=config.Widgets.MusicThemePreferences.Find(item=>item!=null&&item.Track==key);
            if(preferred!=null)return preferred;
            string oldKey=config.Widgets.MusicSource=="client"?"client\n"+songTitle.Text.Trim()+"\n"+songArtist.Text.Trim():activeTrack;
            return config.Widgets.MusicThemePreferences.Find(item=>item!=null&&item.Track==oldKey);
        }

        void RefreshMusicTheme() {
            string key=MusicThemeTrackKey(), source=config.Widgets.MusicSource, title=songTitle.Text;
            if(key==themeTrack&&source==themeSource&&title==themeTitle)return;
            themeTrack=key;themeSource=source;themeTitle=title;
            MusicTheme fromMetadata=source=="local"&&activeTrack==localThemeTrack?localTaggedTheme:null;
            var fallback=fromMetadata??MusicTheme.Match(title)??MusicTheme.Default;
            suggestedMusicTheme=fallback;

            if(key.Length>0&&onlineMusicThemes.TryGetValue(key,out fromMetadata)) {
                suggestedMusicTheme=fromMetadata??fallback;
            } else if(key.Length>0&&(source=="client"||source=="recommend"||source=="liked")) {
                string id=source=="client"?"":directId;
                string artist=songArtist.Text;
                if(id.Length>0||!String.IsNullOrWhiteSpace(artist)) {
                    // Keep the current skin while a new song's tags are loading.
                    if(displayedMusicTheme!=null)suggestedMusicTheme=displayedMusicTheme;
                    ReadOnlineMusicTheme(key,source,title,artist,id,fallback);
                }
            }
            ApplySelectedMusicTheme();
        }

        bool IsCurrentThemeTrack(string key,string source) {
            return !WidgetClosing&&config.Widgets.MusicSource==source&&MusicThemeTrackKey()==key;
        }

        async void ReadOnlineMusicTheme(string key,string source,string title,string artist,string id,MusicTheme fallback) {
            try {
                var request=MusicBridge.Call("theme",new{id=id,title=title,artist=artist,duration=canSeek?seek.Maximum:0});
                if(await Task.WhenAny(request,Task.Delay(3500))!=request&&IsCurrentThemeTrack(key,source)) {
                    suggestedMusicTheme=fallback;
                    ApplySelectedMusicTheme();
                }
                var result=await request;
                var theme=MusicTheme.Match(WidgetHttp.Text(result,"genres"))??MusicTheme.Match(WidgetHttp.Text(result,"tags"));
                if(onlineMusicThemes.Count>=256)onlineMusicThemes.Clear();
                onlineMusicThemes[key]=theme;
                if(!IsCurrentThemeTrack(key,source))return;
                suggestedMusicTheme=theme??fallback;
            } catch {
                if(!IsCurrentThemeTrack(key,source))return;
                suggestedMusicTheme=fallback;
            }
            ApplySelectedMusicTheme();
        }

        void ApplySelectedMusicTheme() {
            var preference=themeTrack.Length==0?null:MusicPreference(themeTrack);
            var theme=MusicTheme.Find(config.Widgets.MusicTheme);
            if(theme==null&&preference!=null)theme=MusicTheme.Find(preference.Theme);
            ShowMusicTheme(theme??suggestedMusicTheme);
        }

        void ChooseSongTheme(string value) {
            string key=MusicThemeTrackKey();
            if(key.Length==0)return;
            var preferences=config.Widgets.MusicThemePreferences;
            preferences.RemoveAll(item=>item!=null&&item.Track==key);
            if(value!="auto")preferences.Add(new MusicThemePreference{Track=key,Theme=value});
            RefreshMusicTheme();
            ApplySelectedMusicTheme();
            Save();
        }

        void AddMusicThemePicker() {
            musicThemePicker=MusicButton("切换当前歌曲风格",delegate {
                UpdateSongThemeMenu(musicThemePicker.ContextMenu);
                musicThemePicker.ContextMenu.PlacementTarget=musicThemePicker;
                musicThemePicker.ContextMenu.IsOpen=true;
            },36,36,18,false,false);
            musicThemePickerVisual=new MusicThemePickerVisual();
            musicThemePicker.Content=musicThemePickerVisual;
            musicThemePicker.HorizontalAlignment=System.Windows.HorizontalAlignment.Left;
            musicThemePicker.VerticalAlignment=System.Windows.VerticalAlignment.Top;
            musicThemePicker.Margin=new System.Windows.Thickness(11,13,0,0);
            SetMusicToolTip(musicThemePicker,"切换这首歌的风格");
            musicThemePicker.Visibility=System.Windows.Visibility.Collapsed;
            musicThemePicker.ContextMenu=new ContextMenu {FontFamily=MusicFontFamily};
            foreach(MenuItem item in BuildSongThemeMenu().Items.Cast<MenuItem>().ToArray()) {
                ((System.Windows.Controls.ItemsControl)item.Parent).Items.Remove(item);
                musicThemePicker.ContextMenu.Items.Add(item);
            }
        }

        void UpdateMusicThemePicker() {
            if(musicThemePicker==null||songTitle==null)return;
            bool available=musicOrbit.Expanded&&!String.IsNullOrWhiteSpace(songTitle.Text)
                &&MusicTheme.Find(config.Widgets.MusicTheme)==null;
            musicThemePicker.Visibility=available?System.Windows.Visibility.Visible:System.Windows.Visibility.Collapsed;
        }

        MenuItem BuildSongThemeMenu() {
            var menu=new MenuItem {Header="当前歌曲皮肤"};
            var auto=new MenuItem {Header="自动识别",IsCheckable=true,Tag="auto"};
            menu.Items.Add(auto);
            foreach(var theme in MusicTheme.All)menu.Items.Add(new MenuItem{Header=theme.Name,IsCheckable=true,Tag=theme.Key});
            foreach(MenuItem item in menu.Items)item.Click+=delegate{ChooseSongTheme((string)item.Tag);};
            return menu;
        }

        void UpdateSongThemeMenu(ItemsControl menu) {
            string key=MusicThemeTrackKey();
            menu.IsEnabled=key.Length>0&&MusicTheme.Find(config.Widgets.MusicTheme)==null;
            var preference=MusicPreference(key);
            foreach(MenuItem item in menu.Items)item.IsChecked=(string)item.Tag==(preference==null?"auto":preference.Theme);
        }

        void AddMusicThemeSettings(Panel panel) {
            var label=new TextBlock {Text="音乐皮肤",Margin=new System.Windows.Thickness(0,8,0,4)};
            panel.Children.Add(label);
            var selector=new ComboBox {Padding=new System.Windows.Thickness(6),SelectedValuePath="Tag"};
            System.Windows.Automation.AutomationProperties.SetLabeledBy(selector,label);
            selector.Items.Add(new ComboBoxItem{Content="随歌曲自动切换",Tag="auto"});
            foreach(var theme in MusicTheme.All)selector.Items.Add(new ComboBoxItem{Content=theme.Name,Tag=theme.Key});
            selector.SelectedValue=MusicTheme.Find(config.Widgets.MusicTheme)==null?"auto":config.Widgets.MusicTheme;
            selector.SelectionChanged+=delegate {
                if(selector.SelectedValue==null)return;
                config.Widgets.MusicTheme=(string)selector.SelectedValue;
                ApplySelectedMusicTheme();Save();
            };
            panel.Children.Add(selector);
            var motion=new CheckBox {Content="播放时启用水面和播放器律动",IsChecked=config.Widgets.AnimateMusicTheme,Margin=new System.Windows.Thickness(0,7,0,4)};
            motion.Click+=delegate{config.Widgets.AnimateMusicTheme=motion.IsChecked==true;Save();};
            panel.Children.Add(motion);
            var strengthLabel=new TextBlock {Text="律动强度",Margin=new System.Windows.Thickness(0,7,0,2)};
            panel.Children.Add(strengthLabel);
            var strength=new Slider {Minimum=DesktopWidgetConfig.MinMusicMotion,Maximum=DesktopWidgetConfig.MaxMusicMotion,
                Value=config.Widgets.MusicMotionStrength,
                TickFrequency=.2,IsSnapToTickEnabled=true,Width=175,HorizontalAlignment=System.Windows.HorizontalAlignment.Left};
            System.Windows.Automation.AutomationProperties.SetLabeledBy(strength,strengthLabel);
            strength.ValueChanged+=delegate {config.Widgets.MusicMotionStrength=strength.Value;Save();};
            panel.Children.Add(strength);
        }
    }
}
