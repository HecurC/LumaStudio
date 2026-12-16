using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace Luma
{
    internal sealed partial class Panel
    {
        const int DisplayMode=32;
        int monitor,zone,generation;
        bool grabbing;
        Color ambience;
        readonly List<Button> zones=new List<Button>();
        readonly List<Border> cells=new List<Border>();
        double beat,beatHue;
        int bpm;
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr source);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr bmp);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc,int mode);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dest,int x,int y,int w,int h,IntPtr src,int a,int b,int c,int d,uint rop);

        // Only a downscaled surface exists in memory. The phone never receives pixels.
        static Color[] Sample(Drawing.Rectangle screen,int area,IntPtr input=default(IntPtr))
        {
            const int w=64,h=36;
            var result=new Color[16];
            using(var bitmap=new Drawing.Bitmap(w,h,Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using(var gfx=Drawing.Graphics.FromImage(bitmap))
                {
                    var src=input==IntPtr.Zero ? GetDC(IntPtr.Zero):input;
                    if(src==IntPtr.Zero) throw new InvalidOperationException("GDI");
                    var dest=gfx.GetHdc();
                    try
                    {
                        SetStretchBltMode(dest,4);
                        if(!StretchBlt(dest,0,0,w,h,src,screen.Left,screen.Top,screen.Width,screen.Height,0xCC0020))
                            throw new InvalidOperationException("StretchBlt");
                    }
                    finally{gfx.ReleaseHdc(dest);if(input==IntPtr.Zero)ReleaseDC(IntPtr.Zero,src);}
                }
                for(int stripe=0;stripe<16;stripe++)
                {
                    double r=0,g=0,b=0,n=0;
                    for(int x=stripe*4;x<stripe*4+4;x++)for(int y=0;y<h;y++)
                    {
                        if(area==0 && x>=6 && x<w-6 && y>=5 && y<h-5)continue;
                        if(area==2 && (x<12 || x>=w-12 || y<8 || y>=h-8))continue;
                        var p=bitmap.GetPixel(x,y);
                        double weight=0.16+p.GetSaturation()+p.GetBrightness()*0.32;
                        r+=p.R*weight;g+=p.G*weight;b+=p.B*weight;n+=weight;
                    }
                    if(n!=0)result[stripe]=Color.FromRgb((byte)(r/n),(byte)(g/n),(byte)(b/n));
                }
            }
            return result;
        }
        static Color Average(Color[] samples,double gain)
        {
            double r=0,g=0,b=0,n=0;
            foreach(var c in samples)
            {
                if(c.A==0)continue;
                double amount=0.25+(Math.Max(c.R,Math.Max(c.G,c.B))-Math.Min(c.R,Math.Min(c.G,c.B)))/128.0;
                r+=amount*c.R;g+=amount*c.G;b+=amount*c.B;n+=amount;
            }
            if(n==0)return System.Windows.Media.Colors.Black;
            r/=n;g/=n;b/=n;
            double grey=.2126*r+.7152*g+.0722*b;
            Func<double,byte> boost=v=>(byte)Math.Round(Math.Min(255,Math.Max(0,grey+(v-grey)*gain)));
            return Color.FromRgb(boost(r),boost(g),boost(b));
        }
        async void Grab()
        {
            if(grabbing || test)return;
            grabbing=true;
            int id=generation;
            try
            {
                var bounds=Forms.Screen.AllScreens[monitor].Bounds;int area=zone;
                var pixels=await Task.Run(()=>Sample(bounds,area));
                if(closed || id!=generation || mode!=DisplayMode)return;
                for(int i=0;i<16;i++)cells[i].Background=new SolidColorBrush(pixels[i]);
                var frame=Average(pixels,Ui<Slider>("Boost").Value/100);
                ambience=Mix(ambience,frame,1-Ui<Slider>("Smoothness").Value/100);
                Label("ScreenStatus").Text=bounds.Width+" × "+bounds.Height+"    /    #"+Code(ambience);
            }
            catch(Exception e)
            {
                if(!closed && id==generation){Log(e.Message);SetMode(0);Note(T("Захват недоступен. Проверь монитор.","Capture unavailable. Check the display."));}
            }
            finally{grabbing=false;}
        }
        void MonitorName()
        {
            var screens=Forms.Screen.AllScreens;
            if(monitor>=screens.Length)monitor=0;
            if(screens.Length==0)return;
            var r=screens[monitor].Bounds;
            Btn("Monitor").Content="⌄   "+T("Монитор ","Monitor ")+(monitor+1)+"   /   "+r.Width+" × "+r.Height;
        }
        void InitLive()
        {
            Ui<Image>("Hero").Source=Artwork.Render();
            for(int i=0;i<16;i++)
            {
                var cell=new Border{Margin=new Thickness(1),CornerRadius=new CornerRadius(4),Background=Paint("292D47")};
                Ui<System.Windows.Controls.Panel>("Samples").Children.Add(cell);cells.Add(cell);
            }
            Group("Zones",new[]{Language.Get("Края"),Language.Get("Весь экран"),Language.Get("Центр")},zones,i=>{zone=i;Mark(zones,i);});
            Mark(zones,0);
            monitor=Math.Max(0,Array.FindIndex(Forms.Screen.AllScreens,s=>s.Primary));
            MonitorName();
            Btn("Monitor").Click+=(s,e)=>{monitor++;MonitorName();};
            Btn("Capture").Click+=(s,e)=>{
                if(mode==DisplayMode)SetMode(0);
                else {ambience=selected;SetMode(DisplayMode);Note(T("Сверни Luma, чтобы окно не влияло на цвет.","Minimize Luma to exclude its window."));}
            };
            foreach(string id in new[]{"Boost","Smoothness"})
            {
                var slider=Ui<Slider>(id);
                var value=Label(id=="Boost"?"BoostVal":"SmoothVal");
                slider.ValueChanged+=(s,e)=>value.Text=(int)slider.Value+" %";
                value.Text=(int)slider.Value+" %";
            }
            var seek=Ui<Grid>("Scrub");
            seek.MouseLeftButtonDown+=(s,e)=>{seek.CaptureMouse();Seek(e.GetPosition(seek).X);};
            seek.MouseMove+=(s,e)=>{if(seek.IsMouseCaptured)Seek(e.GetPosition(seek).X);};
            seek.MouseLeftButtonUp+=(s,e)=>{seek.ReleaseMouseCapture();};
            Ui<Slider>("Weight").ValueChanged+=(s,e)=>{
                if(editing)return;
                weights[slot][cursor]=(int)Ui<Slider>("Weight").Value;
                DrawTrack();SaveStudio();
            };
        }

        // Duration weights follow their keyframes through insertion, removal and sorting.
        readonly List<int>[] weights={new List<int>(),new List<int>(),new List<int>()};
        bool editing;
        double offset;
        List<int> Weights {get{return weights[slot];}}
        void Seek(double x)
        {
            if(mode!=Custom)SetMode(Custom);
            offset=Math.Min(.999999,Math.Max(0,x/Ui<Grid>("Scrub").ActualWidth));
            cycle.Restart();
            cursor=Segment(offset);Rebuild();
            Preview(Track(offset));
        }
        int Segment(double t)
        {
            double x=(t-Math.Floor(t))*Weights.Sum();
            for(int k=0;k<Weights.Count;k++){x-=Weights[k];if(x<0)return k;}
            return 0;
        }
        Color Track(double t)
        {
            t-=Math.Floor(t);
            int i=Segment(t);
            double f=(t*Weights.Sum()-Weights.Take(i).Sum())/Weights[i];
            if(blends[slot]==2) f=0;
            else if(blends[slot]==0)f=f*f*(3-2*f);
            return Mix(Timeline[i],Timeline[(i+1)%Timeline.Count],f);
        }
        void DrawTrack()
        {
            int total=Weights.Sum();
            if(total==0)return;
            editing=true;Ui<Slider>("Weight").Value=Weights[cursor];editing=false;
            double seconds=lengths[slot]/(double)total;
            Label("FrameTime").Text=T("Кадр ","Frame ")+(cursor+1)+"   "+(seconds*Weights[cursor]).ToString("0.00")+T(" с"," s");
            var ticks=Ui<Canvas>("Divisions"); ticks.Children.Clear();
            double position=0;
            for(int i=0;i<Timeline.Count;i++)
            {
                var mark=new TextBlock{Text=(position*seconds).ToString("0.0"),Background=Paint("161526"),Foreground=Brushes.White,FontSize=10,Padding=new Thickness(2)};
                if(Weights[i]*552.0/total>=30){Canvas.SetLeft(mark,position*552/total);ticks.Children.Add(mark);}
                var line=new Border{Width=1,Height=38,Background=Brushes.White,Opacity=.48};
                Canvas.SetLeft(line,position*552/total);ticks.Children.Add(line);
                position+=Weights[i];
            }
            Ramp("Sequence",Custom);
        }
        Color Extra(int id,double t)
        {
            double a=2*Math.PI*t,w=0.5-0.5*Math.Cos(a);
            switch(id)
            {
                case 16:return Colors.Hsv(222+44*w,0.96,.6+.4*w);
                case 17:return Colors.Hsv(317+76*w,.91,.94);
                case 18:return Colors.Hsv(76+12*w,.27,.25+.14*w);
                case 19:return Colors.Hsv(240+98*w,.98,.69+.26*Math.Cos(4*a));
                case 20:return Colors.Hsv(34,.56,.70+.06*Math.Sin(a*7)+.035*Math.Cos(a*23));
                case 21:return Colors.Hsv(200+90*w,.47+.14*Math.Sin(a*3),.65+.25*w);
                case 22:return Colors.Hsv(305+175*w+25*Math.Sin(a*5),.99,.91+.08*Math.Cos(a*6));
                case 23:return Colors.Hsv(53+7*w,.21,.56+.13*w);
                case 24:return Colors.Hsv(173+20*w+7*Math.Sin(a*5),.84,.62+.24*Math.Cos(a*3));
                case 25:return Mix(Parse("263050"),Parse("A5B9EF"),.7*Math.Pow(.5+.5*Math.Cos(2*a+.75),9));
                case 26:return Colors.Hsv(281+49*Math.Cos(a*2),.93,.62+.33*w);
                case 27:return Colors.Hsv(18+20*w,.73+.22*w,.53+.3*w);
                case 28:return Colors.Hsv(222+26*Math.Sin(a),.44,.15+.42*Math.Pow(w,5));
                default:return Colors.Hsv(268+94*w,.83,.33+.5*Math.Sin(a)*Math.Sin(a));
            }
        }
    }
}