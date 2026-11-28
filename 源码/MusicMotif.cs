using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace SilverDock {
    // Artwork uses a 24-unit grid. The seek head, volume head and transport glyphs
    // share a visual language while retaining their different silhouettes.
    sealed class MusicMotif {
        static readonly ConditionalWeakTable<MusicTheme,MusicMotif> cache=new ConditionalWeakTable<MusicTheme,MusicMotif>();
        readonly DrawingGroup emblem=new DrawingGroup(), smallMark=new DrawingGroup(), trace=new DrawingGroup();
        readonly DrawingGroup play=new DrawingGroup(), pause=new DrawingGroup();
        readonly Brush light,accent,reflection,shade,body;
        readonly Pen outline,glint;

        internal static MusicMotif For(MusicTheme theme) {
            return cache.GetValue(theme,key=>new MusicMotif(key));
        }

        MusicMotif(MusicTheme theme) {
            light=MusicWaterVisual.Paint(theme.Light);
            accent=MusicWaterVisual.Paint(theme.Accent);
            reflection=MusicWaterVisual.Paint(theme.Reflection);
            shade=MusicWaterVisual.Paint(theme.Shade);
            body=new LinearGradientBrush(theme.Light,theme.Accent,65);
            body.Freeze();
            outline=Stroke(shade,.95);glint=Stroke(light,.85);
            string trail,largePlay,smallPause;
            using(var art=emblem.Open())
            using(var mark=smallMark.Open()) {
                switch(theme.Key) {
                    case "sakura":
                        for(int i=0;i<5;i++) {
                            art.PushTransform(new RotateTransform(i*72,12,12));
                            Shape(art,"M12,13 C9,12 5,8 6.7,4.7 Q8.6,2 10.6,3.3 L12,5.1 L13.2,2.6 Q17,1.7 17,5.8 C17.2,9 14.4,12.1 12,13 Z",body,outline);
                            Shape(art,"M12,11.9 Q10.5,9.7 10.2,7",null,glint);
                            art.Pop();
                        }
                        art.DrawEllipse(reflection,outline,new Point(12,12),2.3,2.3);
                        Shape(mark,"M3,19 C2,13 5,5 15,3 L15.1,6.2 L19.8,4.4 C23,12 13,20 3,19 Z",body,outline);
                        Shape(mark,"M5,17 Q11,11 16,8",null,glint);
                        largePlay="M5,3 Q12,4 20.5,10 L18.7,11.9 L21.6,12.4 Q14.5,19 5,21 Q8.1,14 5.4,11.7 Q7.5,8 5,3 Z";
                        smallPause="M3.9,21 C2.3,16.1 3.3,7.4 5,3.6 L6.9,5.4 L9,2.8 C11.1,9.1 10.3,17.5 6.6,21.9 Z";
                        trail="M.5,15 C5,15 5.8,11.7 10.7,12.5 S16.5,15 23,8 M13,13.6 Q14.8,9.5 17,9.4";break;
                    case "astral":
                        Shape(art,"M1,5.5 Q5.4,4.9 7.3,9 Q7.5,5.9 10.1,4.5 Q11,9 8.4,11 Q10,13 13,11 Q15.6,7 20.1,8.6 Q24.5,10.1 23.2,14.1 Q21.5,19.2 14.5,18.9 Q10.7,20.7 8.6,20 Q9.4,17.8 11,16.7 Q6,16 5.8,10.3 Q2.6,9.4 1,5.5 Z",body,outline);
                        Shape(art,"M10.9,14.8 Q17,17.3 22.1,13.3 Q20.5,18.3 14.1,17.9 L11.1,19.5 L12.8,16.6 Z",reflection,null);
                        art.DrawEllipse(shade,null,new Point(20.1,11.5),.95,.95);
                        Shape(mark,"M1.4,4.1 Q8.4,3.2 12,10 Q15.5,3.4 22.6,4.1 C21.8,11.4 16,13.3 14.4,14.5 L13.1,20.6 Q12,22 10.9,20.6 L9.6,14.5 C6.7,12.8 2.6,11 1.4,4.1 Z",body,outline);
                        Shape(mark,"M4.3,6.6 Q9.1,8.2 11.6,13 M19.5,6.6 Q14.9,8.1 12.5,13",null,glint);
                        largePlay="M4.2,3.4 Q6.3,3.1 10.1,6.1 C15.2,6.8 19.9,8.7 22.1,12 Q17,16.7 10.4,17.3 Q7.8,20.5 4.4,21 Q6.1,16.2 7.3,13 Q5,11.1 4.2,3.4 Z";
                        smallPause="M4,4 Q6.3,2.3 8.1,4 L8.1,14.5 L10.7,13.1 Q10,17 7.4,18.2 L6.3,21.4 L5,18.2 Q2,16.6 1.4,13.1 L4,14.6 Z";
                        trail="M.5,14 C4,14 5.3,9.5 10.1,12 S17.6,16.5 23.5,10 M3.5,17 Q7,15.1 11,16.4";break;
                    case "cyber":
                        Shape(art,"M2,13 L13,3 L22,3 L15,10 L20,10 L8,22 L10,14 L2,14 Z",shade,Stroke(reflection,1.7));
                        Shape(art,"M12.5,5 L6,12 L13.5,12 L11.7,16.5 L17.5,10.8 L13.3,10.8 L18.7,5 Z",accent,null);
                        Shape(mark,"M2,14 L10,5 L16,5 L10,12 L15,12 L8,20 L11,14 Z M16,16 L21,10",null,Stroke(reflection,2));
                        largePlay="M4,3 L10,3 L21,10 L21,13 L7,21 L4,19 Z";
                        smallPause="M3.2,6 L6.5,2.8 L9.2,2.8 L8.4,17.4 L5.2,21 L2.6,21 Z";
                        trail="M.5,14 L6,14 L9.5,10.4 L15,10.4 L18.5,14 L23.5,14 M16.7,17 L21,17";break;
                    case "rain":
                        Shape(art,"M12,1.6 C11,7 3.7,11.6 4.6,16.1 C5.1,20.3 9,22.4 12.3,22.2 C18.1,22.1 21,17.1 18.9,12.7 Q14.1,5.7 12,1.6 Z",body,outline);
                        Shape(art,"M7.3,15.2 Q6.8,18.8 11.3,19.1",null,Stroke(light,1.9));
                        Shape(mark,"M12.7,2 C12.3,9 5.5,12.7 7.1,17.6 C9.2,22.5 16.1,21.2 17,16.7 Q17.5,13.6 14.7,9.2 Z",body,outline);
                        largePlay="M6.3,2.4 C8.3,6.7 19,7.3 21.1,11.8 C18.7,16.3 9.6,20.9 5.4,21 Q2.9,17.8 5.7,13 C7.2,10 7.1,5.8 6.3,2.4 Z";
                        smallPause="M7.4,2 C7.5,7.8 10.4,12.4 9.2,17.5 C8.1,22.5 2.4,22.1 3,17.1 Q4.2,9.5 7.4,2 Z";
                        trail="M.5,15 Q6,12 12,15 T23.5,15 M5.5,18 Q11,16.3 15.8,18 M15,9.8 L16,7";break;
                    case "rock":
                        Shape(art,"M2.3,7 Q2.9,2.6 11.5,2.5 Q20,2 21.8,7.5 Q22.2,12.6 12.4,22.3 Q3.1,16 2.3,7 Z",body,outline);
                        Shape(art,"M13,4 L6.5,12.6 L11.7,12.6 L9.7,18.7 L18,9.2 L12.5,9.2 Z",shade,null);
                        Shape(mark,"M5,21 L10.2,13.8 L6.5,14.2 L14.9,2.8 L12.9,10.2 L18.5,9.1 Z",body,outline);
                        largePlay="M4.2,3 L9.6,5.6 L9.1,3.7 L21.8,11.6 L15.5,14.8 L16.8,15.6 L4,21.1 L7.2,13.1 L4.8,13.9 Z";
                        smallPause="M5,3.5 L10.2,2.5 L7.6,11.5 L10,10.1 L6.4,20.9 L2.7,21.5 L4.4,13.2 L2.6,14.2 Z";
                        trail="M.5,14 L6.5,14 L9.3,8 L11.6,18 L14.6,10.2 L16.2,14 L23.5,12.6";break;
                    default:
                        Shape(art,"M2,21 Q10,12.2 21.4,2",null,Stroke(reflection,1.55));
                        Shape(art,"M6.2,16.7 Q3,11 4.8,5.3 Q9.3,10 7.8,15.5 Z M10.2,14.1 Q16.5,12 22.4,13.9 Q17,17.8 10.2,14.1 Z M12.1,12.4 Q10.7,6.3 13.5,2.8 Q16,7.4 12.1,12.4 Z M16.5,8.3 Q18.9,6 23,6.4 Q21.3,10.1 16.5,8.3 Z",body,outline);
                        Shape(mark,"M2,20.8 Q5.3,7.4 21.8,3 Q18.3,17.4 2,20.8 Z",body,outline);
                        Shape(mark,"M4.5,18.2 Q12.5,11.6 17.7,7.7",null,glint);
                        largePlay="M4,3.1 Q13.7,5.7 21.4,11.6 Q16.6,14.1 13,17.1 L4.4,21.2 Q8,14.6 7.1,11.8 Q7.3,7.3 4,3.1 Z";
                        smallPause="M4.4,3.2 L9.1,2.6 L8,10.4 L3.8,10.8 Z M3.2,11.6 L8.6,11 L7.1,21 L2.9,21.6 Z";
                        trail="M.5,16 Q10.5,14 22.8,8 M9,13.9 Q9.2,10.2 12.2,8.2 M13,12 Q17,13.9 19.5,12.8";break;
                }
            }
            using(var ink=trace.Open())Shape(ink,trail,null,Stroke(reflection,1.15));
            using(var ink=play.Open()) {
                if(theme.Key=="cyber") {
                    Shape(ink,largePlay,shade,Stroke(reflection,2.1));
                    Shape(ink,"M7.3,5.6 L17.5,11.7 L7.2,17.6 Z",null,Stroke(accent,1.3));
                } else {
                    Shape(ink,largePlay,body,outline);
                    if(theme.Key=="astral") {
                        Shape(ink,"M7.5,15 Q14.2,17 20.1,12.3 Q15.6,17.6 9.1,17.4 Z",reflection,null);
                        ink.DrawEllipse(shade,null,new Point(16.3,10.9),.95,.95);
                    }
                }
            }
            using(var ink=pause.Open()) {
                for(int i=0;i<2;i++) {
                    ink.PushTransform(new TranslateTransform(i*10.3,0));
                    if(theme.Key=="cyber")Shape(ink,smallPause,shade,Stroke(i==0?accent:reflection,1.85));
                    else Shape(ink,smallPause,i==0?body:reflection,outline);
                    ink.Pop();
                }
            }
            foreach(var part in new[]{emblem,smallMark,trace,play,pause})part.Freeze();
        }

        static Pen Stroke(Brush color,double width) {
            var pen=new Pen(color,width){LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};pen.Freeze();return pen;
        }
        static void Shape(DrawingContext dc,string data,Brush fill,Pen pen) {
            var path=Geometry.Parse(data);path.Freeze();dc.DrawGeometry(fill,pen,path);
        }
        static void Stamp(DrawingContext dc,Drawing drawing,Point center,double w,double h,double angle) {
            var matrix=Matrix.Identity;
            matrix.Translate(-12,-12);matrix.Scale(w/24,h/24);
            if(angle!=0)matrix.Rotate(angle);
            matrix.Translate(center.X,center.Y);
            dc.PushTransform(new MatrixTransform(matrix));dc.DrawDrawing(drawing);dc.Pop();
        }
        internal void Emblem(DrawingContext dc,Point at,double size,double angle=0) {Stamp(dc,emblem,at,size,size,angle);}
        internal void Mark(DrawingContext dc,Point at,double size,double angle=0) {Stamp(dc,smallMark,at,size,size,angle);}
        internal void Trace(DrawingContext dc,Point at,double width,double height) {Stamp(dc,trace,at,width,height,0);}
        internal void Transport(DrawingContext dc,bool playing,Point at,double size,bool backwards=false) {
            Stamp(dc,playing?pause:play,at,backwards?-size:size,size,0);
        }
    }

    sealed class MusicSeekHead : FrameworkElement {
        MusicTheme theme=MusicTheme.Default;
        MusicMotif motif=MusicMotif.For(MusicTheme.Default);
        double pulse;
        internal MusicSeekHead() {Width=Height=26;IsHitTestVisible=false;}
        internal void SetTheme(MusicTheme value) {theme=value;motif=MusicMotif.For(value);InvalidateVisual();}
        internal void SetPulse(double value) {
            if(Math.Abs(pulse-value)<.008)return;
            pulse=value;InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc) {
            var center=new Point(13,13);
            if(theme.Key=="astral")motif.Mark(dc,center,20+2*pulse,-9+13*pulse);
            else motif.Emblem(dc,center,17+2.4*pulse,theme.Key=="sakura"?pulse*23:0);
        }
    }

    sealed class MusicThemePickerVisual : FrameworkElement {
        MusicMotif motif=MusicMotif.For(MusicTheme.Default);
        internal MusicThemePickerVisual() {Width=Height=28;IsHitTestVisible=false;}
        internal void SetTheme(MusicTheme theme) {motif=MusicMotif.For(theme);InvalidateVisual();}
        protected override void OnRender(DrawingContext dc) {
            motif.Emblem(dc,new Point(14,14),24);
        }
    }

    sealed class MusicSkipVisual : FrameworkElement {
        readonly bool previous;
        MusicMotif motif;
        internal MusicSkipVisual(bool previous) {
            this.previous=previous;Width=26;Height=24;IsHitTestVisible=false;SetTheme(MusicTheme.Default);
        }
        internal void SetTheme(MusicTheme theme) {motif=MusicMotif.For(theme);InvalidateVisual();}
        protected override void OnRender(DrawingContext dc) {
            motif.Transport(dc,false,new Point(previous?15:11,12),22,previous);
            motif.Mark(dc,new Point(previous?4:22,12),9,previous?-78:102);
        }
    }
}
