using System;
using System.Windows;
using System.Windows.Media;

namespace SilverDock {
    sealed class MusicLogoVisual : FrameworkElement {
        // Normalize the original cloud spiral once so its six finishes align with the same button.
        static readonly Geometry spiral=MakeSpiral();
        static Geometry MakeSpiral() {
            var shape=Geometry.Parse("M13.046 9.388a3.919 3.919 0 0 0-.66.19c-.809.312-1.447.991-1.666 1.775a2.269 2.269 0 0 0-.074.81c.048.546.333 1.05.764 1.35a1.483 1.483 0 0 0 2.01-.286c.406-.531.355-1.183.24-1.636-.098-.387-.22-.816-.345-1.249a64.76 64.76 0 0 1-.269-.954zm-.82 10.07c-3.984 0-7.224-3.24-7.224-7.223 0-.98.226-3.02 1.884-4.822A7.188 7.188 0 0 1 9.502 5.6a.792.792 0 1 1 .587 1.472 5.619 5.619 0 0 0-2.795 2.462 5.538 5.538 0 0 0-.707 2.7 5.645 5.645 0 0 0 5.638 5.638c1.844 0 3.627-.953 4.542-2.428 1.042-1.68.772-3.931-.627-5.238a3.299 3.299 0 0 0-1.437-.777c.172.589.334 1.18.494 1.772.284 1.12.1 2.181-.519 2.989-.39.51-.956.888-1.592 1.064a3.038 3.038 0 0 1-2.58-.44 3.45 3.45 0 0 1-1.44-2.514c-.04-.467.002-.93.128-1.376.35-1.256 1.356-2.339 2.622-2.826a5.5 5.5 0 0 1 .823-.246l-.134-.505c-.37-1.371.25-2.579 1.547-3.007.329-.109.68-.145 1.025-.105.792.09 1.476.592 1.709 1.023.258.507-.096 1.153-.706 1.153a.788.788 0 0 1-.54-.213c-.088-.08-.163-.174-.259-.247a.825.825 0 0 0-.632-.166.807.807 0 0 0-.634.551c-.056.191-.031.406.02.595.07.256.159.597.217.82 1.11.098 2.162.54 2.97 1.296 1.974 1.844 2.35 4.886.892 7.233-1.197 1.93-3.509 3.177-5.889 3.177z");
            shape=shape.Clone();var bounds=shape.Bounds;
            double scale=32/Math.Max(bounds.Width,bounds.Height);
            var matrix=Matrix.Identity;
            matrix.Translate(-bounds.X-bounds.Width/2,-bounds.Y-bounds.Height/2);
            matrix.Scale(scale,scale);
            matrix.Translate(22,23);
            shape.Transform=new MatrixTransform(matrix);shape.Freeze();
            return shape;
        }

        // Surface finishes use the original cloud outline as their paint mask.
        static readonly Geometry rainLight=Geometry.Parse("M3,23 Q13,18 24,22 T44,19 M4,25 Q15,20 23,24 T43,21");
        static readonly Geometry swell=Geometry.Parse("M1,26 Q11,19 21,25 T45,22 M0,30 Q12,23 24,29 T45,26");
        static readonly Geometry veins=Geometry.Parse("M4,37 Q16,25 28,4 M13,27 Q10,21 10,16 M18,21 Q24,18 31,17 M23,13 L22,7");
        static readonly Geometry circuit=Geometry.Parse("M3,28 L14,28 L17,25 L26,25 L30,21 L41,21 M11,14 L18,14 L21,11 L35,11");
        static readonly Geometry fissures=Geometry.Parse("M9,41 L16,31 L13,31 L22,21 M23,24 L32,12 L28,13 L35,4");
        static readonly Geometry grain=Geometry.Parse("M5,32 Q12,40 21,37 M8,32 Q14,38 20,36 M19,18 Q26,14 32,22 M21,17 Q28,14 33,23");
        static Brush RainBody(double vividness) {
            var brush=new LinearGradientBrush {StartPoint=new Point(.2,0),EndPoint=new Point(.7,1)};
            brush.GradientStops.Add(new GradientStop(WidgetColors.Vivid(Color.FromRgb(101,152,182),vividness,.17),0));
            brush.GradientStops.Add(new GradientStop(WidgetColors.Vivid(Color.FromRgb(64,111,149),vividness,.17),.31));
            brush.GradientStops.Add(new GradientStop(WidgetColors.Vivid(Color.FromRgb(37,73,110),vividness,.17),.49));
            brush.GradientStops.Add(new GradientStop(WidgetColors.Vivid(Color.FromRgb(89,141,174),vividness,.17),.66));
            brush.GradientStops.Add(new GradientStop(WidgetColors.Vivid(Color.FromRgb(47,91,132),vividness,.17),.86));
            brush.GradientStops.Add(new GradientStop(WidgetColors.Vivid(Color.FromRgb(97,149,180),vividness,.17),1));
            brush.Freeze();return brush;
        }
        MusicTheme theme;
        Brush body,shade;
        Pen rim,highlight,engraving,silhouette;
        Geometry texture;
        double pulse;
        public MusicLogoVisual() {
            Width=Height=44;IsHitTestVisible=false;SetTheme(MusicTheme.Default);
        }
        static Pen Stroke(Brush brush,double thickness) {
            var pen=new Pen(brush,thickness){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
            pen.Freeze();return pen;
        }
        public void SetTheme(MusicTheme value) {
            theme=value;
            var gradient=new LinearGradientBrush {StartPoint=new Point(.18,0),EndPoint=new Point(.82,1)};
            gradient.GradientStops.Add(new GradientStop(theme.Light,0));
            gradient.GradientStops.Add(new GradientStop(theme.Reflection,.45));
            gradient.GradientStops.Add(new GradientStop(theme.Accent,.61));
            gradient.GradientStops.Add(new GradientStop(theme.Light,1));
            gradient.Freeze();body=theme.Key=="rain"?RainBody(theme.ColorVividness):gradient;
            shade=MusicWaterVisual.Paint(theme.Shade);
            rim=Stroke(gradient,2.15);
            silhouette=Stroke(MusicWaterVisual.Paint(Colors.White,152),2.2);
            highlight=Stroke(MusicWaterVisual.Paint(theme.Light),1.05);
            engraving=Stroke(MusicWaterVisual.Paint(theme.Shade,155),.9);
            switch(theme.Key) {
                case "rain":texture=rainLight;break;
                case "astral":texture=swell;break;
                case "sakura":texture=veins;break;
                case "cyber":texture=circuit;break;
                case "rock":texture=fissures;break;
                default:texture=grain;break;
            }
            InvalidateVisual();
        }
        public void SetPulse(double value) {
            if(Math.Abs(pulse-value)<.009&&!(value==0&&pulse!=0))return;
            pulse=value;InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc) {
            dc.DrawGeometry(null,silhouette,spiral);
            dc.DrawGeometry(theme.Key=="cyber"?shade:body,null,spiral);
            dc.PushClip(spiral);
            if(theme.Key=="cyber")dc.DrawGeometry(null,rim,spiral);
            dc.PushOpacity(.42+.55*pulse);
            dc.PushTransform(new TranslateTransform(0,-3.5*pulse));
            dc.DrawGeometry(null,theme.Key=="rock"||theme.Key=="ink"?engraving:highlight,texture);
            dc.Pop();dc.Pop();dc.Pop();
        }
    }
}