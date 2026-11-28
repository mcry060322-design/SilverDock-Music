using System;
using NAudio.Wave;
using NAudio.Dsp;

namespace SilverDock {
    public sealed class AudioSpectrum : IDisposable {
        const int Size=2048;
        readonly object gate=new object();
        readonly float[] samples=new float[Size];
        readonly double[] bands=new double[24];
        readonly Complex[] fft=new Complex[Size];
        WasapiLoopbackCapture capture;
        int cursor;
        DateTime updated=DateTime.MinValue,nextRetry=DateTime.MinValue;
        public string Error {get;private set;}
        public void Start(){
            if(capture!=null||DateTime.UtcNow<nextRetry)return;
            nextRetry=DateTime.UtcNow.AddSeconds(4);
            try {
                capture=new WasapiLoopbackCapture();capture.DataAvailable+=OnAudio;
                capture.RecordingStopped+=delegate {Error="音频输出已改变，正在重新连接";};
                capture.StartRecording();Error="";
            }catch(Exception ex){Error=ex.Message;Dispose();}
        }
        void OnAudio(object sender,WaveInEventArgs e){
            try {
                var format=((WasapiLoopbackCapture)sender).WaveFormat;
                int bytes=format.BitsPerSample/8,channels=format.Channels,frame=bytes*channels;
                bool floating=format.Encoding==WaveFormatEncoding.IeeeFloat;
                var ext=format as WaveFormatExtensible;
                if(ext!=null)floating=ext.SubFormat==new Guid("00000003-0000-0010-8000-00aa00389b71");
                for(int offset=0;offset+frame<=e.BytesRecorded;offset+=frame){
                    double value=0;
                    for(int c=0;c<channels;c++){
                        int p=offset+c*bytes;
                        if(floating&&bytes==4)value+=BitConverter.ToSingle(e.Buffer,p);
                        else if(bytes==2)value+=BitConverter.ToInt16(e.Buffer,p)/32768.0;
                        else if(bytes==3)value+=((e.Buffer[p]|e.Buffer[p+1]<<8|e.Buffer[p+2]<<16)<<8)/2147483648.0;
                        else if(bytes==4)value+=BitConverter.ToInt32(e.Buffer,p)/2147483648.0;
                    }
                    samples[cursor++]=(float)(value/channels);
                    if(cursor==Size){Analyze(format.SampleRate);Array.Copy(samples,Size/2,samples,0,Size/2);cursor=Size/2;}
                }
            }catch(Exception ex){Error=ex.Message;}
        }
        void Analyze(int rate){
            for(int i=0;i<Size;i++){fft[i].X=(float)(samples[i]*(.5-.5*Math.Cos(2*Math.PI*i/(Size-1))));fft[i].Y=0;}
            FastFourierTransform.FFT(true,11,fft);
            lock(gate){
                for(int b=0;b<bands.Length;b++){
                    double low=65*Math.Pow(12000.0/65,b/24.0),high=65*Math.Pow(12000.0/65,(b+1)/24.0);
                    int first=Math.Max(1,(int)(low*Size/rate)),last=Math.Min(Size/2-1,Math.Max(first,(int)(high*Size/rate)));
                    double magnitude=0;
                    for(int bin=first;bin<=last;bin++)magnitude=Math.Max(magnitude,Math.Sqrt(fft[bin].X*fft[bin].X+fft[bin].Y*fft[bin].Y));
                    // A modest treble lift keeps vocal harmonics legible beside strong bass.
                    double db=20*Math.Log10(Math.Max(1e-9,magnitude))+b*.3;
                    bands[b]=Math.Max(0,Math.Min(1,(db+76)/54));
                }
                updated=DateTime.UtcNow;
            }
        }
        public double[] Read(){
            if(capture!=null&&DateTime.UtcNow>=nextRetry&&!String.IsNullOrEmpty(Error)){Dispose();}
            Start();lock(gate){return DateTime.UtcNow.Subtract(updated).TotalMilliseconds<250?(double[])bands.Clone():new double[24];}
        }
        public void Dispose(){var old=capture;capture=null;if(old!=null){try{old.StopRecording();old.Dispose();}catch{}}}
    }
}
