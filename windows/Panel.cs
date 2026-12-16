using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace Luma
{
    internal sealed partial class Panel
    {
        readonly Window window;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(100) };
        readonly Stopwatch cycle = new Stopwatch();
        readonly List<string> log = new List<string>();
        readonly List<Button> modes = new List<Button>(), swatches = new List<Button>();
        readonly string[] palette = { "FF285D","FF7837","FFD49F","F8FBFF","28F7AA","23CFFF","6438FF","DE37FF" };
        readonly string settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LumaBledom","colors.txt");
        Color selected;
        int mode;
        bool colorDirty, levelDirty, writing, online, closed;
        bool? power, pendingPower;
        BluetoothLink link;
        readonly bool test;
        T Ui<T>(string name) where T : FrameworkElement { return (T)window.FindName(name); }
        Button Btn(string id) { return Ui<Button>(id); }
        TextBlock Label(string id) { return Ui<TextBlock>(id); }
        Slider Level { get { return Ui<Slider>("Level"); } }
        Slider Period { get { return Ui<Slider>("Period"); } }
        TextBox Hex { get { return Ui<TextBox>("Hex"); } }
        static Brush Paint(string hex) { return new SolidColorBrush(Parse(hex)); }
        static Color Parse(string text) { return (Color)ColorConverter.ConvertFromString("#"+text); }
        static string Code(Color c) { return c.ToString().Substring(3); }
        static bool Valid(string text)
        {
            uint value;
            return text.Length == 6 && uint.TryParse(text,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out value);
        }
        void Log(string message)
        {
            if (log.Count >= 28) log.RemoveAt(0);
            log.Add(DateTime.Now.ToString("HH:mm:ss") + "   " + message);
        }
        void Note(string text) { Label("Note").Text=text; }
        void State(string text, string color)
        {
            Label("State").Text=text;
            Ui<Ellipse>("Dot").Fill=Paint(color);
        }
        void LoadSettings()
        {
            selected=Parse("9D4AFF");
            if (test || !File.Exists(settings)) return;
            try
            {
                var lines=File.ReadAllLines(settings);
                if (lines.Length!=11 || !lines.Take(9).All(Valid)) return;
                int level=int.Parse(lines[9]), period=int.Parse(lines[10]);
                if (level<1 || level>100 || period<4 || period>60) return;
                Array.Copy(lines,palette,8);
                selected=Parse(lines[8]); Level.Value=level; Period.Value=period;
            }
            catch (Exception ex) { Log(ex.Message); }
        }
        void SaveSettings()
        {
            if (test) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settings));
                File.WriteAllLines(settings,palette.Concat(new[] { Code(selected),((int)Level.Value).ToString(),mainPeriod.ToString() }));
            }
            catch (Exception ex) { Log(ex.Message); Note(Language.Get("Не удалось сохранить палитру на диске.")); }
        }

        Panel(bool testing)
        {
            test=testing;
            using (Stream stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Panel.xaml"))
                window=(Window)XamlReader.Parse(Language.Xaml(new StreamReader(stream).ReadToEnd()));
            double scale=Math.Min(1,Math.Min(SystemParameters.WorkArea.Width/1024,SystemParameters.WorkArea.Height/762));
            window.Width=1024*scale; window.Height=762*scale;
            LoadSettings();
            Ui<Grid>("Header").MouseLeftButtonDown+=(s,e)=>{ if(e.LeftButton==MouseButtonState.Pressed) window.DragMove(); };
            Btn("Exit").Click+=(s,e)=>window.Close();
            Btn("Minimize").Click+=(s,e)=>Minimize();
            Btn("Connect").Click+=async (s,e)=>{
                if(lookingBack){CancelRetry();return;}
                if (online) {CancelRetry();Disconnect(Language.Get("Соединение закрыто. Теперь можно подключить телефон."));}
                else await Search();
            };
            Btn("Info").Click+=(s,e)=>ShowInfo();
            Btn("Dismiss").Click+=(s,e)=>HideOverlay();
            Btn("Copy").Click+=(s,e)=>{
                try { Clipboard.SetText(Ui<TextBox>("Details").Text); Btn("Copy").Content=Language.Get("Скопировано"); }
                catch { Btn("Copy").Content=Language.Get("Повторить"); }
            };
            window.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape) { HideOverlay(); Hex.Text="#"+Code(selected); Keyboard.ClearFocus(); }
            };
            window.Closed+=(s,e)=>{ closed=true; timer.Stop(); CloseDesktop(); StopListening(); SaveStudio(); SaveSettings(); if(link!=null) link.Dispose(); };
            Btn("On").Click+=(s,e)=>SetPower(true);
            Btn("Off").Click+=(s,e)=>SetPower(false);
            Btn("Apply").Click+=(s,e)=>Apply();
            Hex.KeyDown+=(s,e)=>{ if(e.Key==Key.Enter){Apply();e.Handled=true;} };
            Level.ValueChanged+=(s,e)=>{ RefreshLabels(); Preview(selected); if (online) levelDirty=true; };
            Period.ValueChanged+=(s,e)=>SpeedChanged();
            InitLive();BuildDial();
            BuildButtons(); InitStudio();
            UpdatePower();
            Choose(selected);
            RefreshLabels();
            Note(Language.Get("Выбери «Найти ленту». До подключения доступен предпросмотр."));
            timer.Tick+=async (s,e)=>{await Tick(); await Background();};
            InitDesktop();
            if(!test)timer.Start();
        }

        void RefreshLabels()
        {
            Label("LevelText").Text=((int)Level.Value)+" %";
            Label("Seconds").Text=((int)Period.Value)+Language.Get(" с");
            Period.IsEnabled=page==1 || (mode>0 && mode<Custom);
            Period.Opacity=Period.IsEnabled ? 1 : 0.4;
        }
        void BuildDial()
        {
            var dial=Ui<Canvas>("Dial");
            Ui<Image>("Spectrum").Source=Colors.Wheel(640);
            for(int i=0;i<72;i++)
            {
                double angle=i*Math.PI/36;
                double x=Math.Cos(angle), y=Math.Sin(angle);
                double r=i%6==0 ? 154 : 150;
                var tick=new Line{X1=155+147*x,Y1=155+147*y,X2=155+r*x,Y2=155+r*y,
                    Stroke=Paint(i%6==0 ? "BAB8D0" : "59596B"),StrokeThickness=1,IsHitTestVisible=false};
                ticks.Add(tick);dial.Children.Add(tick);
            }
            dial.MouseLeftButtonDown+=(s,e)=>{ dial.CaptureMouse(); Pick(e.GetPosition(dial)); };
            dial.MouseMove+=(s,e)=>{ if(dial.IsMouseCaptured) Pick(e.GetPosition(dial)); };
            dial.MouseLeftButtonUp+=(s,e)=>dial.ReleaseMouseCapture();
        }
        void Pick(Point p)
        {
            double x=p.X-155, y=p.Y-155;
            Choose(Colors.Hsv(Math.Atan2(y,x)*180/Math.PI-60,Math.Min(1,Math.Sqrt(x*x+y*y)/141),1));
        }
        void BuildButtons()
        {
            for(int i=0;i<palette.Length;i++)
            {
                int id=i;
                var b=new Button { Width=38, Height=38, Padding=new Thickness(0), Background=Paint(palette[id]), ToolTip="#"+palette[id] };
                b.Click+=(s,e)=>Choose(Parse(palette[id]));
                b.MouseRightButtonUp+=(s,e)=>{
                    palette[id]=Code(selected); b.Background=Paint(palette[id]); b.ToolTip="#"+palette[id]; SaveSettings();
                    Note(Language.Get("Цвет #")+palette[id]+Language.Get(" сохранён в палитре.")); e.Handled=true;
                };
                Ui<System.Windows.Controls.Panel>("Swatches").Children.Add(b);
                swatches.Add(b);
            }
            string[] names=effects;
            for(int i=0;i<names.Length;i++)
            {
                int id=i;
                var contents=new StackPanel();
                var icon=new Border{Height=8,Width=64,CornerRadius=new CornerRadius(5),HorizontalAlignment=HorizontalAlignment.Center};
                var bg=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
                for(int j=0;j<=24;j++) bg.GradientStops.Add(new GradientStop(Frame(id,j/24.0),j/24.0));
                icon.Background=bg;
                var holder=new Grid { Height=14 };
                holder.Children.Add(icon);
                contents.Children.Add(holder);
                contents.Children.Add(new TextBlock{Text=names[id],HorizontalAlignment=HorizontalAlignment.Center,FontSize=12,Margin=new Thickness(0,1,0,0)});
                var b=new Button { Padding=new Thickness(0), Content=contents, Margin=new Thickness(4,3,4,3) };
                b.Click+=(s,e)=>SetMode(id);
                Ui<System.Windows.Controls.Panel>("Modes").Children.Add(b); modes.Add(b);
            }
        }
        void SetMode(int value)
        {
            if(value!=Music) StopListening();
            generation++;offset=0;
            mode=value;
            cycle.Restart();
            for(int i=0;i<modes.Count;i++)
            {
                modes[i].Background=Paint(mode==i ? "3F3159":"202339");
                modes[i].BorderBrush=mode==i ? Paint("BA93FF"):Brushes.Transparent;
            }
            RefreshLabels();
            VisualState();
            if(mode==0) Preview(selected);
            if(online)
            {
                colorDirty=true;
                if(power==false) Note(Language.Get("Лента выключена. Нажми «Вкл», чтобы применить цвет."));
                else if(mode!=0) Note(Language.Get("Эффект работает, пока Luma открыта. «Цвет» остановит эффект."));
                else Note(Language.Get("Управление цветом активно."));
            }
        }
        void Preview(Color c)
        {
            var brush=new SolidColorBrush(c);
            Ui<Border>("Chip").Background=brush;
            Ui<Ellipse>("Aura").Fill=brush;
            Ui<Border>("Chip").Opacity=Math.Max(0.08,Level.Value/100);
        }
        void Choose(Color color)
        {
            selected=color;
            Hex.Text="#"+Code(color);
            Label("Rgb").Text=string.Format("RGB   {0}  {1}  {2}",color.R,color.G,color.B);
            double hue,sat;
            Colors.Position(color,out hue,out sat);
            double angle=(hue+60)*Math.PI/180;
            var marker=Ui<Ellipse>("Marker");
            Canvas.SetLeft(marker,143.5+141*sat*Math.Cos(angle));
            Canvas.SetTop(marker,143.5+141*sat*Math.Sin(angle));
            marker.Fill=new SolidColorBrush(color);
            if(page==1 || (page==2 && mode==Music) || (page==3 && mode==DisplayMode))
            {
                if(mode==0) Preview(selected);
                if(page==1) Note(Language.Get("Новый цвет #")+Code(selected)+Language.Get(". Нажми «Заменить» или «+ Цвет»."));
                return;
            }
            SetMode(0);
        }
        void Apply()
        {
            string code=Hex.Text.Trim();
            if(code.StartsWith("#")) code=code.Substring(1);
            if(!Valid(code)) { Note(Language.Get("Нужны 6 цифр HEX, например #AA22FF.")); return; }
            Choose(Parse(code));
            Keyboard.ClearFocus();
            if(!online && page==0) Note(Language.Get("Цвет выбран. Подключи ленту и нажми «Задать» ещё раз."));
        }
        void UpdatePower()
        {
            Btn("On").IsEnabled=Btn("Off").IsEnabled=online;
            Btn("On").Background=Paint(power==true ? "4D3971":"202339");
            Btn("Off").Background=Paint(power==false ? "4D3971":"202339");
            Btn("On").BorderBrush=power==true ? Paint("BB97FF"):Brushes.Transparent;
            Btn("Off").BorderBrush=power==false ? Paint("BB97FF"):Brushes.Transparent;
        }
        void SetPower(bool on)
        {
            if(!online) return;
            if(!on && (mode==Music || mode==DisplayMode)) SetMode(0);
            pendingPower=power=on;
            levelDirty=colorDirty=on;
            UpdatePower();
            Note(on ? Language.Get("Включаю ленту с выбранным цветом и яркостью.") : Language.Get("Отправляю команду выключения."));
        }

        // One write at a time. Fast mouse movements replace stale frames.
        async Task Tick()
        {
            Color frame=RenderFrame();
            if(mode!=0) Preview(frame);
            if(!online || writing) return;
            byte[] data;
            string powerNote=null;
            if(pendingPower.HasValue)
            {
                data=Protocol.Power(pendingPower.Value);
                powerNote=pendingPower.Value ? Language.Get("Команда включения отправлена.") : Language.Get("Команда выключения отправлена.");
                pendingPower=null;
            }
            else if(power==false) return;
            else if(levelDirty) { data=Protocol.Level((int)Level.Value); levelDirty=false; }
            else if(colorDirty || mode!=0) { data=Protocol.Color(frame.R,frame.G,frame.B); colorDirty=false; }
            else return;
            if (test) { Log(BitConverter.ToString(data)); return; }
            var current=link;
            writing=true;
            try
            {
                await current.Write(data);
                if(current==link && powerNote!=null && pendingPower==null) Note(powerNote);
            }
            catch(Exception ex)
            {
                if(current==link) { Log(Error(ex)); Disconnect(Language.Get("Ошибка отправки. Повтори поиск или открой диагностику.")); }
            }
            finally { writing=false; }
        }
        static string Error(Exception ex)
        {
            return ex.Message+" [0x"+ex.HResult.ToString("X8")+"]";
        }
        void Disconnect(string message)
        {
            if(online && autoRetry && !manual && lastAddress!=0)retryCount=1;
            var previous=link;
            link=null; online=false; pendingPower=power=null; colorDirty=levelDirty=false;
            if(previous!=null) previous.Dispose();
            State(Language.Get("Не подключено"),"89899A"); Btn("Connect").Content=Language.Get("Найти ленту");
            Btn("Connect").IsEnabled=true;
            UpdatePower(); SetMode(0);
            Log(message); Note(message);
            if(retryCount>0 && !manual)ScheduleRetry();
        }
        async Task Search()
        {
            manual=false;retryCount=0;
            Btn("Connect").IsEnabled=false;
            State(Language.Get("Поиск…"),"FFCE82");
            Note(Language.Get("Ищу ELK-BLEDOM. На время подключения отключи Bluetooth на телефоне."));
            Log(Language.Get("Начат поиск BLE."));
            try
            {
                var strips=await BluetoothLink.Scan(5200);
                if(closed) return;
                foreach(var item in strips) Log(Language.Get("Найдена ")+item);
                if(strips.Length==0) Disconnect(Language.Get("Лента не найдена. Проверь питание и отключи Bluetooth на телефоне."));
                else if(strips.Length==1) await ConnectTo(strips[0]);
                else
                {
                    Disconnect(Language.Get("Найдено несколько лент. Выбери свою."));
                    Label("Heading").Text=Language.Get("Выбери ленту");
                    Ui<StackPanel>("Devices").Children.Clear();
                    foreach(var item in strips)
                    {
                        Strip strip=item;
                        var b=new Button{Content=strip.ToString(),Margin=new Thickness(0,4,0,4)};
                        b.Click+=async (s,e)=>{ HideOverlay(); await ConnectTo(strip); };
                        Ui<StackPanel>("Devices").Children.Add(b);
                    }
                    Ui<TextBox>("Details").Text=Language.Get("Показаны последние 4 символа адреса и уровень сигнала.");
                    Btn("Copy").Visibility=Visibility.Collapsed;
                    Ui<Grid>("Overlay").Visibility=Visibility.Visible;
                }
            }
            catch(Exception ex) { Log(Error(ex)); Disconnect(ex.Message); }
        }
        async Task ConnectTo(Strip strip)
        {
            manual=false;
            Btn("Connect").IsEnabled=false;
            State(Language.Get("Подключение…"),"FFCE82");
            Note(Language.Get("Найдена ")+strip+Language.Get(". Проверяю канал управления…"));
            var current=new BluetoothLink();
            link=current;
            current.Lost+=()=>window.Dispatcher.BeginInvoke(new Action(()=>{
                if(!closed && link==current && online) Disconnect(Language.Get("Лента отключилась. Повтори поиск."));
            }));
            try
            {
                await current.Open(strip);
                if(closed || link!=current) return;
                Log(Language.Get("Канал открыт: ")+current.Profile);
                lastAddress=strip.Address;retryCount=0;lookingBack=false;SaveOptions();
                SetMode(0); online=true; UpdatePower();
                State(Language.Get("Подключено"),"62EAB0");
                Btn("Connect").Content=Language.Get("Отключиться"); Btn("Connect").IsEnabled=true;
                Note(Language.Get("Связь установлена. Выбери цвет или нажми «Вкл» для применения всех настроек."));
            }
            catch(Exception ex)
            {
                Log(Error(ex));
                Disconnect(ex is FileNotFoundException || ex is UnauthorizedAccessException ?
                    Language.Get("Windows не открыла устройство. Запусти Luma из Проводника и повтори поиск.") : ex.Message);
            }
        }
        void ShowInfo()
        {
            Label("Heading").Text=Language.Get("Подключение и диагностика");
            Ui<StackPanel>("Devices").Children.Clear();
            Ui<TextBox>("Details").Text="Luma Studio 4.0   /   ELK-BLEDOM   /   Bluetooth LE\n\n"+
                Language.Get("1. Проверь питание ленты и Bluetooth в Windows.\n2. Отключи Bluetooth на телефоне.\n3. Нажми «Найти ленту». Сопряжение в настройках не требуется.\n\n")+
                Language.Get("Пульт показывает выбранные настройки. Лента не подтверждает фактический цвет. Для возврата к телефону нажми «Отключиться».\n\n")+
                string.Join("\n",log);
            Btn("Copy").Visibility=Visibility.Visible; Btn("Copy").Content=Language.Get("Копировать");
            Ui<Grid>("Overlay").Visibility=Visibility.Visible;
        }
        void HideOverlay() { Ui<Grid>("Overlay").Visibility=Visibility.Collapsed; }

        [STAThread]
        public static int Main(string[] args)
        {
            bool testing=args.Contains("--self-test");
            Language.English=testing ? args.Contains("--en") : Language.Load();
            try
            {
                var app=new Application();
                var p=new Panel(testing);
                if(testing)
                {
                    p.Check("Luma-test.png");
                    return 0;
                }
                return app.Run(p.window);
            }
            catch(Exception e)
            {
                if(testing) File.WriteAllText("Luma-test.error",e.ToString());
                else MessageBox.Show(e.GetBaseException().Message,"Luma");
                return 1;
            }
        }
        static void Assert(bool ok)
        {
            if(!ok) throw new InvalidOperationException("Self-test failed");
        }
        void Check(string output)
        {
            Assert(BitConverter.ToString(Protocol.Color(255,0,170))=="7E-07-05-03-FF-00-AA-10-EF");
            Assert(BitConverter.ToString(Protocol.Power(true))=="7E-04-04-F0-00-01-FF-00-EF");
            Assert(BitConverter.ToString(Protocol.Power(false))=="7E-04-04-00-00-00-FF-00-EF");
            Assert(BitConverter.ToString(Protocol.Level(60))=="7E-04-01-3C-FF-FF-FF-00-EF");
            Assert(Strip.Matches("ELK-BLEDOM   ") && !Strip.Matches("Speaker"));
            Assert(Code(Colors.Hsv(120,1,1))=="00FF00");
            for(int i=0;i<360;i++)
            {
                var c=Colors.Hsv(i,0.85,1);
                double hue,sat;
                Colors.Position(c,out hue,out sat);
                Assert(c==Colors.Hsv(hue,sat,1));
            }
            for(int i=0;i<4;i++) Assert(Colors.Effect(i,selected,0)==Colors.Effect(i,selected,1));
            Hex.Text="FF00AA"; Apply(); Assert(Code(selected)=="FF00AA");
            Hex.Text="xxx"; Apply(); Assert(Code(selected)=="FF00AA");
            Pick(new Point(155,155)); Assert(Code(selected)=="FFFFFF");
            SetMode(2); Assert(Period.IsEnabled);
            ShowInfo(); HideOverlay(); Choose(Parse("9D4AFF"));
            online=true; SetPower(true);
            Tick().GetAwaiter().GetResult(); Assert(log.Last().EndsWith("7E-04-04-F0-00-01-FF-00-EF"));
            Tick().GetAwaiter().GetResult(); Assert(log.Last().EndsWith("7E-04-01-3C-FF-FF-FF-00-EF"));
            Choose(Parse("ABCDEF")); Choose(Parse("123456"));
            Tick().GetAwaiter().GetResult(); Assert(log.Last().EndsWith("7E-07-05-03-12-34-56-10-EF"));
            SetPower(false); Tick().GetAwaiter().GetResult(); int count=log.Count;
            Choose(Parse("9D4AFF")); Tick().GetAwaiter().GetResult(); Assert(count==log.Count);
            Disconnect("Test complete");
            Note(Language.Get("Выбери «Найти ленту». До подключения доступен предпросмотр."));
            TestStudio();
            Snapshot(output);
            File.WriteAllText("self-test.log","PASS | "+(Language.English?"en":"ru")+" | 30 modes, temporal weights, 8 audio maps, 90/120/145 BPM, color sampling, GATT frames, loopback HTTP and PIN, update manifest, WPF");
        }
        void Snapshot(string output)
        {
            var root=(FrameworkElement)window.Content;
            root.Measure(new Size(1024,762)); root.Arrange(new Rect(0,0,1024,762)); root.UpdateLayout();
            var image=new RenderTargetBitmap(1024,762,96,96,PixelFormats.Pbgra32);
            image.Render(root);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using(var file = File.Create(output)) png.Save(file);
        }
    }
}

