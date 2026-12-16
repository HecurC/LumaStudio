using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path=System.IO.Path;

namespace Luma
{
    internal sealed partial class Panel
    {
        const int Custom=16, Music=17;
        readonly Color[] nostalgia={Parse("4700FF"),Parse("FD109E"),Parse("7712FF"),Parse("00CFFF"),Parse("7114FF"),Parse("FF2076")};
        readonly string[] effects={"Цвет","Радуга","Аврора","Дыхание","Закат","Океан","Неон","Пламя","Сакура","Север","Пульс","Кислота","2021","Вишня","VHS","Рассвет"};
        readonly string[] soundNames={"Спектр","Бас","Пульс","Голос","Неон","Палитра"};
        readonly List<Color>[] scenes = {
            new List<Color>{Parse("5F00FF"),Parse("FF1376"),Parse("00CCFF")},
            new List<Color>{Parse("FF480A"),Parse("FFCA62"),Parse("BC3764"),Parse("341184")},
            new List<Color>{Parse("10FFA0"),Parse("1426BD"),Parse("00BFCE")}
        };
        readonly int[] blends={0,1,0}, lengths={12,20,8};
        readonly List<Button> tabs=new List<Button>(), slots=new List<Button>(), transitions=new List<Button>(), sounds=new List<Button>();
        readonly List<Line> ticks=new List<Line>();
        readonly List<Rectangle> bars=new List<Rectangle>();
        readonly double[] heights=new double[24];
        int page,slot,cursor,sound;
        int mainPeriod=12;
        bool mic, changing, spotify;
        SpotifySession session;
        Endpoint source;
        Audio audio;
        double bass,mid,high,volume,drift;
        List<Color> Timeline { get { return scenes[slot]; } }
        string StudioFile {get { return Path.Combine(Path.GetDirectoryName(settings),"studio-v2.txt"); } }
        static Color Mix(Color a, Color b, double t)
        {
            t=Math.Max(0,Math.Min(1,t));
            return Color.FromRgb((byte)Math.Round(a.R+(b.R-a.R)*t),(byte)Math.Round(a.G+(b.G-a.G)*t),(byte)Math.Round(a.B+(b.B-a.B)*t));
        }
        static Color TrackColor(IList<Color> colors,double t,int blend)
        {
            double x=(t-Math.Floor(t))*colors.Count;
            int i=(int)x % colors.Count;
            double local=x-Math.Floor(x);
            if(blend==0) local=local*local*(3-2*local);
            if(blend==2) local=0;
            if(blend==3) local=(1-Math.Cos(local*Math.PI))/2;
            return Mix(colors[i],colors[(i+1)%colors.Count],local);
        }
        double Duration {get {return mode==Custom ? lengths[slot]:mainPeriod;}}
        Color Frame(int id,double t)
        {
            t-=Math.Floor(t);
            double a=t*2*Math.PI, w=(1-Math.Cos(a))/2;
            switch(id)
            {
                case 4:return Colors.Hsv(318+85*w,0.94-0.25*w,0.5+0.5*w);
                case 5:return Colors.Hsv(196+21*Math.Cos(a)+8*Math.Sin(3*a),0.91,0.66+0.24*Math.Sin(2*a)+0.09*Math.Cos(5*a));
                case 6:return Colors.Hsv(185+143*(0.5+0.5*Math.Tanh(2.4*Math.Sin(a))),0.97,0.85+0.15*Math.Cos(4*a));
                case 7:return Colors.Hsv(21+7*Math.Sin(a*5)+5*Math.Cos(a*11),0.96,0.74+0.14*Math.Sin(a*3)+0.07*Math.Cos(a*13)+0.04*Math.Sin(a*19));
                case 8:return Colors.Hsv(325+28*w,0.18+0.59*w,1);
                case 9:return Colors.Hsv(145+109*w,0.8+0.18*Math.Sin(a*3),0.55+0.45*w);
                case 10:return Mix(System.Windows.Media.Colors.Black,selected,0.16+0.84*Math.Pow(0.5+0.5*Math.Cos(2*a),5));
                case 11:return Colors.Hsv(65+105*w,0.96,0.85+0.15*Math.Sin(3*a));
                case 12:return TrackColor(nostalgia,t,3);
                case 13:return Colors.Hsv(340+24*w,0.99,0.25+0.75*w);
                case 14:return Colors.Hsv(265+60*Math.Sin(a)+5*Math.Cos(13*a),0.67,0.83+0.09*Math.Cos(4*a));
                case 15:return Colors.Hsv(10+39*w,0.89-0.58*w,0.12+0.88*w);
                case Custom:return TrackColor(Timeline,t,blends[slot]);
                case Music:return MusicColor();
                default:return Colors.Effect(id,selected,t);
            }
        }
        static void Highlight(Button b,bool active)
        {
            b.Background=Paint(active ? "3F3159":"292931");
            b.BorderBrush=active ? Paint("BA93FF"):Brushes.Transparent;
        }
        static void Mark(List<Button> list,int current)
        {
            for(int i=0;i<list.Count;i++) Highlight(list[i],i==current);
        }
        void Group(string name,string[] names,List<Button> list,Action<int> click)
        {
            for(int i=0;i<names.Length;i++)
            {
                int id=i;
                var b=new Button{Content=names[id],Padding=new Thickness(0),Margin=new Thickness(3,2,3,2),FontSize=13};
                b.Click+=(s,e)=>click(id);
                list.Add(b); Ui<System.Windows.Controls.Panel>(name).Children.Add(b);
            }
        }
        void InitStudio()
        {
            mainPeriod=(int)Period.Value;
            ReadStudio();
            tabs.AddRange(new[]{Btn("EffectsTab"),Btn("StudioTab"),Btn("SoundTab")});
            for(int i=0;i<tabs.Count;i++){int id=i; tabs[i].Click+=(s,e)=>Tab(id);}
            Group("Slots",new[]{"Сцена 1","Сцена 2","Сцена 3"},slots,id=>{
                slot=id;cursor=0; SetSpeed(); Rebuild();if(mode==Custom) cycle.Restart();
            });
            Group("Transitions",new[]{"Плавно","Линейно","Ступени"},transitions,id=>{blends[slot]=id; Rebuild();});
            Btn("Add").Click+=(s,e)=>{if(Timeline.Count<10){Timeline.Insert(++cursor,selected); Rebuild();}};
            Btn("Remove").Click+=(s,e)=>{if(Timeline.Count>2){Timeline.RemoveAt(cursor);cursor=Math.Min(cursor,Timeline.Count-1);Rebuild();}};
            Btn("Replace").Click+=(s,e)=>{Timeline[cursor]=selected;Rebuild();};
            Btn("Earlier").Click+=(s,e)=>MoveFrame(-1);
            Btn("Later").Click+=(s,e)=>MoveFrame(1);
            Btn("Play").Click+=(s,e)=>SetMode(mode==Custom ? 0 : Custom);
            Group("Visuals",soundNames,sounds,id=>{sound=id;Mark(sounds,id);});
            Mark(sounds,sound);
            Btn("Desktop").Click+=(s,e)=>Source(false);
            Btn("Spotify").Click+=(s,e)=>Source(false,true);
            Btn("Mic").Click+=(s,e)=>Source(true);
            Btn("Device").Click+=(s,e)=>SelectDevice();
            Btn("Listen").Click+=(s,e)=>Listen();
            Ui<Slider>("Gain").ValueChanged+=(s,e)=>GainLabel();
            GainLabel();
            for(int i=0;i<24;i++)
            {
                var bar=new Rectangle{Fill=new SolidColorBrush(Colors.Hsv(176+i*6,0.68,1)),Height=2,RadiusX=3,RadiusY=3,Margin=new Thickness(2,0,2,0),VerticalAlignment=VerticalAlignment.Bottom};
                bars.Add(bar); Ui<System.Windows.Controls.Panel>("Meter").Children.Add(bar);
            }
            string[] tips={"Красный — бас, зелёный — середина, синий — верх","Яркость выбранного цвета следует за басом","Яркость следует за громкостью","Средние частоты управляют оттенком","Громкость меняет скорость перелива","Цвета выбранной сцены в такт звуку"};
            for(int i=0;i<sounds.Count;i++)sounds[i].ToolTip=tips[i];
            Source(false); Tab(0); Rebuild();
        }
        void Tab(int id)
        {
            if(page==2 && id!=2 && mode==Music) SetMode(0);
            page=id;Mark(tabs,id);
            string[] panes={"EffectsPane","StudioPane","SoundPane"};
            for(int i=0;i<3;i++) Ui<StackPanel>(panes[i]).Visibility=i==id ? Visibility.Visible : Visibility.Collapsed;
            Ui<Grid>("Speed").Visibility=id==2 ? Visibility.Collapsed : Visibility.Visible;
            Label("Privacy").Visibility=id==2 ? Visibility.Visible : Visibility.Collapsed;
            SetSpeed();
            if(id==1) Note("Три сцены сохраняются автоматически. Выбери кадр и цвет слева.");
            else if(id==2) Note("Выбери источник звука и нажми «Синхронизировать». Для остановки нажми ещё раз.");
            else Note(online ? "Выбери эффект или цвет." : "Сейчас доступен предпросмотр. Для управления подключи ленту.");
        }
        void SetSpeed()
        {
            changing=true;
            Period.Value=page==1 ? lengths[slot]:mainPeriod;
            changing=false; RefreshLabels();
        }
        void SpeedChanged()
        {
            if(changing) return;
            if(page==1) { lengths[slot]=(int)Period.Value; SaveStudio(); } else mainPeriod=(int)Period.Value;
            RefreshLabels();cycle.Restart();
        }
        void MoveFrame(int delta)
        {
            int dest=cursor+delta;
            if(dest<0 || dest>=Timeline.Count) return;
            Color tmp=Timeline[dest];Timeline[dest]=Timeline[cursor];Timeline[cursor]=tmp;cursor=dest;Rebuild();
        }
        void Rebuild()
        {
            Mark(slots,slot);Mark(transitions,blends[slot]);
            var grid=Ui<System.Windows.Controls.Panel>("Frames");grid.Children.Clear();
            for(int i=0;i<Timeline.Count;i++)
            {
                int id=i;
                var b=new Button{Background=new SolidColorBrush(Timeline[id]),Margin=new Thickness(3),Padding=new Thickness(0),ToolTip="#"+Code(Timeline[id])};
                if(id==cursor)
                {
                    b.BorderBrush=Brushes.White;
                    b.Content=new Ellipse{Width=10,Height=10,Stroke=Brushes.Black,StrokeThickness=1.5,Fill=Brushes.White};
                }
                b.Click+=(s,e)=>{cursor=id;Rebuild();};
                grid.Children.Add(b);
            }
            Label("Count").Text=(cursor+1)+" / "+Timeline.Count+"    #"+Code(Timeline[cursor]);
            Btn("Earlier").IsEnabled=cursor>0;Btn("Later").IsEnabled=cursor<Timeline.Count-1;
            Btn("Add").IsEnabled=Timeline.Count<10;Btn("Remove").IsEnabled=Timeline.Count>2;
            Ramp("Sequence",Custom);
            if(mode==Custom) Ramp("Ramp",Custom);
            SaveStudio();
        }
        void Ramp(string target,int id)
        {
            var brush=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
            if(id==Custom && blends[slot]==2)
            {
                for(int i=0;i<Timeline.Count;i++)
                {
                    brush.GradientStops.Add(new GradientStop(Timeline[i],(double)i/Timeline.Count));
                    brush.GradientStops.Add(new GradientStop(Timeline[i],(double)(i+1)/Timeline.Count));
                }
            }
            else for(int i=0;i<=64;i++) brush.GradientStops.Add(new GradientStop(Frame(id,i/64.0),i/64.0));
            brush.Freeze(); Ui<Border>(target).Background=brush;
        }
        void VisualState()
        {
            Btn("Play").Content=mode==Custom ? "■   Остановить" : "▶   Запустить";
            Btn("Listen").Content=mode==Music ? "■   Остановить" : "▶   Синхронизировать";
            Btn("Listen").Background=Paint(mode==Music ? "FF9CB4":"C7A7FF");
            Label("Running").Text=mode<Custom ? effects[mode] : mode==Custom ? "Моя анимация" : "Звук";
            Ui<Border>("Needle").Visibility=mode>0 ? Visibility.Visible : Visibility.Hidden;
            Ui<Border>("Position").Visibility=mode==Custom ? Visibility.Visible : Visibility.Hidden;
            if(mode!=Music) Ramp("Ramp",mode);
        }
        void SaveStudio()
        {
            if(test)return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settings));
                var lines=new List<string>{sound+" "+(int)Ui<Slider>("Gain").Value};
                for(int i=0;i<3;i++) lines.Add(lengths[i]+" "+blends[i]+" "+string.Join(" ",scenes[i].Select(Code)));
                File.WriteAllLines(StudioFile,lines);
            }
            catch(Exception ex){Log(ex.Message);Note("Не удалось сохранить анимации.");}
        }
        void ReadStudio()
        {
            if(test || !File.Exists(StudioFile)) return;
            try
            {
                string[] rows=File.ReadAllLines(StudioFile);
                if(rows.Length!=4)return;
                string[] settingsRow=rows[0].Split(' ');
                sound=Math.Max(0,Math.Min(5,int.Parse(settingsRow[0])));
                Ui<Slider>("Gain").Value=Math.Max(0,Math.Min(100,int.Parse(settingsRow[1])));
                for(int i=0;i<3;i++)
                {
                    string[] row=rows[i+1].Split(' ');
                    if(row.Length<4 || row.Length>12 || !row.Skip(2).All(Valid)) continue;
                    lengths[i]=Math.Max(4,Math.Min(60,int.Parse(row[0])));
                    blends[i]=Math.Max(0,Math.Min(2,int.Parse(row[1])));
                    scenes[i]=row.Skip(2).Select(Parse).ToList();
                }
            }
            catch(Exception e){Log(e.Message);}
        }
        void GainLabel(){Label("GainText").Text=((int)Ui<Slider>("Gain").Value)+" %";}
        void Source(bool useMic,bool useSpotify=false)
        {
            if(audio!=null) SetMode(0);
            mic=useMic; spotify=useSpotify;source=null;
            Highlight(Btn("Spotify"),spotify);
            Label("Privacy").Text=spotify ? "Spotify Desktop  ·  выбери его выход Windows" : "Локальный анализ звука без записи в файл";
            Highlight(Btn("Desktop"),!mic && !spotify); Highlight(Btn("Mic"),mic);
            Label("DeviceName").Text="⌄   "+(mic ? "Вход Windows по умолчанию":"Выход Windows по умолчанию");
        }
        void SelectDevice()
        {
            if(audio!=null) SetMode(0);
            Label("Heading").Text=mic ? "Вход микрофона":"Устройство воспроизведения";
            var items=Ui<StackPanel>("Devices"); items.Children.Clear();
            var options=new List<Endpoint>{new Endpoint{Name="По умолчанию"}};
            try {options.AddRange(Audio.Devices(mic));}catch(Exception e){Log(Error(e));}
            foreach(var ep in options)
            {
                var pick=ep;
                var b=new Button{Content=new TextBlock{Text=ep.Name,TextWrapping=TextWrapping.Wrap},Margin=new Thickness(0,3,0,3)};
                b.Click+=(s,e)=>{source=pick;Label("DeviceName").Text="⌄   "+pick.Name;HideOverlay();};
                items.Children.Add(b);
            }
            Ui<TextBox>("Details").Text="После выбора устройства запусти синхронизацию.";
            Btn("Copy").Visibility=Visibility.Collapsed;
            Ui<Grid>("Overlay").Visibility=Visibility.Visible;
        }
        void Listen()
        {
            if(audio!=null){SetMode(0);Note("Синхронизация выключена.");return;}
            if(online && power==false){Note("Сначала включи ленту.");return;}
            audio=new Audio(mic,source==null ? null : source.Id);
            if(spotify) session=new SpotifySession();
            SetMode(Music);Note(spotify ? "Spotify Desktop задаёт трек и паузу. Анализируется весь выбранный аудиовыход." : (mic ? "Включён микрофон." : "Выбран звук Windows.")+" При выходе из вкладки анализ остановится.");
        }
        void StopListening()
        {
            if(audio==null)return;
            audio.Dispose(); audio=null;session=null;
            Label("Privacy").Text=spotify ? "Spotify Desktop  ·  выбери его выход Windows" : "Локальный анализ звука без записи в файл";
            bass=mid=high=volume=drift=0;
            for(int i=0;i<bars.Count;i++){heights[i]=0;bars[i].Height=2;}
            Ring(false);
            Label("AudioStatus").Text="Синхронизация выключена";
        }
        static double Smooth(double previous,double incoming)
        {
            return Math.Max(previous*0.64,Math.Min(1,incoming));
        }
        void AnalyzeSound(Signal signal)
        {
            double gain=5*Math.Pow(10,(Ui<Slider>("Gain").Value-50)/45);
            double floor=mic ? 0.003 : 0.0002;
            if(signal==null || Stopwatch.GetTimestamp()-signal.Time>Stopwatch.Frequency/5 || signal.Rms<floor) signal=new Signal();
            bass=Smooth(bass,signal.Bass*gain*1.65);
            mid=Smooth(mid,signal.Mid*gain*1.8);
            high=Smooth(high,signal.High*gain*3.2);
            volume=Smooth(volume,signal.Rms*gain);
            drift=(drift+volume*0.018+bass*0.04)%1;
            for(int i=0;i<bars.Count;i++)
            {
                heights[i]=Smooth(heights[i],Math.Sqrt(signal.Bands[i]*gain*1.6));
                bars[i].Height=2+39*heights[i];
            }
            Ring(true);
        }
        void Ring(bool active)
        {
            for(int i=0;i<ticks.Count;i++)
            {
                int index=Math.Abs(i-36)*23/36;
                double radius=active ? 149+heights[index]*12 : (i%6==0 ? 154:150);
                var line=ticks[i];
                line.X2=155+radius*Math.Cos(i*Math.PI/36);
                line.Y2=155+radius*Math.Sin(i*Math.PI/36);
                line.Stroke=active ? bars[index].Fill : Paint(i%6==0 ? "BAB8D0":"59596B");
                line.StrokeThickness=active ? 2.4:1;
            }
        }
        Color MusicColor()
        {
            if(session!=null && !session.Playing) return Mix(System.Windows.Media.Colors.Black,selected,0.08);
            double energy=Math.Min(1,0.25*bass+0.55*volume+0.2*high);
            Color dark=System.Windows.Media.Colors.Black;
            switch(sound)
            {
                case 1:return Mix(dark,selected,0.06+0.94*bass);
                case 2:return Mix(dark,selected,0.05+0.95*volume);
                case 3:return Colors.Hsv(184+130*mid,0.75,0.06+0.94*mid);
                case 4:return Colors.Hsv((session==null ? 270 : session.Hue)+360*drift,0.95,0.09+0.91*energy);
                case 5:return Mix(dark,TrackColor(Timeline,drift,blends[slot]),0.12+0.88*volume);
                default:return Color.FromRgb((byte)(10+245*bass),(byte)(3+252*mid),(byte)(16+239*high));
            }
        }
        Color RenderFrame()
        {
            if(audio!=null)
            {
                if(audio.Error!=null)
                {
                    Log(audio.Error);SetMode(0);
                    Note(mic ? "Проверь доступ к микрофону в Windows. Подробности в диагностике." : "Ошибка аудио. Выбери другой выход или открой диагностику.");
                }
                else
                {
                    var peak=audio.Peak();
                    if(session!=null)
                    {
                        session.Refresh();
                        if(!session.Playing) peak=null;
                        if(session.Changed){drift=0;session.Changed=false;}
                        Label("Privacy").Text=session.Title;
                        Label("Privacy").ToolTip=session.Title;
                    }
                    AnalyzeSound(peak);
                    Label("AudioStatus").Text=session!=null && !session.Playing ? "Ожидание Spotify" : !audio.Ready ? "Запуск…" : (mic ? "Микрофон" : "Windows")+(volume<0.01 ? "   ·   тишина" : "   ·   "+(int)Math.Round(100*volume)+" %");
                }
            }
            double t=cycle.Elapsed.TotalSeconds/Duration%1;
            if(mode==Custom) Ui<Border>("Position").Margin=new Thickness(t*379,0,0,0);
            if(mode>0 && page==0) Ui<Border>("Needle").Margin=new Thickness(t*379,2,0,2);
            return Frame(mode,t);
        }
        void TestStudio()
        {
            foreach(int rate in new[]{44100,48000,96000})
            {
                foreach(int freq in new[]{94,900,6000})
                {
                    var a=new Analyzer(rate);
                    for(int i=0;i<4096;i++)a.Push(0.5*Math.Sin(2*Math.PI*i*freq/rate));
                    var s=a.Last;
                    Assert(Math.Abs(s.Rms-0.354)<0.025);
                    Assert((freq==94 ? s.Bass : freq==900 ? s.Mid:s.High)>0.32);
                    AnalyzeSound(s);
                    for(sound=0;sound<6;sound++) MusicColor();
                }
            }
            sound=0;
            for(int i=0;i<=Custom;i++) Assert(Frame(i,0)==Frame(i,1));
            Tab(1);SetMode(Custom);
            var first=Timeline[0];MoveFrame(1);Assert(Timeline[1]==first);MoveFrame(-1);
            Assert(TrackColor(Timeline,0.1,2)==first);
            Assert(TrackColor(Timeline,1.0/Timeline.Count,1)==Timeline[1]);
            RenderFrame(); Snapshot("Studio-custom.png");
            Tab(2);SetMode(Music);
            var demo=new Signal{Bass=0.12,Mid=0.08,High=0.02,Rms=0.15};
            for(int i=0;i<24;i++)demo.Bands[i]=0.004+0.09*Math.Pow(Math.Sin(0.44*i+0.6),2);
            AnalyzeSound(demo);Preview(MusicColor());
            Label("AudioStatus").Text="Тестовый сигнал";Snapshot("Studio-audio.png");
            Ring(false); Tab(0);SetMode(12); RenderFrame();
        }
    }
}