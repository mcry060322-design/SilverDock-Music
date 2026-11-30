using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace SilverDock {
    public class WidgetLayout {
        public double X {get;set;} public double Y {get;set;}
        public bool HasCustomPosition {get;set;}
        public double Scale {get;set;} public double Opacity {get;set;}
        public const double DefaultVividness=.65;
        public double ColorVividness {get;set;}
        public bool Locked {get;set;} public bool Visible {get;set;}

        public WidgetLayout() {
            X=Y=-1;
            Scale=Opacity=1;
            ColorVividness=DefaultVividness;
            Visible=true;
        }

        public void Normalize() {
            if(Double.IsNaN(Scale)||Double.IsInfinity(Scale))Scale=1;
            if(Double.IsNaN(Opacity)||Double.IsInfinity(Opacity))Opacity=1;
            if(Double.IsNaN(ColorVividness)||Double.IsInfinity(ColorVividness))ColorVividness=DefaultVividness;
            Scale=Math.Max(.65,Math.Min(1.6,Scale));
            Opacity=Math.Max(.35,Math.Min(1,Opacity));
            ColorVividness=Math.Max(0,Math.Min(1,ColorVividness));
            if(Double.IsNaN(X)||Double.IsInfinity(X)) { X=-1; HasCustomPosition=false; }
            if(Double.IsNaN(Y)||Double.IsInfinity(Y)) { Y=-1; HasCustomPosition=false; }
        }

        internal double ResolveX(double fallback) {return HasCustomPosition||X>=0?X:fallback;}
        internal double ResolveY(double fallback) {return HasCustomPosition||Y>=0?Y:fallback;}

        internal void RecordPosition(double x,double y) {
            X=x;
            Y=y;
            HasCustomPosition=true;
        }
    }

    static class WidgetColors {
        // Lift HSL lightness and chroma separately, keeping the theme hue and grayscale inks.
        public static Color Vivid(Color color,double amount,double lightnessGain) {
            if(amount==0)return color;
            double low=Math.Min(color.R,Math.Min(color.G,color.B))/255d;
            double high=Math.Max(color.R,Math.Max(color.G,color.B))/255d;
            double lightness=(low+high)/2;
            double newLightness=Math.Min(1,lightness+amount*lightnessGain);
            double chroma=high-low;
            if(chroma==0) {
                byte gray=Channel(newLightness);
                return Color.FromArgb(color.A,gray,gray,gray);
            }

            double saturation=chroma/(1-Math.Abs(2*lightness-1));
            double vividSaturation=saturation+(1-saturation)*amount*.32;
            double vividChroma=(1-Math.Abs(2*newLightness-1))*vividSaturation;
            double vividLow=newLightness-vividChroma/2;
            double factor=vividChroma/chroma;
            return Color.FromArgb(color.A,
                Channel(vividLow+(color.R/255d-low)*factor),
                Channel(vividLow+(color.G/255d-low)*factor),
                Channel(vividLow+(color.B/255d-low)*factor));
        }

        static byte Channel(double value) {
            return (byte)Math.Round(255*Math.Max(0,Math.Min(1,value)));
        }
    }
    public class DesktopWidgetConfig {
        public WidgetLayout Music {get;set;}

        public bool AutoLyrics {get;set;} public double LyricOffset {get;set;}
        public string MusicSource {get;set;}
        public bool MusicOnlyVolume {get;set;}
        double musicVolume = .7;
        public double MusicVolume {
            get {return musicVolume;}
            set {musicVolume=Double.IsNaN(value)||Double.IsInfinity(value) ? .7 : Math.Max(0,Math.Min(1,value));}
        }
        public string MusicTheme {get;set;}
        public bool AnimateMusicTheme {get;set;}
        public const double MinMusicMotion=.4, MaxMusicMotion=2.4;
        public double MusicMotionStrength {get;set;}
        public List<MusicThemePreference> MusicThemePreferences {get;set;}
        public string LocalFolder {get;set;}
        public bool AutoPlayLocal {get;set;}
        public bool ClientLyricsLink {get;set;}
        public string ClientLyricsExecutable {get;set;}
        public DesktopWidgetConfig(){Music=new WidgetLayout();AutoLyrics=true;MusicSource="client";MusicOnlyVolume=true;LocalFolder="";AutoPlayLocal=false;MusicTheme="auto";AnimateMusicTheme=true;MusicMotionStrength=1;MusicThemePreferences=new List<MusicThemePreference>();}
        public void Normalize(){if(Music==null)Music=new WidgetLayout();if(MusicThemePreferences==null)MusicThemePreferences=new List<MusicThemePreference>();Music.Normalize();if(Double.IsNaN(LyricOffset)||Double.IsInfinity(LyricOffset))LyricOffset=0;LyricOffset=Math.Max(-10,Math.Min(10,LyricOffset));if(Double.IsNaN(MusicMotionStrength)||Double.IsInfinity(MusicMotionStrength))MusicMotionStrength=1;MusicMotionStrength=Math.Max(MinMusicMotion,Math.Min(MaxMusicMotion,MusicMotionStrength));}
    }
    public static class WidgetHttp {
        public static string Read(string url){
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            var request=(HttpWebRequest)WebRequest.Create(url);request.Proxy=null;request.Timeout=9000;request.ReadWriteTimeout=9000;
            request.UserAgent="SilverDock/3.0 (personal Windows desktop widgets)";
            using(var response=request.GetResponse())using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8))return reader.ReadToEnd();
        }
        public static Dictionary<string,object> Json(string value){return new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(value);}
        public static string Text(Dictionary<string,object> value,string key){object result;return value.TryGetValue(key,out result)?Convert.ToString(result,CultureInfo.InvariantCulture):"";}
    }
    class DesktopWidget : Window {
        readonly DockWindow ownerDock;
        public readonly WidgetLayout Layout;
        readonly Border frame;
        readonly StackPanel stack;
        readonly DockPanel header;
        readonly Border moveSurface;
        bool settingsEditing, quickMove;
        readonly double naturalWidth;
        readonly double defaultX,defaultY;
        string lastDisplayState;
        public bool IsEditing {get;private set;}
        double ScreenX {get{return Layout.ResolveX(defaultX);}}
        double ScreenY {get{return Layout.ResolveY(defaultY);}}
        public DesktopWidget(DockWindow dock,WidgetLayout layout,string title,double width,double x,double y) {
            ownerDock=dock;Layout=layout;naturalWidth=width;defaultX=x;defaultY=y;
            Title=title;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
            Background=Brushes.Transparent;ShowInTaskbar=Environment.GetCommandLineArgs().Contains("--inspect");ShowActivated=false;
            SizeToContent=SizeToContent.Manual;Height=80;FontFamily=new FontFamily("Microsoft YaHei UI");
            frame=new Border {CornerRadius=new CornerRadius(16),Padding=new Thickness(16,10,16,12),Background=Brushes.Transparent};
            Content=frame;
            var layers=new Grid();
            frame.Child=layers;
            stack=new StackPanel();
            layers.Children.Add(stack);
            header=new DockPanel {Height=23,Margin=new Thickness(0,0,0,3),Background=Brushes.Transparent,Cursor=Cursors.SizeAll,Visibility=Visibility.Collapsed};
            header.Children.Add(dock.WidgetText("⠿",12,.7));
            header.MouseLeftButtonDown+=DragFrom;
            stack.Children.Add(header);
            moveSurface=new Border {
                Background=new SolidColorBrush(Color.FromArgb(1,0,0,0)),
                Cursor=Cursors.SizeAll,ForceCursor=true,Focusable=true,Visibility=Visibility.Collapsed
            };
            moveSurface.Child=new Border {
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
                Background=new SolidColorBrush(Color.FromArgb(242,245,249,253)),
                Padding=new Thickness(7,3,7,3),CornerRadius=new CornerRadius(5),
                Child=new TextBlock {
                    Text="拖动组件，松手保存",FontSize=11,
                    Foreground=new SolidColorBrush(Color.FromRgb(32,53,73))
                }
            };
            AutomationProperties.SetName(moveSurface,"移动组件，按 Escape 取消");
            moveSurface.MouseLeftButtonDown+=DragFrom;
            moveSurface.MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e) {
                e.Handled=true;
                EndQuickMove();
            };
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e) {
                if(!quickMove||e.Key!=Key.Escape)return;
                e.Handled=true;
                EndQuickMove();
            };
            layers.Children.Add(moveSurface);
            SourceInitialized+=delegate {
                var source=System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(this).Handle);
                source.AddHook(delegate(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled){if(msg==0x21 && !IsEditing){handled=true;return new IntPtr(3);}return IntPtr.Zero;});
            };
            Loaded+=delegate {Apply();KeepVisible();SetEditing(false);};
            Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) {if(!dock.WidgetClosing){e.Cancel=true;Hide();layout.Visible=false;dock.SaveWidgetConfig();}};
            Apply();
        }
        public void Add(UIElement element){stack.Children.Add(element);RefreshSize();}
        public void RefreshSize(){
            if(frame==null || Width<=0)return;
            frame.Measure(new Size(Width,Double.PositiveInfinity));double desired=Math.Max(40,Math.Ceiling(frame.DesiredSize.Height));
            if(Math.Abs(Height-desired)>.5){Height=desired;DesktopLayer.Resize(this,ownerDock.WidgetDpi);if(IsLoaded)DesktopLayer.Log(this,"resize");}
        }
        public void Apply(){
            frame.LayoutTransform=new ScaleTransform(Layout.Scale,Layout.Scale);Width=naturalWidth*Layout.Scale;
            frame.BorderThickness=IsEditing?new Thickness(1):new Thickness(0);frame.BorderBrush=new SolidColorBrush(Color.FromArgb(180,143,213,241));Opacity=Layout.Opacity;
            Left=ScreenX;Top=ScreenY;
            if(Layout.Visible){if(!IsVisible)Show();}else Hide();
            RefreshSize();
        }
        public void SetEditing(bool editing) {
            settingsEditing=editing;
            quickMove=false;
            ApplyEditingMode();
        }

        public void BeginQuickMove() {
            if(Layout.Locked||!IsVisible)return;
            quickMove=true;
            ApplyEditingMode();
            Activate();
            Keyboard.Focus(moveSurface);
        }

        void EndQuickMove() {
            if(!quickMove)return;
            quickMove=false;
            ApplyEditingMode();
        }

        void ApplyEditingMode() {
            IsEditing=settingsEditing||quickMove;
            header.Visibility=settingsEditing&&!quickMove?Visibility.Visible:Visibility.Collapsed;
            moveSurface.Visibility=quickMove?Visibility.Visible:Visibility.Collapsed;
            frame.BorderThickness=IsEditing?new Thickness(1):new Thickness(0);
            RefreshSize();
            if(new System.Windows.Interop.WindowInteropHelper(this).Handle==IntPtr.Zero)return;
            Topmost=IsEditing;
            if(IsEditing)DesktopLayer.Detach(this,Left,Top,ownerDock.WidgetDpi);
            else DesktopLayer.Attach(this,ownerDock.WidgetDpi);
            DesktopLayer.Log(this,IsEditing?"editing":"desktop");
            WriteDisplayState();
        }

        void DragFrom(object sender,MouseButtonEventArgs e) {
            if(Layout.Locked||!IsEditing)return;
            e.Handled=true;
            try {DragMove();}
            catch(InvalidOperationException) {return;}
            SaveDragPosition();
        }

        void SaveDragPosition() {
            EndQuickMove();
            KeepVisible();
            Layout.RecordPosition(Left,Top);
            ownerDock.SaveWidgetConfig();
        }
        public void MaintainDisplay(){if(!IsEditing && Layout.Visible)DesktopLayer.MaintainDesktopBand(this);WriteDisplayState();}
        void WriteDisplayState(){try{
            int visible=stack.Children.OfType<FrameworkElement>().Count(x=>x!=header&&x.IsVisible);
            string label="music";
            string state="editing="+IsEditing+" moveMode="+quickMove+" frame="+frame.BorderThickness.Left+" contentVisible="+visible+" dragEnabled="+(IsEditing&&!Layout.Locked)+" "+DesktopLayer.BandStatus(this);
            if(lastDisplayState==state)return;lastDisplayState=state;
            File.WriteAllText(Path.Combine(MusicPaths.Data,label+"-display-state.txt"),state);
        }catch{}}
        public void KeepVisible() {
            double dpi=ownerDock.WidgetDpi;
            var windowSize=new Size(Width,Height);
            var windowPixels=new System.Drawing.Rectangle((int)Math.Round(Left*dpi),(int)Math.Round(Top*dpi),
                (int)Math.Ceiling(windowSize.Width*dpi),(int)Math.Ceiling(windowSize.Height*dpi));
            var screen=System.Windows.Forms.Screen.FromRectangle(windowPixels).Bounds;
            var desktop=new Rect(screen.Left/dpi,screen.Top/dpi,screen.Width/dpi,screen.Height/dpi);
            var position=FitToDesktop(new Point(Left,Top),windowSize,desktop);
            Left=position.X;
            Top=position.Y;
        }

        internal static Point FitToDesktop(Point origin,Size widget,Rect desktop) {
            return new Point(
                Math.Max(desktop.Left,Math.Min(origin.X,desktop.Right-widget.Width)),
                Math.Max(desktop.Top,Math.Min(origin.Y,desktop.Bottom-widget.Height)));
        }

        public void Reset() {
            Layout.HasCustomPosition=false;
            Layout.X=Layout.Y=-1;
            Apply();
            KeepVisible();
            ownerDock.SaveWidgetConfig();
        }
    }
    public partial class DockWindow {
        public void SaveWidgetConfig(){Save();}
        internal TextBlock WidgetText(string text,double size,double opacity=1) {
            return new TextBlock {Text=text,FontSize=size,Foreground=BlackGlass(),Opacity=opacity,
                Effect=new DropShadowEffect {Color=Colors.White,BlurRadius=2,ShadowDepth=1,Opacity=.6}};
        }
        internal Button WidgetButton(string text,Action action) {
            var b=new Button {Content=text,Foreground=BlackGlass(),FontWeight=FontWeights.SemiBold,Background=Brushes.Transparent,BorderThickness=new Thickness(0),
                Padding=new Thickness(9,4,9,4),Cursor=Cursors.Hand,ForceCursor=true,FontFamily=FontFamily,FontSize=12,FocusVisualStyle=null};
            var template=new ControlTemplate(typeof(Button));var border=new FrameworkElementFactory(typeof(Border));border.Name="Plate";
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));border.SetValue(Border.BackgroundProperty,new SolidColorBrush(Color.FromArgb(1,0,0,0)));
            border.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
            var content=new FrameworkElementFactory(typeof(ContentPresenter));content.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(content);template.VisualTree=border;
            var hover=new Trigger {Property=Button.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(Border.BackgroundProperty,new SolidColorBrush(Color.FromArgb(1,0,0,0)),"Plate"));template.Triggers.Add(hover);
            var focus=new Trigger {Property=Button.IsKeyboardFocusedProperty,Value=true};focus.Setters.Add(new Setter(Border.BackgroundProperty,new SolidColorBrush(Color.FromArgb(1,0,0,0)),"Plate"));template.Triggers.Add(focus);
            b.Template=template;b.Click+=delegate{action();};AutomationProperties.SetName(b,text);return b;
        }
        void AddWidgetSlider(Panel root,string label,double value,double min,double max,Action<double> change,bool showPercent=false){
            var row=new DockPanel {Margin=new Thickness(0,0,0,8),LastChildFill=false};var text=new TextBlock {Text=label,Width=215,VerticalAlignment=VerticalAlignment.Center};row.Children.Add(text);
            var slider=new Slider {Minimum=min,Maximum=max,Value=value,Width=190,TickFrequency=.05,IsSnapToTickEnabled=true};AutomationProperties.SetName(slider,label);
            slider.ValueChanged+=delegate{change(slider.Value);};
            row.Children.Add(slider);
            if(showPercent) {
                slider.ToolTip="往右调，颜色更亮、更鲜明";
                var percentage=new TextBlock {Width=48,Margin=new Thickness(9,0,0,0),VerticalAlignment=VerticalAlignment.Center};
                percentage.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Value"){Source=slider,StringFormat="{0:P0}"});
                row.Children.Add(percentage);
            }
            root.Children.Add(row);
        }
    }
}
