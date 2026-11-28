using System;

namespace SilverDock {
    internal sealed class LyricPlaybackClock {
        double reported, anchor, sampledAt, horizon;
        bool running, quantized;
        public int Generation {get;private set;}

        public LyricPlaybackClock() {Generation=-1;}

        public void Sample(int generation,double position,double now,bool playing,bool wholeSecondClock) {
            bool sameTrack=Generation==generation&&quantized==wholeSecondClock;
            double change=position-reported;
            bool repeated=sameTrack&&Math.Abs(change)<=.002;
            if(repeated&&playing==running)return;

            double estimate=PositionAt(now);
            double corrected=position;
            if(repeated) {
                // A pause or resume can arrive between the client's whole-second reports.
                corrected=estimate;
            } else if(sameTrack&&playing&&running&&change>0&&Math.Abs(change-(now-sampledAt))<=.46&&
                Math.Abs(estimate-position)<=.28) {
                corrected=Math.Max(position,Math.Min(estimate,position+.10));
            }

            Generation=generation;
            quantized=wholeSecondClock;
            reported=position;
            anchor=corrected;
            sampledAt=now;
            horizon=wholeSecondClock?1.02:.55;
            running=playing;
        }

        public double PositionAt(double now) {
            if(!running)return anchor;
            // A frozen or missing source sample must not advance the lyrics indefinitely.
            return Math.Min(reported+horizon,anchor+Math.Max(0,now-sampledAt));
        }
    }
}
