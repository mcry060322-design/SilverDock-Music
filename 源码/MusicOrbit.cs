using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SilverDock {
    public sealed class MusicOrbitVisual : FrameworkElement {
        public double Fraction {get;set;}
        public bool Expanded {get;set;}
        public bool CanSeek {get;set;}
        public Action<double> SeekRequested;
        Brush ink;
        const double CenterX=78, CenterY=35.5, Radius=29.5;
        MusicMotif motif=MusicMotif.For(MusicTheme.Default);
        Pen track,level;
        internal void SetTheme(MusicTheme theme){
            motif=MusicMotif.For(theme);
            ink=MusicWaterVisual.Paint(theme.Reflection);
            track=new Pen(MusicWaterVisual.Paint(theme.Reflection,128),1.1);
            level=new Pen(ink,2){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
            track.Freeze();level.Freeze();InvalidateVisual();
        }
        public MusicOrbitVisual(Brush brush){SetTheme(MusicTheme.Default);Width=156;Height=74;}
        static Point At(double angle){return new Point(CenterX+Radius*Math.Cos(angle),CenterY+Radius*Math.Sin(angle));}
        static Geometry Arc(double fraction){
            var path=new StreamGeometry();
            using(var context=path.Open()){
                context.BeginFigure(At(-Math.PI/2),false,false);
                if(fraction>0)context.ArcTo(At(-Math.PI/2+Math.PI*fraction),new Size(Radius,Radius),0,false,SweepDirection.Clockwise,true,false);
            }path.Freeze();return path;
        }
        protected override void OnRender(DrawingContext dc){
            base.OnRender(dc);
            if(Expanded){
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(76,0,44,69));
                double volume=Math.Max(0,Math.Min(1,Fraction));
                dc.DrawGeometry(null,track,Arc(1));
                if(volume>0)dc.DrawGeometry(null,level,Arc(volume));
                for(int i=0;i<=6;i++) {
                    double tick=i/6d;
                    if(Math.Abs(tick-volume)<.105)continue;
                    double angle=Math.PI*(tick-.5);
                    dc.PushOpacity(tick<=volume?.85:.37);
                    motif.Mark(dc,At(angle),6.8,angle*180/Math.PI+90);
                    dc.Pop();
                }
                motif.Emblem(dc,At(Math.PI*(volume-.5)),18);

            }
        }
        void SeekAt(Point point){
            if(!Expanded||!CanSeek||point.X<CenterX||SeekRequested==null)return;
            double angle=Math.Atan2(point.Y-CenterY,point.X-CenterX);
            SeekRequested(Math.Max(0,Math.Min(1,(angle+Math.PI/2)/Math.PI)));
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
            base.OnMouseLeftButtonDown(e);
            Point p=e.GetPosition(this);double radius=(p-new Point(CenterX,CenterY)).Length;
            if(Expanded&&CanSeek&&p.X>=CenterX&&Math.Abs(radius-Radius)<12){CaptureMouse();SeekAt(p);e.Handled=true;}
        }
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(IsMouseCaptured)SeekAt(e.GetPosition(this));}
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){base.OnMouseLeftButtonUp(e);if(IsMouseCaptured){SeekAt(e.GetPosition(this));ReleaseMouseCapture();e.Handled=true;}}
    }
    public partial class DockWindow {
        MusicOrbitVisual musicOrbit;
        Action refreshMusicVolume;

        void BuildOrbitHeader(){
            var header=new Grid {Width=156,Height=73,HorizontalAlignment=HorizontalAlignment.Center};
            musicOrbit=new MusicOrbitVisual(Brushes.White) {CanSeek=true};header.Children.Add(musicOrbit);
            musicLogoButton=MusicButton("展开或收起系统音量",delegate {
                musicOrbit.Expanded=!musicOrbit.Expanded;
                UpdateMusicThemePicker();
                if(refreshMusicVolume!=null)refreshMusicVolume();
                musicOrbit.InvalidateVisual();
            },46,46,23,false,false);
            musicLogoVisual=new MusicLogoVisual();musicLogoButton.Content=musicLogoVisual;musicLogoButton.VerticalAlignment=VerticalAlignment.Top;
            musicLogoButton.Margin=new Thickness(0,8,0,0);
            SetMusicToolTip(musicLogoButton,"点击调节系统音量，右键可移动组件或调整皮肤");
            var menu=new ContextMenu {FontFamily=MusicFontFamily};
            var launch=new MenuItem {Header="打开网易云客户端"};
            launch.Click+=delegate{OpenNetEase();};menu.Items.Add(launch);
            var songTheme=BuildSongThemeMenu();
            menu.Items.Add(songTheme);
            var themeSettings=new MenuItem {Header="音乐皮肤和律动设置"};
            themeSettings.Click+=delegate{ShowWidgetSettings();};menu.Items.Add(themeSettings);
            var move=new MenuItem {Header="移动组件"};
            move.Click+=delegate {Dispatcher.BeginInvoke(new Action(musicWidget.BeginQuickMove));};
            menu.Items.Add(move);
            menu.Opened+=delegate {
                UpdateSongThemeMenu(songTheme);
                move.IsEnabled=!musicWidget.Layout.Locked;
            };
            musicLogoButton.ContextMenu=menu;
            header.Children.Add(musicLogoButton);
            AddMusicThemePicker();header.Children.Add(musicThemePicker);
            AddMusicElement(header,4);

            musicOrbit.SeekRequested=delegate(double fraction){
                double actual;bool muted;DesktopVolume.Access(fraction,out actual,out muted);
                if(refreshMusicVolume!=null)refreshMusicVolume();
            };
            var meter=new AudioRhythmMeter();
            var spectrum=new AudioSpectrum();
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(33)};
            DateTime nextDiagnostic=DateTime.MinValue;
            timer.Tick+=delegate {
                double peak=meter.ReadPeak(config.Widgets.MusicSource=="client");
                double[] bands=spectrum.Read();
                double bandSum=0;foreach(double value in bands)bandSum+=value;
                if(bandSum<=0.0005&&peak>0.01){
                    double clock=DateTime.UtcNow.Ticks/10000000.0;
                    for(int b=0;b<bands.Length;b++){
                        double wobble=.5+.5*Math.Sin(clock*(2.2+b*.16)+b*1.7);
                        double tilt=Math.Pow(1.0-b/(double)bands.Length,1.4);
                        bands[b]=Math.Min(1.0,peak*1.9*tilt*(.35+.65*wobble));
                    }
                }
                if(!lyricPlaying||peak<.001)Array.Clear(bands,0,bands.Length);
                bool animate=lyricPlaying&&config.Widgets.AnimateMusicTheme&&SystemParameters.ClientAreaAnimation;
                UpdateMusicMotion(bands,animate&&musicWidget.IsVisible,peak);
                if(musicWidget.IsVisible)UpdateLyricFlow();
                if(DateTime.UtcNow>=nextDiagnostic){nextDiagnostic=DateTime.UtcNow.AddSeconds(2);try{System.IO.File.WriteAllText(System.IO.Path.Combine(MusicPaths.Data,"audio-rhythm-state.txt"),"source=player-session sessions="+meter.SessionCount+" peak="+peak.ToString("F4",System.Globalization.CultureInfo.InvariantCulture)+" playing="+lyricPlaying+" spectrumMax="+System.Linq.Enumerable.Max(bands).ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" spectrumError="+spectrum.Error+" error="+meter.LastError);}catch{}}
            };
            musicWidget.Closed+=delegate {timer.Stop();meter.Dispose();spectrum.Dispose();};timer.Start();
        }
    }
}
