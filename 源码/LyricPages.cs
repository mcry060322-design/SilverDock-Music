using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SilverDock {
    internal sealed class LyricPage {
        public string Text;
        public int First, Count;
        public double StartsAt;
    }

    internal sealed class LyricPages {
        public readonly LyricLine Line;
        public readonly double PixelsPerDip;
        public readonly List<LyricPage> Pages = new List<LyricPage>();
        public double FontSize { get; private set; }

        internal static FormattedText Layout(TextBlock style, string text, double size, double dpi) {
            var face = new Typeface(style.FontFamily, style.FontStyle, style.FontWeight, style.FontStretch);
            return new FormattedText(text, CultureInfo.CurrentUICulture, style.FlowDirection, face, size,
                Brushes.White, null, TextOptions.GetTextFormattingMode(style), dpi) {
                MaxTextWidth = style.Width, LineHeight = style.LineHeight, TextAlignment = style.TextAlignment,
                Trimming = TextTrimming.CharacterEllipsis
            };
        }

        public LyricPages(LyricLine line, TextBlock style, double dpi) {
            Line = line;
            PixelsPerDip = dpi;
            FontSize = 19.5;
            int[] elements = StringInfo.ParseCombiningCharacters(line.Text);
            var probe = new TextBlock {
                FontFamily=style.FontFamily, FontSize=FontSize, FontWeight=style.FontWeight, FontStyle=style.FontStyle,
                FontStretch=style.FontStretch, FlowDirection=style.FlowDirection, Language=style.Language,
                LineStackingStrategy=style.LineStackingStrategy, LineHeight=style.LineHeight,
                TextWrapping=TextWrapping.Wrap, TextTrimming=TextTrimming.None
            };
            TextOptions.SetTextFormattingMode(probe, TextOptions.GetTextFormattingMode(style));
            var layout = Layout(style, line.Text, FontSize, dpi);
            while (FontSize > 15 && !Fits(probe, style, line.Text, layout)) {
                FontSize -= 1.5;
                probe.FontSize = FontSize;
                layout.SetFontSize(FontSize);
            }
            if (Fits(probe, style, line.Text, layout)) {
                Pages.Add(new LyricPage { Text=line.Text, Count=elements.Length, StartsAt=line.Seconds });
                return;
            }
            FontSize=19.5;
            probe.FontSize=FontSize;
            int start=0;
            while (start < elements.Length) {
                int low=start+1, high=elements.Length;
                // Grow the search window from the visible page, even for very large imports.
                for (int step=16; (long)start+step<high; step*=2) {
                    int end=start+step;
                    if (!FitsRange(probe,style,elements,start,end)) { high=end-1; break; }
                    low=end;
                    if(step>Int32.MaxValue/2) break;
                }
                while (low<high) {
                    int middle=low+(high-low+1)/2;
                    if (FitsRange(probe,style,elements,start,middle)) low=middle;
                    else high=middle-1;
                }
                int limit=low;
                if (limit<elements.Length) limit=BreakAt(elements,start,limit);
                string text=Slice(elements,start,limit);
                Pages.Add(new LyricPage { Text=text, First=start, Count=limit-start, StartsAt=StartsAt(start) });
                start=limit;
            }
        }

        static bool Fits(TextBlock probe, TextBlock style, string text, FormattedText layout) {
            probe.Text=text;
            probe.Measure(new Size(style.Width,Double.PositiveInfinity));
            return probe.DesiredSize.Height<=style.MaxHeight+.01 && layout.Height<=style.MaxHeight+.01;
        }
        bool FitsRange(TextBlock probe, TextBlock style, int[] elements, int first, int end) {
            string text=Slice(elements,first,end);
            return Fits(probe, style, text, Layout(style,text,FontSize,PixelsPerDip));
        }
        string Slice(int[] elements,int first,int end) {
            int charEnd=end==elements.Length?Line.Text.Length:elements[end];
            return Line.Text.Substring(elements[first],charEnd-elements[first]);
        }
        int BreakAt(int[] elements,int first,int limit) {
            if (Line.HasWordTiming) {
                int candidate=limit;
                foreach (var word in Line.Words) {
                    if (word.FirstElement>=limit) break;
                    if (word.EndElement>limit && word.FirstElement>first) candidate=word.FirstElement;
                }
                limit=candidate;
            } else {
                // Avoid splitting an ordinary word when a nearby space provides a clean break.
                for (int i=limit; i>first+(limit-first)/2; i--)
                    if (Char.IsWhiteSpace(Line.Text,elements[i]-1)) { limit=i; break; }
            }
            int safe=limit;
            while (safe>first && !SafeBoundary(elements,safe)) safe--;
            if (safe>first) return safe;
            while (limit<elements.Length && !SafeBoundary(elements,limit)) limit++;
            return limit;
        }
        bool SafeBoundary(int[] elements,int index) {
            int offset=elements[index];
            if (Line.Text[offset-1]=='\u200D' || Line.Text[offset]=='\u200D') return false;
            int scalar=Char.IsSurrogatePair(Line.Text,offset)?Char.ConvertToUtf32(Line.Text,offset):Line.Text[offset];
            if (scalar>=0x1F3FB && scalar<=0x1F3FF) return false;
            if (scalar<0x1F1E6 || scalar>0x1F1FF) return true;
            int preceding=0;
            for (int i=offset-2; i>=0 && Char.IsSurrogatePair(Line.Text,i); i-=2) {
                int previous=Char.ConvertToUtf32(Line.Text,i);
                if (previous<0x1F1E6 || previous>0x1F1FF) break;
                preceding++;
            }
            return preceding%2==0;
        }
        double StartsAt(int first) {
            if (!Line.HasWordTiming || first==0) return Line.Seconds;
            foreach (var word in Line.Words) {
                if (first<=word.FirstElement) return word.Start;
                if (first<word.EndElement)
                    return word.Start+word.Duration*(first-word.FirstElement)/(word.EndElement-word.FirstElement);
            }
            var last=Line.Words[Line.Words.Length-1];
            return last.Start+last.Duration;
        }
        public int At(double playback) {
            if (!Line.HasWordTiming) return 0;
            int low=0, high=Pages.Count-1;
            while (low<high) {
                int mid=low+(high-low+1)/2;
                if (Pages[mid].StartsAt<=playback) low=mid;
                else high=mid-1;
            }
            return low;
        }
    }
}
