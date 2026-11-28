using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace SilverDock {
    sealed class MusicInkDrops {
        const double FallTime=.32, DiffusionTime=1.06, DropSpacing=.63, QuietSpacing=1.18;
        static readonly double[] LandingLanes={.29,.71,.43,.60,.18,.82,.35,.67};
        static readonly Geometry DropShape=MakeDrop();
        static readonly Brush Glint=MusicWaterVisual.Paint(Colors.White,190);
        static readonly Pen DropRim=MakePen(MusicWaterVisual.Paint(Colors.White,150),.30);
        static readonly Pen LightRim=MakePen(MusicWaterVisual.Paint(Colors.White,173),1.85);
        Brush ink, wash;
        Pen darkRim;

        public MusicInkDrops(MusicTheme theme) {
            SetPalette(theme);
        }

        public void SetPalette(MusicTheme theme) {
            ink=MusicWaterVisual.Paint(theme.Shade);
            wash=MakeWash(theme.Shade);
            darkRim=MakePen(MusicWaterVisual.Paint(theme.Accent,244),.92);
        }
        readonly List<Drop> drops=new List<Drop>(3);
        double timeSinceDrop=QuietSpacing;
        int nextLane;

        struct Drop {
            public double Age, Lane, Strength;
        }

        public bool Advance(double delta,bool animate,bool reacting,double energy,double impulse) {
            if(!animate) {
                drops.Clear();
                timeSinceDrop=QuietSpacing;
                return false;
            }
            for(int i=drops.Count-1;i>=0;i--) {
                var drop=drops[i];
                drop.Age+=delta;
                if(drop.Age>=FallTime+DiffusionTime) drops.RemoveAt(i);
                else drops[i]=drop;
            }
            timeSinceDrop+=delta;
            if(reacting&&energy>.15&&timeSinceDrop>=DropSpacing&&(impulse>.16||timeSinceDrop>=QuietSpacing)) {
                drops.Add(new Drop {
                    Lane=LandingLanes[nextLane],
                    Strength=.65+.35*Math.Min(1,energy+impulse*.5)
                });
                nextLane=(nextLane+1)%LandingLanes.Length;
                timeSinceDrop=0;
            }
            return drops.Count>0;
        }

        public void Draw(DrawingContext dc,Point[] water) {
            double left=water[0].X,width=water[water.Length-1].X-left;
            foreach(var drop in drops) {
                Point contact=MusicWaterVisual.SurfacePoint(water,left+width*drop.Lane);
                if(drop.Age<FallTime) {
                    DrawFallingDrop(dc,contact,drop.Age/FallTime,drop.Strength);
                } else {
                    double age=drop.Age-FallTime;
                    DrawDiffusion(dc,contact,age/DiffusionTime,drop.Strength);
                    DrawRipples(dc,contact,age,drop.Strength);
                    if(age<.28)DrawSplash(dc,contact,age/.28,drop.Strength);
                }
            }
        }

        void DrawFallingDrop(DrawingContext dc,Point contact,double t,double strength) {
            double size=1.85+1.35*strength;
            double y=contact.Y-(29+6*strength)*(1-t*t);
            dc.PushTransform(new TranslateTransform(contact.X,y));
            dc.PushTransform(new ScaleTransform(size*(1-.18*t),size*(1+.25*t)));
            dc.DrawGeometry(ink,DropRim,DropShape);
            dc.DrawEllipse(Glint,null,new Point(-.26,-.08),.14,.28);
            dc.Pop();
            dc.Pop();
        }

        void DrawSplash(DrawingContext dc,Point contact,double t,double strength) {
            dc.PushOpacity(strength*(1-t));
            for(int i=-1;i<=1;i++) {
                double arc=4*t*(1-t);
                var bead=new Point(contact.X+i*t*14,contact.Y-arc*(i==0?9:5.8));
                dc.DrawEllipse(ink,null,bead,(i==0?1.34:1.0)*(1-.55*t),1.1*(1-.55*t));
            }
            dc.Pop();
        }

        void DrawRipples(DrawingContext dc,Point contact,double age,double strength) {
            for(int i=0;i<3;i++) {
                double t=(age-i*.115)/.72;
                if(t<0||t>=1)continue;
                double spread=1-(1-t)*(1-t);
                double rx=2.6+(23+7*strength-i*3)*spread;
                double ry=.95+4.05*spread;
                var center=new Point(contact.X,contact.Y+1.1+1.9*spread);
                dc.PushOpacity(strength*(1-t)*(1-t)*(.91-i*.14));
                dc.DrawEllipse(null,LightRim,center,rx,ry);
                dc.DrawEllipse(null,darkRim,center,rx,ry);
                dc.Pop();
            }
        }

        void DrawDiffusion(DrawingContext dc,Point contact,double t,double strength) {
            double spread=1-(1-t)*(1-t);
            double depth=Math.Min(14,Math.Max(3,92-contact.Y));
            double y=contact.Y+depth*(.16+.47*spread);
            dc.PushOpacity(strength*Math.Pow(1-t,1.05));
            dc.DrawEllipse(wash,null,new Point(contact.X,y),3.2+9.5*spread,depth*(.16+.31*spread));
            for(int i=-1;i<=1;i++) {
                var lobe=new Point(contact.X+i*(2+15*spread),y+depth*(i==0?.27:.01));
                dc.DrawEllipse(wash,null,lobe,3+7*spread,depth*(.10+.24*spread));
            }
            dc.Pop();
        }

        static Geometry MakeDrop() {
            var shape=Geometry.Parse("M0,-1.35 C-.32,-.60 -1.10,-.04 -.96,.60 C-.81,1.26 .61,1.36 .90,.67 C1.12,.05 .34,-.66 0,-1.35 Z");
            shape.Freeze();
            return shape;
        }

        static Brush MakeWash(Color ink) {
            var wash=new RadialGradientBrush {GradientOrigin=new Point(.45,.33)};
            wash.GradientStops.Add(new GradientStop(MusicWaterVisual.WithAlpha(ink,219),0));
            wash.GradientStops.Add(new GradientStop(MusicWaterVisual.WithAlpha(ink,151),.38));
            wash.GradientStops.Add(new GradientStop(MusicWaterVisual.WithAlpha(ink,51),.76));
            wash.GradientStops.Add(new GradientStop(MusicWaterVisual.WithAlpha(ink,0),1));
            wash.Freeze();
            return wash;
        }

        static Pen MakePen(Brush color,double width) {
            var pen=new Pen(color,width);
            pen.Freeze();
            return pen;
        }
    }
}
