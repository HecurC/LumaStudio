using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;

namespace Luma
{
    internal sealed class Signal
    {
        public readonly double[] Bands = new double[24];
        public double Bass, Mid, High, Rms;
        public bool Hit;
        public int Bpm, BeatIndex;
        public readonly long Time = Stopwatch.GetTimestamp();
    }

    // Hann-windowed FFT with 50% overlap. Only the derived levels cross threads.
    internal sealed class Analyzer
    {
        const int N=2048;
        readonly double[] data=new double[N], re=new double[N], im=new double[N], window=new double[N];
        readonly int[] bin=new int[N/2];
        readonly int rate;
        readonly Pulse pulse;
        int count;
        public Signal Last;
        public Analyzer(int sampleRate)
        {
            rate=sampleRate; pulse=new Pulse(rate);
            for(int i=0;i<N;i++) window[i]=0.5-0.5*Math.Cos(2*Math.PI*i/(N-1));
            for(int i=1;i<N/2;i++)
            {
                double hz=(double)i*rate/N;
                bin[i]=Math.Min(23,Math.Max(0,(int)(Math.Log(hz/45)/Math.Log(16000.0/45)*24)));
            }
        }
        public void Push(double sample)
        {
            data[count++]=sample;
            if(count<N) return;
            Analyze();
            Array.Copy(data,N/2,data,0,N/2);
            count=N/2;
        }
        void Analyze()
        {
            var s=new Signal();
            for(int i=0,j=0;i<N;i++)
            {
                re[j]=data[i]*window[i]; im[j]=0;
                s.Rms+=data[i]*data[i];
                int bit=N>>1;
                while((j & bit)!=0){j^=bit; bit>>=1;}
                j|=bit;
            }
            s.Rms=Math.Sqrt(s.Rms/N);
            for(int span=2;span<=N;span*=2)
            {
                double cos=Math.Cos(-2*Math.PI/span), sin=Math.Sin(-2*Math.PI/span);
                for(int offset=0;offset<N;offset+=span)
                {
                    double x=1,y=0;
                    for(int i=offset;i<offset+span/2;i++)
                    {
                        int k=i+span/2;
                        double a=x*re[k]-y*im[k], b=x*im[k]+y*re[k];
                        re[k]=re[i]-a; im[k]=im[i]-b; re[i]+=a; im[i]+=b;
                        double next=x*cos-y*sin; y=x*sin+y*cos; x=next;
                    }
                }
            }
            for(int i=1;i<N/2;i++)
            {
                double hz=(double)i*rate/N;
                if(hz<20 || hz>19000) continue;
                double energy=(re[i]*re[i]+im[i]*im[i])*16/(3.0*N*N);
                s.Bands[bin[i]]+=energy;
                if(hz<180) s.Bass+=energy;
                else if(hz<2600) s.Mid+=energy;
                else s.High+=energy;
            }
            s.Bass=Math.Sqrt(s.Bass); s.Mid=Math.Sqrt(s.Mid); s.High=Math.Sqrt(s.High);
            for(int i=0;i<s.Bands.Length;i++) s.Bands[i]=Math.Sqrt(s.Bands[i]);
            pulse.Read(s);
            Last=s;
        }
    }

    internal sealed class Endpoint
    {
        public string Id, Name;
        public override string ToString(){return Name;}
    }
    internal sealed class Audio : IDisposable
    {
        // WASAPI shared-mode, with loopback only for render endpoints.
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class Enumerator {}
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices
        {
            void EnumAudioEndpoints(int flow,int mask,out ICollection devices);
            void GetDefaultAudioEndpoint(int flow,int role,out IDevice dev);
            void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id,out IDevice dev);
        }
        [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICollection { void GetCount(out int n); void Item(int index,out IDevice dev); }
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice
        {
            void Activate(ref Guid iid,int context,IntPtr p,[MarshalAs(UnmanagedType.IUnknown)] out object instance);
            void OpenPropertyStore(int access,out IStore store);
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }
        [StructLayout(LayoutKind.Sequential)] struct Key { public Guid Group; public int Id; }
        [StructLayout(LayoutKind.Explicit,Size=24)] struct Variant
        {
            [FieldOffset(0)] public ushort Type;
            [FieldOffset(8)] public IntPtr Value;
        }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant value);
        [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IStore { void GetCount(); void GetAt(); void GetValue(ref Key key,out Variant value); }
        [ComImport,Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IClient
        {
            void Initialize(int share,int flags,long duration,long period,IntPtr fmt,IntPtr session);
            void GetBufferSize(); void GetStreamLatency(); void GetCurrentPadding(); void IsFormatSupported();
            void GetMixFormat(out IntPtr format);
            void GetDevicePeriod(); void Start(); void Stop(); void Reset(); void SetEventHandle();
            void GetService(ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)] out object instance);
        }
        [ComImport,Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICapture
        {
            void GetBuffer(out IntPtr ptr,out int frames,out int flags,IntPtr pos,IntPtr time);
            void ReleaseBuffer(int frames);
            void GetNextPacketSize(out int frames);
        }
        static void Release(object o) { if(o!=null) Marshal.ReleaseComObject(o); }
        public static List<Endpoint> Devices(bool mic)
        {
            var result=new List<Endpoint>();
            IDevices system=(IDevices)new Enumerator();
            ICollection list=null;
            try
            {
                system.EnumAudioEndpoints(mic ? 1 : 0,1,out list);
                int count; list.GetCount(out count);
                for(int i=0;i<count;i++)
                {
                    IDevice device=null; IStore properties=null;
                    try
                    {
                        list.Item(i,out device);
                        var ep=new Endpoint();
                        device.GetId(out ep.Id);
                        device.OpenPropertyStore(0,out properties);
                        var key=new Key{Group=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id=14};
                        Variant value;
                        properties.GetValue(ref key,out value);
                        try { if(value.Type==31) ep.Name=Marshal.PtrToStringUni(value.Value); }
                        finally { PropVariantClear(ref value); }
                        if(!string.IsNullOrEmpty(ep.Name)) result.Add(ep);
                    }
                    catch(COMException) { }
                    finally { Release(properties);Release(device); }
                }
            }
            finally { Release(list);Release(system); }
            return result;
        }
        // Hold short transients between the 100 ms Bluetooth updates.
        readonly object gate=new object();
        Signal peak;
        public Signal Peak()
        {
            lock(gate) {var value=peak;peak=null;return value;}
        }
        void Publish(Signal next)
        {
            if(next==null)return;
            lock(gate)
            {
                if(peak!=null)
                {
                    next.Hit|=peak.Hit;
                    next.Bass=Math.Max(peak.Bass,next.Bass);
                    next.Mid=Math.Max(peak.Mid,next.Mid);
                    next.High=Math.Max(peak.High,next.High);
                    next.Rms=Math.Max(peak.Rms,next.Rms);
                    for(int i=0;i<24;i++) next.Bands[i]=Math.Max(peak.Bands[i],next.Bands[i]);
                }
                peak=next;
            }
        }
        public volatile string Error;
        public volatile bool Ready;
        volatile bool stopping;
        readonly Thread worker;
        public Audio(bool mic,string endpoint)
        {
            worker=new Thread(new ThreadStart(()=>Capture(mic,endpoint))) {IsBackground=true,Name="Luma WASAPI"};
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
        }
        public void Dispose(){stopping=true;worker.Join(300);}
        void Capture(bool mic,string id)
        {
            IDevices devices=null; IDevice device=null;
            IClient client=null; ICapture input=null;
            IntPtr fmt=IntPtr.Zero;
            try
            {
                devices=(IDevices)new Enumerator();
                if(string.IsNullOrEmpty(id)) devices.GetDefaultAudioEndpoint(mic ? 1 : 0,1,out device);
                else devices.GetDevice(id,out device);
                object instance;
                Guid iid=typeof(IClient).GUID;
                device.Activate(ref iid,23,IntPtr.Zero,out instance);
                client=(IClient)instance;
                client.GetMixFormat(out fmt);
                int tag=(ushort)Marshal.ReadInt16(fmt), channels=Marshal.ReadInt16(fmt,2);
                int rate=Marshal.ReadInt32(fmt,4), stride=Marshal.ReadInt16(fmt,12), bits=Marshal.ReadInt16(fmt,14);
                if(tag==65534 && Marshal.ReadInt16(fmt,16)>=22) tag=Marshal.ReadInt32(fmt,24);
                if(!((tag==3 && bits==32) || (tag==1 && (bits==16 || bits==24 || bits==32))) ||
                    channels<1 || channels>64 || stride!=channels*(bits/8) || rate<8000 || rate>384000)
                    throw new NotSupportedException(Language.Get("Выбери устройство с форматом PCM или Float 32."));
                client.Initialize(0,mic ? 0 : 0x20000,1000000,0,fmt,IntPtr.Zero);
                iid=typeof(ICapture).GUID;
                client.GetService(ref iid,out instance); input=(ICapture)instance;
                var analyzer=new Analyzer(rate);
                byte[] bytes=new byte[stride*rate/8];
                if(stopping) return;
                client.Start(); Ready=true;
                while(!stopping)
                {
                    int size; input.GetNextPacketSize(out size);
                    if(size==0){ Thread.Sleep(7); continue; }
                    IntPtr ptr; int n,flags;
                    input.GetBuffer(out ptr,out n,out flags,IntPtr.Zero,IntPtr.Zero);
                    try
                    {
                        bool silent=(flags&2)!=0 || ptr==IntPtr.Zero;
                        if(!silent)
                        {
                            if(bytes.Length<n*stride) bytes=new byte[n*stride];
                            Marshal.Copy(ptr,bytes,0,n*stride);
                        }
                        for(int i=0;i<n;i++)
                        {
                            double sample=0;
                            if(!silent)
                            {
                                for(int ch=0;ch<channels;ch++)
                                {
                                    int k=i*stride+ch*(bits/8);
                                    if(tag==3) sample+=BitConverter.ToSingle(bytes,k);
                                    else if(bits==16) sample+=BitConverter.ToInt16(bytes,k)/32768.0;
                                    else if(bits==24) sample+=((bytes[k]<<8)|(bytes[k+1]<<16)|(bytes[k+2]<<24))/2147483648.0;
                                    else sample+=BitConverter.ToInt32(bytes,k)/2147483648.0;
                                }
                                sample/=channels;
                            }
                            analyzer.Push(sample>=-4 && sample<=4 ? sample : 0);
                        }
                        Publish(analyzer.Last);analyzer.Last=null;
                    }
                    finally { input.ReleaseBuffer(n); }
                }
            }
            catch(Exception ex){Error=ex.Message+" (0x"+ex.HResult.ToString("X8")+")";}
            finally
            {
                if(Ready) try{client.Stop();}catch(COMException){}
                if(fmt!=IntPtr.Zero) Marshal.FreeCoTaskMem(fmt);
                Release(input);Release(client);Release(device);Release(devices);
            }
        }
    }
}

