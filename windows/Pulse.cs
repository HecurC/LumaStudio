using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luma
{
    // One update per FFT hop. Log compression keeps quiet attacks visible.
    internal sealed class Pulse
    {
        readonly double hop;
        readonly double[] previous=new double[24];
        readonly Queue<double> intervals=new Queue<double>();
        double clock, mean, variance, last=-5;
        int hits;
        public Pulse(int sampleRate){hop=1024.0/sampleRate;}
        public void Read(Signal s)
        {
            clock+=hop;
            double flux=0;
            for(int i=0;i<24;i++)
            {
                double level=Math.Log(1+80*s.Bands[i]);
                flux+=Math.Max(0,level-previous[i])*(i<7 ? 1.65:0.8);
                previous[i]=level;
            }
            double delta=flux-mean, alpha=Math.Min(1,hop/0.8);
            bool attack=flux>Math.Max(0.38,mean+1.6*Math.Sqrt(variance)) && s.Rms>0.004;
            mean+=alpha*delta;
            variance=(1-alpha)*(variance+alpha*delta*delta);
            if(clock-last>2.1) intervals.Clear();
            if(attack && clock-last>=0.267)
            {
                double gap=clock-last;
                if(gap<=1.05) intervals.Enqueue(gap);
                if(intervals.Count>10) intervals.Dequeue();
                last=clock; hits++; s.Hit=true;
            }
            if(intervals.Count>=3)
            {
                var ordered=intervals.OrderBy(t=>t).ToArray();
                double center=ordered[ordered.Length/2];
                var valid=ordered.Where(x=>Math.Abs(x-center)<center*0.14).ToArray();
                if(valid.Length>=3 && valid.Length*2>=ordered.Length)
                    s.Bpm=(int)Math.Round(60.0/valid.Average());
            }
            s.BeatIndex=hits;
        }
    }

    // Render a chrome trefoil with a depth buffer once, outside the frame loop.
    internal static class Artwork
    {
        public static BitmapSource Render()
        {
            const int w=1116,h=250;
            var pixels=new byte[w*h*4];
            var depth=new double[w*h];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            {
                int i=y*w+x;
                depth[i]=-1000;
                double u=x/(double)w,v=y/(double)h;
                double cloud=Math.Exp(-14*Math.Pow(u-.77,2)-3*Math.Pow(v-.46,2));
                double grid=(x%44==0 || y%44==0) ? (5+13*u) : 0;
                double light=cloud*(.7+.3*Math.Cos(17*u+v*4));
                Put(pixels,i,15+58*light+grid,15+28*light+grid,33+108*cloud+grid);
            }
            for(int j=0;j<3200;j++)
            {
                double t=j*2*Math.PI/3200;
                double x0=818+79*(Math.Sin(t)+2*Math.Sin(2*t));
                double y0=129+32*(Math.Cos(t)-2*Math.Cos(2*t))-.135*(x0-818);
                double z0=-48*Math.Sin(3*t);
                double r=24+5*Math.Cos(3*t);
                for(int yy=(int)(y0-r);yy<=y0+r;yy++) for(int xx=(int)(x0-r);xx<=x0+r;xx++)
                {
                    if(xx<0||xx>=w||yy<0||yy>=h) continue;
                    double dx=(xx-x0)/r,dy=(yy-y0)/r;
                    double m=1-dx*dx-dy*dy;
                    if(m<0)continue;
                    int i=yy*w+xx;
                    double nz=Math.Sqrt(m), z=z0+r*nz;
                    if(z<=depth[i])continue;
                    depth[i]=z;
                    double a=dy*nz*2+.32*dx+.15*Math.Cos(t*3);
                    double rim=Math.Pow(1-nz,2);
                    double spec=185*Math.Exp(-85*(a+.65)*(a+.65))+166*Math.Exp(-130*(a-.24)*(a-.24));
                    double band=0.5+0.5*Math.Sin(6*a+2*t);
                    Put(pixels,i,78+105*band+spec+rim*92,48+84*band+spec+rim*100+64*dx,147+94*band+spec+122*rim);
                }
            }
            var b=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);
            b.Freeze();return b;
        }
        static void Put(byte[] p,int i,double r,double g,double b)
        {
            p[4*i]=(byte)Math.Max(0,Math.Min(255,b));
            p[4*i+1]=(byte)Math.Max(0,Math.Min(255,g));
            p[4*i+2]=(byte)Math.Max(0,Math.Min(255,r));p[4*i+3]=255;
        }
    }
}