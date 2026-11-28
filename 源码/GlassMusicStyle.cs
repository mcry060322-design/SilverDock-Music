using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SilverDock {
    public partial class DockWindow {
        FrameworkElement TransportMark(string kind){
            return new MusicSkipVisual(kind=="previous");
        }
        void SetPlayMark(string kind){musicPlayVisual.SetMode(kind);}

        internal Brush BlackGlass(double vividness=0){
            var brush=new LinearGradientBrush {StartPoint=new Point(0,0),EndPoint=new Point(0,1)};
            brush.GradientStops.Add(new GradientStop(WidgetColors.Vivid(Color.FromRgb(5,12,18),vividness,.27),0));
            brush.GradientStops.Add(new GradientStop(WidgetColors.Vivid(Color.FromRgb(65,79,91),vividness,.27),.42));
            brush.GradientStops.Add(new GradientStop(WidgetColors.Vivid(Color.FromRgb(15,24,32),vividness,.27),.50));
            brush.GradientStops.Add(new GradientStop(WidgetColors.Vivid(Color.FromRgb(2,7,12),vividness,.27),1));
            brush.Freeze();return brush;
        }

        Button MusicButton(string name,Action action,double width,double height,double radius,bool ring,bool hoverPlate=true){
            Button button=null;
            button=WidgetButton(name,delegate {
                if(SystemParameters.ClientAreaAnimation) AnimateMusicClick(button);
                action();
            });
            button.ClearValue(Control.FontFamilyProperty);
            button.Tag=MusicWaterVisual.Paint(Color.FromRgb(239,238,250),54);
            button.Width=width;button.Height=height;button.Padding=new Thickness(0);
            button.HorizontalAlignment=HorizontalAlignment.Center;
            button.VerticalAlignment=VerticalAlignment.Center;
            var template=new ControlTemplate(typeof(Button));
            var border=new FrameworkElementFactory(typeof(Border)){Name="Plate"};
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(radius));
            border.SetValue(Border.BorderThicknessProperty,new Thickness(ring?1:0));
            border.SetBinding(Border.BorderBrushProperty,new Binding("BorderBrush"){RelativeSource=RelativeSource.TemplatedParent});
            border.SetBinding(Border.BackgroundProperty,new Binding("Background"){RelativeSource=RelativeSource.TemplatedParent});
            var face=new FrameworkElementFactory(typeof(Grid)){Name="PressFace"};
            face.SetValue(UIElement.RenderTransformOriginProperty,new Point(.5,.5));
            var ripple=new FrameworkElementFactory(typeof(Ellipse)){Name="ClickRipple"};
            double rippleSize=Math.Min(width,height)*.69;
            ripple.SetValue(FrameworkElement.WidthProperty,rippleSize);
            ripple.SetValue(FrameworkElement.HeightProperty,rippleSize);
            ripple.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            ripple.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            ripple.SetValue(UIElement.OpacityProperty,0d);
            ripple.SetValue(UIElement.IsHitTestVisibleProperty,false);
            ripple.SetValue(UIElement.RenderTransformOriginProperty,new Point(.5,.5));
            ripple.SetValue(UIElement.EffectProperty,MusicTextEdge());
            ripple.SetValue(Shape.StrokeThicknessProperty,1.6);
            ripple.SetBinding(Shape.StrokeProperty,new Binding("Foreground"){RelativeSource=RelativeSource.TemplatedParent});
            var content=new FrameworkElementFactory(typeof(ContentPresenter)){Name="Glyph"};
            content.SetValue(UIElement.RenderTransformOriginProperty,new Point(.5,.5));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);
            face.AppendChild(ripple);
            face.AppendChild(content);
            border.AppendChild(face);
            template.VisualTree=border;
            var pressed=new Trigger{Property=ButtonBase.IsPressedProperty,Value=true};
            pressed.Setters.Add(new Setter(UIElement.RenderTransformProperty,new ScaleTransform(.90,.90),"PressFace"));
            template.Triggers.Add(pressed);
            foreach(var property in new[]{Button.IsMouseOverProperty,Button.IsKeyboardFocusedProperty}) {
                var active=new Trigger{Property=property,Value=true};
                if(hoverPlate) {
                    active.Setters.Add(new Setter(Border.BorderThicknessProperty,new Thickness(1),"Plate"));
                    active.Setters.Add(new Setter(Border.BackgroundProperty,new Binding("Tag"){RelativeSource=RelativeSource.TemplatedParent},"Plate"));
                } else {
                    active.Setters.Add(new Setter(UIElement.OpacityProperty,.76,"Glyph"));
                }
                template.Triggers.Add(active);
            }
            button.Template=template;
            return button;
        }

        static void AnimateMusicClick(Button button) {
            button.ApplyTemplate();
            var glyph=button.Template.FindName("Glyph",button) as FrameworkElement;
            if(glyph==null)return;

            var glyphScale=new ScaleTransform();
            glyph.RenderTransform=glyphScale;
            var bounce=new DoubleAnimationUsingKeyFrames {FillBehavior=FillBehavior.Stop};
            bounce.KeyFrames.Add(new LinearDoubleKeyFrame(.90,KeyTime.FromTimeSpan(TimeSpan.Zero)));
            bounce.KeyFrames.Add(new EasingDoubleKeyFrame(1.08,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(95)),
                new CubicEase{EasingMode=EasingMode.EaseOut}));
            bounce.KeyFrames.Add(new EasingDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(215)),
                new QuadraticEase{EasingMode=EasingMode.EaseOut}));
            glyphScale.BeginAnimation(ScaleTransform.ScaleXProperty,bounce);
            glyphScale.BeginAnimation(ScaleTransform.ScaleYProperty,bounce);

            if(button.Content is MusicPlayVisual)return;
            var ripple=button.Template.FindName("ClickRipple",button) as FrameworkElement;
            if(ripple==null)return;

            var rippleScale=new ScaleTransform();
            ripple.RenderTransform=rippleScale;
            var duration=TimeSpan.FromMilliseconds(300);
            var expansion=new DoubleAnimation(.57,1.45,duration) {
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop
            };
            rippleScale.BeginAnimation(ScaleTransform.ScaleXProperty,expansion);
            rippleScale.BeginAnimation(ScaleTransform.ScaleYProperty,expansion);
            ripple.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.82,0,duration) {
                EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseIn},FillBehavior=FillBehavior.Stop
            });
        }

        void StyleMusicProgress(Slider slider){
            slider.Width=MusicWaterVisual.SeekWidth;slider.Height=MusicWaterVisual.SeekHeight;slider.HorizontalAlignment=HorizontalAlignment.Center;
            seekHead=new MusicSeekHead();
            slider.Tag=seekHead;
            slider.Cursor=Cursors.Hand;slider.ForceCursor=true;
            const string xaml=@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Slider}'>
              <Grid Background='#01000000'>
                <Track x:Name='PART_Track' Orientation='Horizontal' IsDirectionReversed='False' Minimum='{TemplateBinding Minimum}' Maximum='{TemplateBinding Maximum}' Value='{Binding Value,RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}'>
                  <Track.DecreaseRepeatButton>
                    <RepeatButton Command='{x:Static Slider.DecreaseLarge}' Focusable='False'><RepeatButton.Template>
                      <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
                    </RepeatButton.Template></RepeatButton>
                  </Track.DecreaseRepeatButton>
                  <Track.Thumb><Thumb Width='12' Height='19' Cursor='Hand' ForceCursor='True'><Thumb.Template>
                    <ControlTemplate TargetType='Thumb'><Grid Background='#01000000'>
                      <Canvas Width='0' Height='0' HorizontalAlignment='Center' VerticalAlignment='Center'>
                        <ContentPresenter Canvas.Left='-13' Canvas.Top='-13' Content='{Binding Tag,RelativeSource={RelativeSource AncestorType={x:Type Slider}}}'/>
                      </Canvas>
                    </Grid></ControlTemplate>
                  </Thumb.Template></Thumb></Track.Thumb>
                  <Track.IncreaseRepeatButton><RepeatButton Command='{x:Static Slider.IncreaseLarge}' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='#01000000'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
                </Track>
              </Grid>
            </ControlTemplate>";
            slider.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        void UpdateMusicSpacing(){
            if(songTitle==null)return;
            songTitle.Visibility=string.IsNullOrWhiteSpace(songTitle.Text)?Visibility.Hidden:Visibility.Visible;
            UpdateMusicThemePicker();
            songArtist.Visibility=string.IsNullOrWhiteSpace(songArtist.Text)?Visibility.Hidden:Visibility.Visible;
            RefreshMusicTheme();
            UpdateLyricPanel();
            musicWater.SetTitleLayout(songTitle);
            WriteMusicState();
        }
    }
}
