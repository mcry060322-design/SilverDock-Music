using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SilverDock {
    sealed class LyricAccentText : TextBlock {
        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() {
            return null;
        }
    }

    public partial class DockWindow {
        const double LyricNextOpacity=.62;
        Grid lyricPanel, lyricActive;
        Image lyricDivider;
        TextBlock lyricAccent;
        TransformGroup lyricMotion;
        TranslateTransform lyricRise, nextLyricRise;
        readonly Stopwatch lyricClock=Stopwatch.StartNew();
        FormattedText lyricFlowLayout;
        int[] lyricFlowElements;
        string fittedLyric, lastLyric;
        LyricPages lyricPages;
        bool lyricPagesDirty;
        double pageFontSize=19.5;
        readonly LyricPlaybackClock lyricTiming=new LyricPlaybackClock();
        double lyricFlowFraction=double.NaN;
        int flowClipElement=-1;
        RectangleGeometry flowClipLead;
        Rect flowClipLeadBounds;

        void BuildLyricPanel() {
            lyricPanel=new Grid {Width=322,Height=90,IsHitTestVisible=false};
            var lines=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            lyricDivider=new Image {Width=118,Height=9,Stretch=Stretch.Fill};
            lyricRise=new TranslateTransform();
            nextLyricRise=new TranslateTransform();
            lyricMotion=new TransformGroup();
            lyricMotion.Children.Add(lyricRise);
            lyricActive=new Grid {Width=282,HorizontalAlignment=HorizontalAlignment.Center,RenderTransform=lyricMotion};
            lyricCurrent=BuildCurrentLyricText();
            lyricAccent=BuildCurrentLyricText(true);
            lyricAccent.Clip=Geometry.Empty;
            lyricActive.Children.Add(lyricCurrent);
            lyricActive.Children.Add(lyricAccent);

            lyricNext=MusicText(12.5,LyricNextOpacity,268);
            lyricNext.TextWrapping=TextWrapping.Wrap;
            lyricNext.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
            lyricNext.LineHeight=15.5;lyricNext.MaxHeight=31;
            lyricNext.Margin=new Thickness(0,3,0,0);
            lyricNext.RenderTransform=nextLyricRise;
            lines.Children.Add(lyricDivider);
            lines.Children.Add(lyricActive);
            lines.Children.Add(lyricNext);
            lyricPanel.Children.Add(lines);
            AddMusicElement(lyricPanel,219);
        }

        TextBlock BuildCurrentLyricText(bool accent=false) {
            TextBlock text=accent?new LyricAccentText():new TextBlock();
            text.Width=282;
            text.FontSize=19.5;
            text.HorizontalAlignment=HorizontalAlignment.Center;
            text.TextAlignment=TextAlignment.Center;
            text.TextTrimming=TextTrimming.CharacterEllipsis;
            text.IsHitTestVisible=false;
            text.FontWeight=FontWeights.SemiBold;
            text.TextWrapping=TextWrapping.Wrap;
            text.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
            text.LineHeight=23;
            text.MaxHeight=46;
            return text;
        }

        void StyleLyricPanel(MusicTheme theme) {
            lyricCurrent.Foreground=MusicWaterVisual.Paint(theme.Shade);
            lyricAccent.Foreground=MusicWaterVisual.Paint(theme.Reflection);
            lyricNext.Foreground=MusicWaterVisual.Paint(theme.Accent);
            var textEdge=MusicTextEdge();
            lyricActive.Effect=textEdge;
            lyricNext.Effect=textEdge;

            var rule=new LinearGradientBrush {StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
            rule.GradientStops.Add(new GradientStop(MusicWaterVisual.WithAlpha(theme.Reflection,0),0));
            rule.GradientStops.Add(new GradientStop(MusicWaterVisual.WithAlpha(theme.Reflection,195),.5));
            rule.GradientStops.Add(new GradientStop(MusicWaterVisual.WithAlpha(theme.Reflection,0),1));
            var pen=new Pen(rule,.8);
            var drawing=new DrawingGroup();
            using(var dc=drawing.Open()) {
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,118,9));
                dc.DrawLine(pen,new Point(0,4.5),new Point(52,4.5));
                dc.DrawLine(pen,new Point(66,4.5),new Point(118,4.5));
                var motif=MusicMotif.For(theme);
                if(theme.Key=="rain")motif.Trace(dc,new Point(59,4.5),13,8);
                else motif.Mark(dc,new Point(59,4.5),9);
            }
            var image=new DrawingImage(drawing);image.Freeze();lyricDivider.Source=image;
            lyricPagesDirty=true;
            fittedLyric=null;
            UpdateLyricPanel();
            UpdateLyricFlow();
        }

        bool LyricAnimationEnabled {
            get {return config.Widgets.AnimateMusicTheme&&SystemParameters.ClientAreaAnimation;}
        }

        void UpdateLyricPanel() {
            string line=lyricCurrent.Text;
            bool current=!String.IsNullOrWhiteSpace(line),next=!String.IsNullOrWhiteSpace(lyricNext.Text);
            lyricActive.Visibility=current?Visibility.Visible:Visibility.Collapsed;
            lyricNext.Visibility=next?Visibility.Visible:Visibility.Collapsed;
            lyricPanel.Visibility=current||next?Visibility.Visible:Visibility.Collapsed;
            if(fittedLyric!=line)PrepareLyricFlow(line,current);
            if(lastLyric==line)return;
            bool animate=current&&lastLyric!=null&&lyricPanel.IsVisible&&lyricPlaying&&LyricAnimationEnabled;
            lastLyric=line;
            if(animate) {
                AnimateLyricRow(lyricActive,lyricRise,3.5,.82,1,112);
                AnimateLyricRow(lyricNext,nextLyricRise,2,.44,LyricNextOpacity,125);
            } else {
                lyricRise.BeginAnimation(TranslateTransform.YProperty,null);
                lyricActive.BeginAnimation(OpacityProperty,null);
                nextLyricRise.BeginAnimation(TranslateTransform.YProperty,null);
                lyricNext.BeginAnimation(OpacityProperty,null);
            }
        }

        static void AnimateLyricRow(UIElement row,TranslateTransform offset,double rise,double from,double to,int milliseconds) {
            var duration=TimeSpan.FromMilliseconds(milliseconds);
            var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
            offset.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(rise,0,duration) {
                FillBehavior=FillBehavior.Stop,EasingFunction=ease
            });
            row.BeginAnimation(OpacityProperty,new DoubleAnimation(from,to,duration) {
                FillBehavior=FillBehavior.Stop,EasingFunction=ease
            });
        }

        void PrepareLyricFlow(string line,bool visible) {
            fittedLyric=line;
            lyricAccent.Text=line;
            lyricAccent.Clip=Geometry.Empty;
            lyricFlowFraction=double.NaN;
            flowClipElement=-1;
            flowClipLead=null;
            lyricFlowLayout=null;
            if(!visible)return;

            var layout=LyricPages.Layout(lyricCurrent,line,pageFontSize,VisualTreeHelper.GetDpi(lyricCurrent).PixelsPerDip);
            lyricCurrent.FontSize=lyricAccent.FontSize=pageFontSize;
            layout.MaxTextHeight=lyricCurrent.MaxHeight;
            lyricFlowLayout=layout;
            lyricFlowElements=StringInfo.ParseCombiningCharacters(line);
        }

        void SampleLyricFlow(double position) {
            lyricTiming.Sample(lyricGeneration,position,lyricClock.Elapsed.TotalSeconds,
                lyricPlaying,musicBackend=="client-linked");
            UpdateLyricFlow();
        }

        void UpdateLyricFlow() {
            if(lyricTiming.Generation!=lyricGeneration) {
                ApplyLyricFlow(0);
                return;
            }
            double playback;
            if(musicBackend=="direct" && directStarted && directPlayer!=null)
                playback=directPlayer.Position.TotalSeconds;
            else if(musicBackend=="local" && localStarted && localPlayer!=null)
                playback=localPlayer.Position.TotalSeconds;
            else
                playback=lyricTiming.PositionAt(lyricClock.Elapsed.TotalSeconds);
            playback+=config.Widgets.LyricOffset;
            int index=LrcParser.Index(lyrics,playback);
            var line=index>=0 && !String.IsNullOrWhiteSpace(lyrics[index].Text)?lyrics[index]:null;
            double dpi=VisualTreeHelper.GetDpi(lyricCurrent).PixelsPerDip;
            if (lyricPagesDirty || line!=(lyricPages==null?null:lyricPages.Line) || (lyricPages!=null && lyricPages.PixelsPerDip!=dpi)) {
                lyricPagesDirty=false;
                lyricPages=line==null?null:new LyricPages(line,lyricCurrent,dpi);
                pageFontSize=lyricPages==null?19.5:lyricPages.FontSize;
                fittedLyric=null;
                bool overflow=lyricPages!=null && lyricPages.Pages.Count>1;
                lyricPanel.IsHitTestVisible=overflow;
                lyricPanel.Background=overflow?Brushes.Transparent:null;
                lyricPanel.ToolTip=overflow?new TextBlock { Text=line.Text, MaxWidth=400, TextWrapping=TextWrapping.Wrap }:null;
                System.Windows.Automation.AutomationProperties.SetHelpText(lyricPanel,overflow?line.Text:"");
            }
            int pageIndex=lyricPages==null?0:lyricPages.At(playback);
            var page=lyricPages==null?null:lyricPages.Pages[pageIndex];
            string current=page==null?"":page.Text;
            string next=lyricPages!=null && pageIndex+1<lyricPages.Pages.Count?lyricPages.Pages[pageIndex+1].Text:
                (index+1<lyrics.Count?lyrics[index+1].Text:"");
            if(shownLyricIndex!=index||lyricCurrent.Text!=current||lyricNext.Text!=next||fittedLyric!=current) {
                shownLyricIndex=index;
                lyricCurrent.Text=current;
                lyricNext.Text=next;
                UpdateLyricPanel();
            }
            if(index<0||lyricFlowLayout==null) {
                ApplyLyricFlow(0);
                return;
            }
            double progress=1;
            if (line!=null && line.HasWordTiming && LyricAnimationEnabled) {
                double cursor=line.HighlightAt(playback)*line.ElementCount;
                progress=Math.Max(0,Math.Min(1,(cursor-page.First)/page.Count));
            }
            ApplyLyricFlow(progress);
        }

        void ApplyLyricFlow(double progress) {
            if(progress==lyricFlowFraction||((progress>0&&progress<1)&&Math.Abs(progress-lyricFlowFraction)<.0015))return;
            lyricFlowFraction=progress;
            if(progress<=0||progress>=1||lyricFlowLayout==null) {
                flowClipElement=-1;
                flowClipLead=null;
                lyricAccent.Clip=progress>=1&&lyricFlowLayout!=null?null:Geometry.Empty;
                return;
            }

            double cursor=progress*lyricFlowElements.Length;
            int element=Math.Min(lyricFlowElements.Length-1,(int)cursor);
            if(flowClipElement!=element)UpdateLyricClipElement(element);
            if(flowClipLead!=null) {
                var bounds=flowClipLeadBounds;
                double width=bounds.Width*(cursor-element);
                double x=lyricCurrent.FlowDirection==FlowDirection.RightToLeft?bounds.Right-width:bounds.Left;
                flowClipLead.Rect=new Rect(x,bounds.Top,width,bounds.Height);
            }
        }

        void UpdateLyricClipElement(int element) {
            // Shape the text on element boundaries. Frames between them only resize the leading rectangle.
            flowClipElement=element;
            flowClipLead=null;
            int start=lyricFlowElements[element];
            int end=element+1<lyricFlowElements.Length?lyricFlowElements[element+1]:fittedLyric.Length;
            var coverage=new GeometryGroup {FillRule=FillRule.Nonzero};
            var origin=new Point(0,0);
            if(start>0) {
                var prefix=lyricFlowLayout.BuildHighlightGeometry(origin,0,start);
                if(prefix!=null)coverage.Children.Add(prefix);
            }
            var current=lyricFlowLayout.BuildHighlightGeometry(origin,start,end-start);
            if(current!=null&&!current.Bounds.IsEmpty) {
                flowClipLeadBounds=current.Bounds;
                flowClipLead=new RectangleGeometry(new Rect(flowClipLeadBounds.Left,flowClipLeadBounds.Top,0,flowClipLeadBounds.Height));
                coverage.Children.Add(flowClipLead);
            }
            lyricAccent.Clip=coverage;
        }
    }
}
