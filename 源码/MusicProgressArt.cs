using System;
using System.Windows;
using System.Windows.Media;

namespace SilverDock {
    // A single continuous drawing is revealed by the slider. Seeking never stretches the artwork.
    sealed class MusicProgressArt {
        const double DesignWidth=240;
        readonly MusicTheme theme;
        readonly DrawingGroup rail=new DrawingGroup();
        readonly Brush body,tip,reflection;
        readonly Pen rim,fine;
        readonly MusicMotif motif;
        static readonly double[] PetalAnchors={29,55,96,147,186,225};

        public MusicProgressArt(MusicTheme theme) {
            this.theme=theme;
            motif=MusicMotif.For(theme);
            tip=MusicWaterVisual.Paint(theme.Light);
            reflection=MusicWaterVisual.Paint(theme.Reflection);
            var wash=new LinearGradientBrush(theme.Accent,theme.Reflection,new Point(0,.5),new Point(1,.5));
            wash.Freeze();body=wash;
            rim=new Pen(tip,1.15);rim.Freeze();
            fine=new Pen(reflection,.8);fine.Freeze();
            using(var dc=rail.Open()) {
                switch(theme.Key) {
                    case "sakura":
                        Path(dc,body,null,"M0,1 Q15,-2 32,0 T65,1 Q77,0 87,-2 Q101,-4 117,0 T151,1 Q168,-2 182,-1 T213,1 L240,-1 Q218,4 196,2 Q180,0 157,3 T115,2 Q98,-1 87,0 Q65,5 48,2 T0,2 Z");
                        Path(dc,null,fine,"M11,0 Q22,-1 29,-5 M39,1 Q48,3 55,5 M78,0 Q89,-3 96,-5 M128,2 Q140,3 147,5 M164,0 Q179,-2 186,-5 M208,2 Q219,4 225,4");
                        break;
                    case "astral":
                        Path(dc,body,null,"M0,1 C17,-5 29,-5 47,0 S76,5 94,-1 S126,-5 144,0 S172,5 191,0 S222,-5 240,0 C220,-2 209,-1 192,3 S161,5 143,2 S110,-2 95,2 S62,6 46,2 S18,-2 0,2 Z");
                        Path(dc,null,rim,"M0,1 C18,3 28,4 47,0 S77,-4 94,-1 S125,4 144,0 S173,-4 191,0 S220,3 240,0");
                        break;
                    case "cyber":
                        Path(dc,null,new Pen(body,2.35),"M0,1 H19 L24,-4 H42 L47,1 H67 L71,-3 H92 L96,1 H121 L127,-5 H147 L153,1 H181 L186,-4 H205 L210,1 H240");
                        Path(dc,null,fine,"M0,4 H36 L40,1 H60 M65,4 H104 L109,0 H118 M125,4 H161 L165,1 H178 M181,4 H216 L220,1 H240");
                        foreach(double x in new[]{24d,71,127,186})dc.DrawRectangle(tip,null,new Rect(x,-4.8,2.8,2));
                        break;
                    case "rain":
                        Path(dc,body,null,"M0,0 Q24,-1 42,0 T81,0 Q104,-2 125,0 T165,0 Q190,-1 209,0 L240,0 L240,1 Q210,3 188,2 T146,2 Q121,3 102,2 T58,2 Q31,3 0,1 Z");
                        Path(dc,null,fine,"M6,3 Q13,4 20,3 M43,3 Q52,5 62,3 M93,3 Q100,4 106,3 M134,3 Q146,5 155,3 M181,3 Q188,4 195,3 M216,3 Q224,4 233,3");
                        break;
                    case "rock":
                        Path(dc,body,null,"M0,1 L13,0 22,-2 31,0 39,-5 35,0 52,1 76,-1 83,-5 81,-1 99,0 117,-2 130,0 145,-5 140,0 164,1 183,-2 194,0 208,-5 204,0 240,0 219,2 197,1 183,2 163,3 138,1 119,2 101,2 82,1 65,3 50,2 32,1 19,2 0,2 Z");
                        Path(dc,null,fine,"M4,3 L28,2 M48,4 L73,2 M91,4 L107,3 M124,3 L140,2 M155,4 L173,3 M207,3 L231,2");
                        break;
                    default:
                        Path(dc,body,null,"M0,2 C17,1 26,-5 46,-3 C67,-2 75,3 99,0 S132,-4 157,-2 C180,1 184,3 204,0 Q224,-4 240,-2 Q222,-1 204,3 C180,7 170,1 156,1 C133,-1 116,3 98,4 C76,6 66,0 46,0 C29,-2 13,4 0,2 Z");
                        Path(dc,null,fine,"M6,4 Q22,2 34,1 M45,-5 Q58,-5 70,-2 M78,5 Q90,6 106,3 M122,-2 Q139,-6 151,-4 M162,3 Q180,7 190,5 M210,-2 Q222,-5 236,-4");
                        Path(dc,MusicWaterVisual.Paint(theme.Shade,205),null,"M16,1 Q27,-1.6 40,-1.8 Q28,-.2 16,1 Z M72,1 Q87,3 101,1.3 Q89,4.3 72,1 Z M119,-.3 Q135,-3 151,-1.6 Q136,-1.7 119,-.3 Z M171,1.2 Q186,3.9 201,1.9 Q186,5.3 171,1.2 Z");
                        break;
                }
            }
            rail.Freeze();
        }

        static void Path(DrawingContext dc,Brush brush,Pen pen,string data){
            dc.DrawGeometry(brush,pen,Geometry.Parse(data));
        }

        public void Draw(DrawingContext dc,Point origin,double span,double fraction,double energy,double beat,double phase,bool emphasis) {
            double width=fraction*DesignWidth;
            dc.PushTransform(new TranslateTransform(origin.X,origin.Y));
            dc.PushTransform(new ScaleTransform(span/DesignWidth,(emphasis?1.14:1)+.13*beat));
            dc.PushOpacity(.16);
            dc.DrawDrawing(rail);
            dc.Pop();
            if(width>0){
                dc.PushClip(new RectangleGeometry(new Rect(0,-10,width,20)));
                dc.DrawDrawing(rail);
                DrawAccents(dc,width,energy,beat,phase);
                dc.Pop();
            }
            dc.Pop();dc.Pop();
        }

        void DrawAccents(DrawingContext dc,double width,double energy,double beat,double phase){
            int count=theme.Key=="sakura"?PetalAnchors.Length:5;
            for(int i=0;i<count;i++){
                double x=theme.Key=="sakura"?PetalAnchors[i]:22+48*i;
                if(x-18>width)break;
                double cycle=phase*.17+i*.37;
                double t=cycle-Math.Floor(cycle),swell=Math.Sin(Math.PI*t);
                switch(theme.Key){
                    case "sakura":
                        bool above=(i%2)==0;
                        // Register each petal at the tip of a small offshoot.
                        double petalY=above?-4.6:4.5;
                        motif.Mark(dc,new Point(x,petalY),7.8,(above?14:72)+Math.Sin(cycle*2*Math.PI)*energy*17);
                        break;
                    case "astral":
                        double starY=i%2==0?-3:2;
                        dc.PushOpacity(.55+.45*swell);
                        dc.DrawLine(rim,new Point(x-2.6-beat,starY),new Point(x+2.6+beat,starY));
                        dc.DrawLine(rim,new Point(x,starY-2-beat),new Point(x,starY+2+beat));
                        dc.DrawEllipse(tip,null,new Point(x+8,starY-1),.8,.8);
                        dc.Pop();
                        break;
                    case "cyber":
                        double packet=i*48+2+39*t;
                        dc.DrawRoundedRectangle(reflection,null,new Rect(packet,2.4,4+beat*5,1.7),.6,.6);
                        break;
                    case "rain":
                        double radius=3+11*t;
                        dc.PushOpacity(.38+.55*swell);
                        dc.DrawEllipse(null,fine,new Point(x,1.2),radius,1.15+2.5*t);
                        dc.DrawEllipse(null,rim,new Point(x,1.2),radius*.54,.65+1.45*t);
                        dc.Pop();
                        break;
                    case "rock":
                        double kick=(2.1+5*beat)*(.8+.2*Math.Cos(i*2.4));
                        double contact=x-2+energy*Math.Sin(phase*2+i)*2.5;
                        dc.DrawLine(rim,new Point(x-8,1),new Point(contact,-kick));
                        dc.DrawLine(rim,new Point(contact,-kick),new Point(x+1,kick*.67));
                        dc.DrawLine(rim,new Point(x+1,kick*.67),new Point(x+8,0));
                        break;
                    default:
                        dc.PushOpacity(.55+.35*swell);
                        double bristle=x-9+4*t;
                        dc.DrawLine(fine,new Point(bristle,1.6),new Point(bristle+9+energy*3,-.2));
                        dc.Pop();
                        break;
                }
            }
        }
    }
}
