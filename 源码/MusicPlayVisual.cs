using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace SilverDock {
    sealed class MusicPlayVisual : FrameworkElement {
        const double Center=23, RestRadius=17.8;
        const int Samples=48;
        static readonly Point Origin=new Point(Center,Center);
        static readonly Vector[] directions=MakeDirections();
        MusicMotif motif;
        Pen outlinePen;
        Geometry movingOutline;
        string mode="play";

        public MusicPlayVisual() {
            Width=Height=46;
            IsHitTestVisible=false;
            SetTheme(MusicTheme.Default);
        }

        public void SetTheme(MusicTheme theme) {
            motif=MusicMotif.For(theme);
            var stroke=new LinearGradientBrush(theme.Accent,theme.Reflection,
                new Point(.15,0),new Point(.85,1));
            stroke.Freeze();
            outlinePen=new Pen(stroke,1.95){LineJoin=PenLineJoin.Round};
            outlinePen.Freeze();
            InvalidateVisual();
        }

        public void SetMode(string value) {
            if(mode==value)return;
            mode=value;
            InvalidateVisual();
        }

        public void SetRhythm(IReadOnlyList<double> spectrum,double energy,double beat,double strength,double phase) {
            if(energy<.012&&beat<.012) {
                if(movingOutline==null)return;
                movingOutline=null;
                InvalidateVisual();
                return;
            }

            double bass=(spectrum[0]+spectrum[1]+spectrum[2]+spectrum[3])/4;
            double mids=(spectrum[6]+spectrum[8]+spectrum[10]+spectrum[12])/4;
            double highs=(spectrum[15]+spectrum[18]+spectrum[21]+spectrum[23])/4;
            // Small lobes travel along a mostly round outline. The main crest lifts on the beat.
            double gain=Math.Min(1.32,.78+.22*strength);
            double crest=gain*(.46*energy+1.14*beat+.49*bass);
            double tail=gain*(.21*energy+.44*beat+.53*mids);
            double trough=gain*(.18*energy+.29*beat+.3*highs);
            double angle=phase*.20-1.02;
            Vector front=Direction(angle), follow=Direction(angle+2.31), dip=Direction(angle-.91);
            var path=new StreamGeometry();
            using(var line=path.Open()) {
                for(int i=0;i<Samples;i++) {
                    var direction=directions[i];
                    double offset=crest*ArcWeight(direction,front,4.3)
                        +tail*ArcWeight(direction,follow,5.4)
                        -trough*ArcWeight(direction,dip,4);
                    double radius=RestRadius+.24*beat+offset;
                    var sample=Origin+direction*radius;
                    if(i==0)line.BeginFigure(sample,false,true);
                    else line.LineTo(sample,true,true);
                }
            }
            path.Freeze();
            movingOutline=path;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc) {
            base.OnRender(dc);
            if(movingOutline==null)dc.DrawEllipse(null,outlinePen,Origin,RestRadius,RestRadius);
            else dc.DrawGeometry(null,outlinePen,movingOutline);

            if(mode=="toggle") {
                motif.Transport(dc,false,new Point(18,23),14);
                motif.Transport(dc,true,new Point(29,23),12);
            } else motif.Transport(dc,mode=="pause",Origin,24);
        }

        static double ArcWeight(Vector direction,Vector center,double sharpness) {
            return Math.Exp(sharpness*(Vector.Multiply(direction,center)-1));
        }

        static Vector Direction(double angle) {
            return new Vector(Math.Cos(angle),Math.Sin(angle));
        }

        static Vector[] MakeDirections() {
            var values=new Vector[Samples];
            for(int i=0;i<Samples;i++)values[i]=Direction(i*2*Math.PI/Samples);
            return values;
        }
    }
}
