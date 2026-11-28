using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Animation;

namespace SilverDock {
    sealed class MusicWaterVisual : FrameworkElement {
        public const double WidthDip=348, HeightDip=310, SeekWidth=252, SeekTop=133, SeekHeight=26, SeekThumbWidth=12;
        const double WaterLeft=40, WaterWidth=268, Waterline=74;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly double[] spectrum=new double[24];
        MusicTheme theme;
        Brush waterFill, waterReflection, glow, accent, light, trace;
        Brush spectrumColumn, reflectedColumn, columnHalo;
        Pen crest, crestHalo, reflection, secondaryCrest, ripple, remainingRail, detailLight, detailReflection, railEdge;
        MusicProgressArt progressArt;
        MusicInkDrops inkDrops;
        double lastTime, phase, fastPeak, averagePeak, beat, energy, progress;
        public double MotionStrength {get;set;}
        bool moving, progressVisible, seekEmphasis;
        MusicMotif motif;
        string measuredTitle;
        double titleWidth;

        public MusicWaterVisual() {
            Width=WidthDip;Height=HeightDip;
            MotionStrength=1;
            IsHitTestVisible=false;
            SetTheme(MusicTheme.Default);
        }

        public double Energy { get {return energy;} }
        public double Beat { get {return beat;} }
        internal IReadOnlyList<double> Spectrum {get {return spectrum;} }
        internal double WavePhase {get {return phase;} }

        public void SetTheme(MusicTheme value) {
            theme=value;
            if(value.Key!="ink")inkDrops=null;
            else if(inkDrops==null)inkDrops=new MusicInkDrops(value);
            else inkDrops.SetPalette(value);
            motif=MusicMotif.For(value);
            measuredTitle=null;
            waterFill=FadeAcross(value.Accent,163);
            waterReflection=FadeAcross(value.Reflection,73);
            crest=Stroke(FadeAcross(value.Accent,255),1.45);
            crestHalo=Stroke(FadeAcross(Colors.White,146),2.9);
            reflection=Stroke(FadeAcross(value.Reflection,225),1.05);
            secondaryCrest=Stroke(FadeAcross(value.Reflection,65),2.1);
            ripple=Stroke(FadeAcross(value.Accent,126),.69);
            spectrumColumn=SpectrumInk(value.Light,value.Accent);
            reflectedColumn=SpectrumInk(value.Reflection,value.Accent);
            columnHalo=Paint(value.Accent,66);
            detailLight=Stroke(Paint(value.Light,242),.8);
            detailReflection=Stroke(Paint(value.Reflection,216),.86);
            remainingRail=Stroke(Paint(value.Shade,144),1.2);
            railEdge=Stroke(Paint(Colors.White,134),2.5);
            progressArt=new MusicProgressArt(value);
            light=Paint(value.Light);accent=Paint(value.Accent,208);trace=Paint(value.Reflection,184);
            glow=new RadialGradientBrush(WithAlpha(value.Accent,151),WithAlpha(value.Accent,0));
            glow.Freeze();
            InvalidateVisual();
        }

        internal static Color WithAlpha(Color value,byte alpha) {return Color.FromArgb(alpha,value.R,value.G,value.B);}
        internal static Brush Paint(Color value,byte alpha=255) {
            var brush=new SolidColorBrush(WithAlpha(value,alpha));brush.Freeze();return brush;
        }
        static Pen Stroke(Brush brush,double width) {
            var pen=new Pen(brush,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};pen.Freeze();return pen;
        }
        static Brush FadeAcross(Color color,byte alpha) {
            var brush=new LinearGradientBrush {StartPoint=new Point(0,.5),EndPoint=new Point(1,.5)};
            brush.GradientStops.Add(new GradientStop(WithAlpha(color,0),0));
            brush.GradientStops.Add(new GradientStop(WithAlpha(color,alpha),.24));
            brush.GradientStops.Add(new GradientStop(WithAlpha(color,alpha),.76));
            brush.GradientStops.Add(new GradientStop(WithAlpha(color,0),1));
            brush.Freeze();return brush;
        }

        static Brush SpectrumInk(Color tip,Color foot) {
            var brush=new LinearGradientBrush(WithAlpha(tip,255),WithAlpha(foot,153),new Point(0,0),new Point(0,1));
            brush.Freeze();return brush;
        }

        public void SetProgress(double fraction,bool visible,bool emphasis) {
            fraction=Math.Max(0,Math.Min(1,fraction));
            if(fraction==progress&&visible==progressVisible&&emphasis==seekEmphasis)return;
            progress=fraction;progressVisible=visible;seekEmphasis=emphasis;
            InvalidateVisual();
        }

        public bool Push(double[] bands,bool animate,double peak) {
            double now=clock.Elapsed.TotalSeconds;
            double delta=Math.Max(1.0/120,Math.Min(.06,now-lastTime));
            lastTime=now;
            return Advance(bands,animate,peak,delta);
        }

        internal bool Advance(double[] bands,bool animate,double peak,double delta) {
            if((!animate||peak<.0004)&&!moving)return false;
            double peakLevel=animate?Math.Max(0,Math.Min(1,peak*MotionStrength)):0;
            fastPeak=Ease(fastPeak,peakLevel,delta,.014,.090);
            averagePeak=Ease(averagePeak,peakLevel,delta,.28,.53);
            // Compress the display signal so a low listening volume still moves the spectrum.
            double level=.53*peakLevel+.47*peakLevel/(peakLevel+.061);
            double bandDrive=Math.Pow(level,.76);
            double shape=0, flux=0;
            for(int i=0;i<spectrum.Length;i++) {
                double target=bandDrive*bands[i];
                double change=Math.Max(0,target-spectrum[i]);
                flux+=change*(i<9?1.35:.83);
                spectrum[i]=Ease(spectrum[i],target,delta,.020,.110);
                if(i>=theme.FocusBand&&i<theme.FocusBand+5)shape+=spectrum[i]/5;
            }
            double onset=Math.Max(0,fastPeak-averagePeak)/(.045+.39*averagePeak);
            double intensity=Math.Min(1,Math.Sqrt(level)*.77+shape*.36);
            energy=Ease(energy,intensity,delta,theme.Attack,theme.Decay);
            double impact=1-Math.Exp(-onset*1.9-flux*.21);
            beat=Ease(beat,impact,delta,.016,Math.Min(.19,theme.Decay*.58));
            bool reacting=peakLevel>.001;
            if(reacting||energy>.008)phase+=delta*theme.WaveSpeed*(.64+.91*energy+.85*beat);
            bool inkMoving=inkDrops!=null&&inkDrops.Advance(delta,animate,reacting,energy,onset);
            moving=reacting||energy>.008||beat>.008||inkMoving;
            if(!moving){energy=beat=fastPeak=averagePeak=0;Array.Clear(spectrum,0,spectrum.Length);}
            InvalidateVisual();
            return true;
        }

        static double Ease(double current,double target,double step,double attack,double release) {
            return current+(target-current)*(1-Math.Exp(-step/(target>current?attack:release)));
        }

        protected override void OnRender(DrawingContext dc) {
            base.OnRender(dc);
            DrawWater(dc);
            DrawProgress(dc);
            DrawTextAccents(dc);
        }

        void DrawWater(DrawingContext dc) {
            var water=new Point[65];
            var crossing=new Point[water.Length];
            var reflected=new Point[water.Length];
            GetWaveLayers(water,crossing,reflected);

            dc.PushOpacity(.67+.25*energy+.08*beat);
            dc.DrawGeometry(waterReflection,null,WavePath(crossing,reflected));
            dc.DrawGeometry(waterFill,null,WavePath(water,crossing));
            dc.DrawGeometry(null,ripple,WavePath(reflected));
            DrawSpectrumColumns(dc,water);
            var crossWave=WavePath(crossing);
            dc.DrawGeometry(null,secondaryCrest,crossWave);
            dc.DrawGeometry(null,reflection,crossWave);
            var surface=WavePath(water);
            dc.DrawGeometry(null,crestHalo,surface);
            dc.DrawGeometry(null,crest,surface);
            dc.Pop();

            if(inkDrops!=null) {
                inkDrops.Draw(dc,water);
                return;
            }

            for(int i=0;i<5;i++) {
                double position=Phase(phase*.14+i*.181+.08);
                int index=(int)(position*(water.Length-1));
                Point p=water[index];
                double shimmer=Math.Sin(Math.PI*position)*(.3+.7*energy);
                dc.PushOpacity(shimmer);
                dc.DrawEllipse(glow,null,p,6+beat*4,2.7+beat*1.9);
                dc.DrawEllipse(i%2==0?light:trace,null,p,1.7+beat*1.4,.57);
                dc.Pop();
            }
            DrawThemeWaveAccents(dc,water);
            if(energy>.025) {
                // Follow a moving sample of the actual crest and lean into its local slope.
                double lane=Phase(phase*.075+.29);
                double x=WaterLeft+WaterWidth*(.11+.78*lane);
                var p=SurfacePoint(water,x);
                double slope=SurfacePoint(water,x+3).Y-SurfacePoint(water,x-3).Y;
                dc.PushOpacity(Math.Sin(Math.PI*lane)*Math.Min(1,.4+energy+.3*beat));
                double angle=Math.Atan2(slope,6)*180/Math.PI;
                if(theme.Key=="astral"||theme.Key=="sakura")
                    motif.Emblem(dc,new Point(x,p.Y-2-beat*6),15+beat*6,angle*.59);
                else motif.Mark(dc,new Point(x,p.Y-2-beat*4),12+beat*5,angle*.65);
                dc.Pop();
            }
        }

        void DrawThemeWaveAccents(DrawingContext dc,Point[] water) {
            if(energy<.012)return;
            string key=theme.Key;
            double strength=Math.Min(1,.19+energy*.52+beat*.58);
            for(int i=0;i<6;i++) {
                double life=Phase(phase*(key=="rain"?.25:.16)+i*.317);
                double lane=key=="sakura"||key=="astral"?.12+.76*life:(i+1)/7d;
                Point onWave=SurfacePoint(water,WaterLeft+WaterWidth*lane);
                double fade=Math.Sin(Math.PI*life)*strength;
                double size=1.2+energy*1.1+beat*2.0;
                dc.PushOpacity(fade);
                switch(key) {
                    case "sakura":
                        var petal=new Point(onWave.X,onWave.Y-3-12*life-beat*8);
                        dc.PushTransform(new RotateTransform(25+i*38+life*120,petal.X,petal.Y));
                        dc.DrawEllipse(glow,null,petal,size*2.7,size*1.9);
                        dc.DrawEllipse(i%2==0?light:trace,null,petal,size*1.45,size*.62);
                        dc.Pop();
                        break;
                    case "astral":
                        var star=new Point(onWave.X,onWave.Y-3-i%3*2-beat*3.5);
                        dc.DrawEllipse(glow,null,star,7+size,5+size);
                        dc.DrawLine(detailLight,new Point(star.X-size*1.7,star.Y),new Point(star.X+size*1.7,star.Y));
                        dc.DrawLine(detailLight,new Point(star.X,star.Y-size*1.2),new Point(star.X,star.Y+size*1.2));
                        break;
                    case "cyber":
                        var packet=SurfacePoint(water,WaterLeft+WaterWidth*(i%2==0?life:1-life));
                        dc.DrawEllipse(glow,null,packet,8+size,5+size);
                        dc.DrawRoundedRectangle(i%2==0?trace:accent,null,new Rect(packet.X-3-size,packet.Y-1,6+size*2,2.1),1,1);
                        break;
                    case "rain":
                        if(life<.68) {
                            double drop=(.68-life)/.68, y=onWave.Y-drop*drop*(14+beat*13);
                            dc.DrawEllipse(trace,null,new Point(onWave.X,y),.61+beat,.95+drop*1.7);
                        } else {
                            double spread=(life-.68)/.32;
                            dc.DrawEllipse(null,detailReflection,new Point(onWave.X,onWave.Y+2),
                                2+spread*(11+beat*15),.8+spread*2.0);
                        }
                        break;
                    case "rock":
                        double side=i%2==0?-1:1;
                        double x=onWave.X+side*life*(8+beat*17), height=life*(8+beat*22);
                        dc.DrawEllipse(glow,null,new Point(x,onWave.Y-height),5+size,4+size);
                        dc.DrawLine(detailReflection,new Point(x-side*size,onWave.Y-height+size),
                            new Point(x+side*size,onWave.Y-height-size*.71));
                        break;
                }
                dc.Pop();
            }
        }

        internal static Point SurfacePoint(Point[] water,double x) {
            double index=Math.Max(0,Math.Min(water.Length-1,(x-water[0].X)/(water[water.Length-1].X-water[0].X)*(water.Length-1)));
            int left=Math.Min(water.Length-2,(int)index);
            return new Point(x,water[left].Y+(water[left+1].Y-water[left].Y)*(index-left));
        }

        void DrawSpectrumColumns(DrawingContext dc,Point[] water) {
            if(energy<.008)return;
            const int columns=64;
            bool cyber=theme.Key=="cyber";
            double columnOpacity=inkDrops==null?1:.60;
            for(int i=0;i<columns;i++) {
                double u=(i+.5)/columns;
                double frequency=u*(spectrum.Length-1);
                int band=(int)frequency;
                double level=spectrum[band]+(spectrum[band+1]-spectrum[band])*(frequency-band);
                if(level<.003)continue;

                double edge=Math.Pow(Math.Sin(Math.PI*u),.54);
                double sample=(water.Length-1)*u;
                int position=(int)sample;
                double bottom=water[position].Y+(water[position+1].Y-water[position].Y)*(sample-position);
                double x=WaterLeft+u*WaterWidth;
                double noise=.5+.5*Math.Sin((i+2)*2.39996323);
                double pitch=.30+.70*Math.Pow(noise,1.8);
                double body=Math.Pow(level,.62)*(61+15*theme.Motion)*pitch;
                double attack=Math.Sqrt(level)*beat*21;
                double height=(1+body+attack)*edge;

                double stack=cyber?Math.Max(0,1-Math.Abs(u-(u<.5?.19:.81))/.10):0;
                if(stack>.16&&i%2==0) {
                    double localPeak=Math.Pow(level,.45);
                    double extra=localPeak*(8+49*stack*stack)*(.72+.28*noise);
                    DrawSpectrumStack(dc,x,bottom,Math.Min(bottom-25,height*.58+extra),u>=.5);
                    continue;
                }

                // The tallest fine columns leave room for the logo above the center of the wave.
                height=Math.Min(height,bottom-(Math.Abs(x-WidthDip/2)<24?57:35));
                if(height<.85)continue;
                double width=(height>11?1.76:1.14)+(cyber?.22:0);
                dc.PushOpacity(columnOpacity*edge*(.76+.24*Math.Min(1,level*1.8+beat*.3)));
                dc.DrawRectangle(columnHalo,null,new Rect(x-width*1.45,bottom-height,width*2.9,height));
                dc.DrawRectangle(cyber&&u>=.5?reflectedColumn:spectrumColumn,null,new Rect(x-width*.5,bottom-height,width,height));
                dc.Pop();

                if(height>6) {
                    dc.PushOpacity(edge*.16);
                    dc.DrawRectangle(reflectedColumn,null,new Rect(x-width*.5,bottom+1.1,width,Math.Min(3.8,height*.17)));
                    dc.Pop();
                }
            }
        }

        void DrawSpectrumStack(DrawingContext dc,double x,double bottom,double height,bool cool) {
            if(height<3)return;
            dc.DrawRectangle(columnHalo,null,new Rect(x-3.1,bottom-height,6.2,height));
            int steps=(int)(height/3.4);
            for(int i=0;i<steps;i++) {
                double y=bottom-3.4*(i+1);
                dc.PushOpacity(.59+.40*i/Math.Max(1,steps-1));
                dc.DrawRoundedRectangle(cool?trace:accent,null,new Rect(x-1.72,y,3.44,2.22),.52,.52);
                if(i==steps-1)dc.DrawRoundedRectangle(light,null,new Rect(x-1.2,y,2.4,1.0),.36,.36);
                dc.Pop();
            }
        }

        void GetWaveLayers(Point[] surface,Point[] crossing,Point[] reflectionWave) {
            bool angular=theme.Key=="rock";
            for(int i=0;i<surface.Length;i++) {
                double x=i/(double)(surface.Length-1);
                double edge=Math.Pow(Math.Sin(Math.PI*x),.85);
                int band=(int)(Math.Abs(x-.5)*46);
                double amp=Math.Min(18,.67+energy*(3.4+theme.Motion*9)+spectrum[band]*6+beat*11.4);
                double swell=Math.Sin(x*theme.Waves*2*Math.PI-phase);
                if(angular)swell*=Math.Abs(swell);
                double capillary=Math.Sin(x*theme.Waves*4.7*Math.PI+phase*1.34);
                double dip=swell*amp+capillary*(.26+beat*4);
                // Give peaks more upward space while keeping the surface clear of the controls.
                if(dip<0)dip*=.61;
                double returnSwells=Math.Sin(x*(theme.Waves+.78)*2*Math.PI+phase*1.07+1.53);
                double reflectionSwells=Math.Sin(x*(theme.Waves*.66+.3)*2*Math.PI-phase*.71+.76);
                double px=WaterLeft+x*WaterWidth;
                surface[i]=new Point(px,Waterline-edge*dip);
                crossing[i]=new Point(px,Waterline+edge*(2.85-returnSwells*(1.2+amp*.42)));
                reflectionWave[i]=new Point(px,Waterline+edge*(6.8-reflectionSwells*(1.4+amp*.33)));
            }
        }

        static StreamGeometry WavePath(Point[] layer,Point[] returnLayer=null) {
            var path=new StreamGeometry();
            using(var ctx=path.Open()) {
                ctx.BeginFigure(layer[0],returnLayer!=null,returnLayer!=null);
                for(int i=1;i<layer.Length;i++)ctx.LineTo(layer[i],true,true);
                if(returnLayer!=null)
                    for(int i=returnLayer.Length-1;i>=0;i--)ctx.LineTo(returnLayer[i],false,true);
            }
            path.Freeze();return path;
        }

        void DrawProgress(DrawingContext dc) {
            const double span=SeekWidth-SeekThumbWidth, left=(WidthDip-span)/2, right=left+span, y=SeekTop+SeekHeight/2;
            dc.PushOpacity(progressVisible?1:.45);
            dc.DrawLine(railEdge,new Point(left,y),new Point(right,y));
            dc.DrawLine(remainingRail,new Point(left,y),new Point(right,y));
            dc.Pop();
            progressArt.Draw(dc,new Point(left,y),span,progressVisible?progress:0,energy,beat,phase,seekEmphasis);
            if(!progressVisible)return;
            double head=left+progress*span;
            dc.PushOpacity(.5+.4*beat);
            dc.DrawEllipse(glow,null,new Point(head,y),12+beat*6,6+beat*3);
            dc.Pop();
        }

        public void SetTitleLayout(TextBlock title) {
            if(measuredTitle==title.Text)return;
            titleWidth=MeasureLine(title);
            measuredTitle=title.Text;
            InvalidateVisual();
        }

        static double MeasureLine(TextBlock text) {
            if(string.IsNullOrWhiteSpace(text.Text))return 0;
            var typeface=new Typeface(text.FontFamily,text.FontStyle,text.FontWeight,text.FontStretch);
            var formatted=new FormattedText(text.Text,System.Globalization.CultureInfo.CurrentUICulture,
                text.FlowDirection,typeface,text.FontSize,Brushes.White,VisualTreeHelper.GetDpi(text).PixelsPerDip);
            return formatted.WidthIncludingTrailingWhitespace;
        }


        void DrawTextAccents(DrawingContext dc) {
            double middle=WidthDip/2;
            if(titleWidth>0) {
                double edge=Math.Min(251,titleWidth)/2+11;
                dc.PushOpacity(.64+beat*.32);
                motif.Trace(dc,new Point(middle-edge,188),16,12);
                motif.Trace(dc,new Point(middle+edge,188),16,12);
                dc.Pop();
            }
        }

        static double Phase(double x) {return x-Math.Floor(x);}
    }

    public partial class DockWindow {
        Grid musicSurface;
        MusicWaterVisual musicWater;
        Button musicLogoButton;
        MusicLogoVisual musicLogoVisual;
        MusicPlayVisual musicPlayVisual;
        MusicSeekHead seekHead;
        Button musicThemePicker;
        MusicThemePickerVisual musicThemePickerVisual;
        MusicTheme displayedMusicTheme;
        double displayedColorVividness=double.NaN;
        ScaleTransform musicPreviousPulse, musicNextPulse, musicTitlePulse, musicLogoPulse;
        TranslateTransform musicLyricFloat;

        Grid CreateMusicSurface() {
            var surface=new Grid {Width=MusicWaterVisual.WidthDip,Height=MusicWaterVisual.HeightDip,HorizontalAlignment=HorizontalAlignment.Center};
            musicWater=new MusicWaterVisual();
            surface.Children.Add(musicWater);
            return surface;
        }

        void BindMusicMotion() {
            musicPreviousPulse=InstallScale(previousButton);
            musicNextPulse=InstallScale(nextButton);
            musicTitlePulse=InstallScale(songTitle);
            musicLogoPulse=InstallScale(musicLogoVisual);
            musicLyricFloat=new TranslateTransform();
            lyricMotion.Children.Add(musicLyricFloat);
        }

        static ScaleTransform InstallScale(FrameworkElement element) {
            var scale=new ScaleTransform();
            element.RenderTransform=scale;
            element.RenderTransformOrigin=new Point(.5,.5);
            return scale;
        }

        void UpdateMusicMotion(double[] bands,bool playing,double peak) {
            musicWater.MotionStrength=config.Widgets.MusicMotionStrength;
            if(!musicWater.Push(bands,playing,peak))return;
            ApplyMusicMotion(playing);
        }

        void ApplyMusicMotion(bool playing) {
            var theme=displayedMusicTheme;
            if(theme==null||musicPreviousPulse==null)return;
            double energy=musicWater.Energy, beat=musicWater.Beat, strength=theme.Motion*config.Widgets.MusicMotionStrength;
            double pulse=energy*.23+beat*.77;
            double skipScale=1+Math.Min(.12,(.06+.10*strength)*pulse);
            musicPreviousPulse.ScaleX=musicPreviousPulse.ScaleY=skipScale;
            musicNextPulse.ScaleX=musicNextPulse.ScaleY=skipScale;
            musicTitlePulse.ScaleX=musicTitlePulse.ScaleY=1+Math.Min(.047,.046*strength*(energy+beat*.3));
            musicLyricFloat.Y=-Math.Min(2.2,(energy+.3*beat)*strength*1.45);
            musicPlayVisual.SetRhythm(musicWater.Spectrum,playing?energy:0,playing?beat:0,
                strength,musicWater.WavePhase);
            musicLogoPulse.ScaleX=musicLogoPulse.ScaleY=1+Math.Min(.16,(.07+.14*strength)*pulse);
            musicLogoVisual.SetPulse(pulse);
            seekHead.SetPulse(pulse);
        }

        void ShowMusicTheme(MusicTheme theme) {
            if(musicSurface==null||lyricNext==null)return;
            double vividness=config.Widgets.Music.ColorVividness;
            bool themeChanged=displayedMusicTheme!=theme;
            bool vividnessChanged=displayedColorVividness!=vividness;
            if(!themeChanged&&!vividnessChanged)return;
            if(themeChanged)BeginMusicTransition();
            displayedMusicTheme=theme;
            displayedColorVividness=vividness;
            theme=theme.WithVividness(vividness);
            musicWater.SetTheme(theme);
            musicPlayVisual.SetTheme(theme);
            musicLogoVisual.SetTheme(theme);
            musicThemePickerVisual.SetTheme(theme);
            ((MusicSkipVisual)previousButton.Content).SetTheme(theme);
            ((MusicSkipVisual)nextButton.Content).SetTheme(theme);
            seekHead.SetTheme(theme);
            var tint=MusicWaterVisual.Paint(theme.Accent);
            var textEdge=MusicTextEdge();
            foreach(var text in new[]{songTitle,songArtist,mediaTime,durationTime}) {
                text.Foreground=tint;
                text.Effect=textEdge;
            }
            songTitle.Foreground=MusicWaterVisual.Paint(theme.Shade);
            StyleLyricPanel(theme);
            var hoverTone=MusicWaterVisual.Paint(theme.Key=="ink"?Colors.White:Color.FromRgb(239,238,250),54);
            foreach(var button in new[]{previousButton,playButton,nextButton,musicLogoButton}) {
                button.Foreground=tint;
                button.Tag=hoverTone;
                button.BorderBrush=MusicWaterVisual.Paint(theme.Accent,194);
                button.Background=Brushes.Transparent;
                var path=button.Content as System.Windows.Shapes.Path;
                if(path!=null)path.Fill=tint;
            }
            musicOrbit.SetTheme(theme);
            musicWater.SetTitleLayout(songTitle);
            if(musicThemePicker!=null) {
                musicThemePicker.Foreground=tint;
                musicThemePicker.Tag=hoverTone;
            }
        }

        void BeginMusicTransition() {
            if(musicSurface==null||!musicSurface.IsLoaded||!musicWidget.IsVisible||!SystemParameters.ClientAreaAnimation)return;
            musicSurface.BeginAnimation(OpacityProperty,
                new DoubleAnimation(.84,1,TimeSpan.FromMilliseconds(280)));
        }

        static DropShadowEffect MusicTextEdge() {
            // A narrow light edge keeps dark lettering readable over dark wallpaper.
            var edge=new DropShadowEffect {
                Color=Colors.White,Opacity=.90,BlurRadius=2.8,ShadowDepth=.45,Direction=270
            };
            edge.Freeze();
            return edge;
        }

    }
}
