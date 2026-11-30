using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SilverDock {
    internal struct LyricWord {
        public double Start, Duration;
        public int FirstElement, EndElement, AfterSpace;
    }

    public class LyricLine {
        public double Seconds;
        public string Text;
        internal LyricWord[] Words;
        internal int ElementCount;
        public bool HasWordTiming { get { return Words != null && Words.Length > 0; } }

        public double HighlightAt(double playback) {
            if (!HasWordTiming) return 1;
            int low = 0, high = Words.Length;
            while (low < high) {
                int middle = low + (high - low) / 2;
                if (Words[middle].Start <= playback) low = middle + 1;
                else high = middle;
            }
            if (low == 0) return 0;
            LyricWord word = Words[low - 1];
            if (playback >= word.Start + word.Duration)
                return low == Words.Length ? 1 : (double)word.AfterSpace / ElementCount;
            double elapsed = (playback - word.Start) / word.Duration;
            return (word.FirstElement + (word.EndElement - word.FirstElement) * elapsed) / ElementCount;
        }
    }

    public static class LrcParser {
        static readonly Regex Offset = new Regex(@"\[offset:([+-]?\d+)\]", RegexOptions.IgnoreCase);
        static readonly Regex LineStamp = new Regex(@"\[([0-9]{1,3}):([0-9]{2}(?:[.:][0-9]{1,3})?)\]");
        static readonly Regex YrcHeader = new Regex(@"^\[(\d+),(\d+)\]");
        static readonly Regex WordStamp = new Regex(@"\((-?\d+),(-?\d+),-?\d+\)");

        public static List<LyricLine> Parse(string content) {
            var lines = new List<LyricLine>();
            if (String.IsNullOrEmpty(content)) return lines;
            int offsetMs;
            Int32.TryParse(Offset.Match(content).Groups[1].Value, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out offsetMs);
            double offset = offsetMs / 1000.0;
            foreach (string raw in content.Split('\n')) {
                string line = raw.Trim().TrimStart('\uFEFF');
                if (line.Length == 0 || line[0] == '{') continue;
                Match header = YrcHeader.Match(line);
                if (header.Success) {
                    LyricLine timed = ParseYrcLine(line, header, offset);
                    if (timed != null) lines.Add(timed);
                    continue;
                }
                var tags = LineStamp.Matches(line);
                if (tags.Count == 0) continue;
                string text = Regex.Replace(line, @"\[[^\]]+\]", "").Trim();
                foreach (Match tag in tags) {
                    double seconds = Double.Parse(tag.Groups[2].Value.Replace(':', '.'), CultureInfo.InvariantCulture);
                    lines.Add(new LyricLine { Seconds = Int32.Parse(tag.Groups[1].Value) * 60 + seconds + offset, Text = text });
                }
            }
            return lines.OrderBy(line => line.Seconds).ToList();
        }

        static LyricLine ParseYrcLine(string line, Match header, double offset) {
            int lineMs;
            if (!Int32.TryParse(header.Groups[1].Value, out lineMs)) return null;
            var result = new LyricLine { Seconds = lineMs / 1000.0 + offset };
            string body = line.Substring(header.Length);
            var tags = WordStamp.Matches(body);
            if (tags.Count == 0) {
                result.Text = body.Trim();
                return result;
            }
            var text = new StringBuilder(body.Substring(0, tags[0].Index));
            var words = new List<LyricWord>(tags.Count);
            bool valid = String.IsNullOrWhiteSpace(text.ToString());
            int previousMs = -1;
            for (int i = 0; i < tags.Count; i++) {
                Match tag = tags[i];
                int start = tag.Index + tag.Length;
                int end = i + 1 < tags.Count ? tags[i + 1].Index : body.Length;
                int first = start, last = end;
                while (first < end && Char.IsWhiteSpace(body[first])) first++;
                while (last > first && Char.IsWhiteSpace(body[last - 1])) last--;
                int prefix = text.Length;
                text.Append(body, start, end - start);
                if (first == last) continue;
                int startMs, durationMs;
                if (!Int32.TryParse(tag.Groups[1].Value, out startMs) ||
                    !Int32.TryParse(tag.Groups[2].Value, out durationMs) ||
                    startMs < 0 || durationMs < 0 || startMs < previousMs) {
                    valid = false;
                    continue;
                }
                previousMs = startMs;
                words.Add(new LyricWord {
                    Start = startMs / 1000.0 + offset, Duration = durationMs / 1000.0,
                    FirstElement = prefix + first - start, EndElement = prefix + last - start,
                    AfterSpace = text.Length
                });
            }
            result.Text = text.ToString();
            if (!valid || words.Count == 0) return result;
            // The WPF reveal uses text elements. Map UTF-16 boundaries once, including
            // combining marks and surrogate pairs that may straddle timing tags.
            int[] elements = StringInfo.ParseCombiningCharacters(result.Text);
            result.ElementCount = elements.Length;
            result.Words = words.ToArray();
            for (int i = 0; i < result.Words.Length; i++) {
                var word = result.Words[i];
                word.FirstElement = ElementAt(elements, word.FirstElement);
                word.EndElement = ElementAt(elements, word.EndElement);
                word.AfterSpace = ElementAt(elements, word.AfterSpace);
                result.Words[i] = word;
            }
            return result;
        }

        static int ElementAt(int[] elements, int position) {
            int index = Array.BinarySearch(elements, position);
            return index >= 0 ? index : ~index;
        }

        public static int Index(List<LyricLine> lines, double seconds) {
            int low = 0, high = lines.Count;
            while (low < high) {
                int middle = low + (high - low) / 2;
                if (lines[middle].Seconds <= seconds) low = middle + 1;
                else high = middle;
            }
            return low - 1;
        }
    }
}
