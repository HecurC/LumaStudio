using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Diagnostics;
using System.Net;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Forms=System.Windows.Forms;

namespace Luma
{
    internal sealed partial class Panel
    {
        Forms.NotifyIcon tray;
        Remote remote;
        bool autoRetry=true,manual,lookingBack,autoUpdates,toTray=true;
        ulong lastAddress;
        int retryCount;
        DateTime retryAt;
        string OptionsFile {get{return Path.Combine(Path.GetDirectoryName(settings),"desktop4.txt");}}
        static string T(string ru,string en){return Language.English?en:ru;}
        void SaveOptions()
        {
            if(test)return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settings));
                File.WriteAllLines(OptionsFile,new[]{autoRetry.ToString(),autoUpdates.ToString(),toTray.ToString(),lastAddress.ToString()});
            }catch(Exception e){Log(e.Message);}
        }
        void InitDesktop()
        {
            Btn("Lang").Content=Language.English?"RU":"EN";
            Btn("Lang").Click+=(s,e)=>{
                if(MessageBox.Show(T("Перезапустить Luma на английском?","Restart Luma in Russian?"),"Luma",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                try
                {
                    Language.Save(!Language.English);
                    SaveSettings();SaveOptions();SaveStudio();
                    Process.Start(System.Reflection.Assembly.GetExecutingAssembly().Location);
                    window.Close();
                }
                catch(Exception ex){Note(ex.Message);}
            };
            Btn("Wifi").Click+=(s,e)=>Wifi();
            Btn("Prefs").Click+=(s,e)=>Prefs();
            if(test)return;
            try
            {
                if(File.Exists(OptionsFile))
                {
                    var v=File.ReadAllLines(OptionsFile);
                    autoRetry=v[0]=="True";autoUpdates=v[1]=="True";toTray=v[2]=="True";
                    ulong.TryParse(v[3],out lastAddress);
                }
            }catch(Exception e){Log(e.Message);}
            try
            {
                tray=new Forms.NotifyIcon{Text="Luma Studio 4",Icon=System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location)};
                var menu=new Forms.ContextMenuStrip();
                menu.Items.Add(T("Открыть Luma","Open Luma"),null,(s,e)=>Restore());
                menu.Items.Add(T("Включить","Power on"),null,(s,e)=>SetPower(true));
                menu.Items.Add(T("Выключить","Power off"),null,(s,e)=>SetPower(false));
                menu.Items.Add(T("Выход","Quit"),null,(s,e)=>window.Close());
                tray.ContextMenuStrip=menu;
                tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)Restore();};
                tray.Visible=true;
                window.StateChanged+=(s,e)=>{if(toTray && window.WindowState==WindowState.Minimized)window.Hide();};
            }catch(Exception e){Log(e.Message);tray=null;}
            window.Loaded+=(s,e)=>{
                if(autoRetry && lastAddress!=0){retryCount=1;ScheduleRetry();}
                if(autoUpdates)nextUpdate=DateTime.UtcNow.AddSeconds(6);
            };
        }
        void CloseDesktop()
        {
            SaveOptions();StopRemote();
            if(tray!=null){tray.Visible=false;tray.Dispose();}
        }
        void Restore(){window.Show();window.WindowState=WindowState.Normal;window.Activate();}
        void Minimize(){if(toTray && tray!=null)window.Hide();else window.WindowState=WindowState.Minimized;}
        void CancelRetry()
        {
            lookingBack=false;manual=true;retryCount=0;lastAddress=0;
            SaveOptions();
            if(!online){Btn("Connect").Content=Language.Get("Найти ленту");State(Language.Get("Не подключено"),"89899A");Note(T("Повторный поиск отменён.","Reconnect cancelled."));}
        }
        void ScheduleRetry()
        {
            if(!autoRetry || closed || lastAddress==0)return;
            lookingBack=true;
            retryAt=DateTime.UtcNow.AddSeconds(Math.Min(60,Math.Pow(2,Math.Min(6,retryCount))));
            State(T("Переподключение","Reconnecting"),"FFE293");
            Btn("Connect").Content=T("Отменить","Cancel");
        }
        async Task Background()
        {
            if(autoUpdates && DateTime.UtcNow>=nextUpdate && !checking) await Update(true);
            if(!lookingBack || !autoRetry || closed || online || DateTime.UtcNow<retryAt)return;
            retryAt=DateTime.MaxValue;
            try
            {
                var nearby=await BluetoothLink.Scan(3900);
                if(!lookingBack || !autoRetry || closed)return;
                var same=nearby.FirstOrDefault(d=>d.Address==lastAddress);
                if(same!=null)
                {
                    lookingBack=false;retryCount++;
                    await ConnectTo(same);
                    return;
                }
            } catch(Exception e){Log(e.Message);}
            if(lookingBack){retryCount++;ScheduleRetry();}
        }
        StackPanel Dialog(string title,string details)
        {
            var list=Ui<StackPanel>("Devices");list.Children.Clear();
            Label("Heading").Text=title;
            Ui<TextBox>("Details").Text=details;
            Btn("Copy").Visibility=Visibility.Collapsed;
            Ui<Grid>("Overlay").Visibility=Visibility.Visible;
            return list;
        }
        void Item(StackPanel list,string name,Action action)
        {
            var b=new Button{Content=name,Margin=new Thickness(0,0,0,6),Padding=new Thickness(8,7,8,7)};
            b.Click+=(s,e)=>action();list.Children.Add(b);
        }
        string Toggle(bool value){return value?"●  ":"○  ";}
        void Prefs()
        {
            var list=Dialog(T("Настройки","Preferences")+"    /    4.0.0",T(
                "Обновления проверяются при запуске и раз в сутки. После проверки SHA-256 новая версия ждёт перезапуска. Старая копия остаётся на диске.",
                "Automatic updates check at startup and daily. Downloads wait for a restart after SHA-256 verification. The old copy stays on disk."));
            Item(list,Toggle(toTray)+T("Сворачивать в трей","Minimize to tray"),()=>{toTray=!toTray;SaveOptions();Prefs();});
            Item(list,Toggle(autoRetry)+T("Переподключаться к последней ленте","Reconnect to last strip"),()=>{
                autoRetry=!autoRetry;
                if(!autoRetry && lookingBack)CancelRetry();
                if(autoRetry && !online && lastAddress!=0){manual=false;retryCount=1;ScheduleRetry();}
                SaveOptions();Prefs();
            });
            Item(list,Toggle(autoUpdates)+T("Автозагрузка обновлений GitHub","Auto-download GitHub updates"),()=>{
                autoUpdates=!autoUpdates;nextUpdate=DateTime.UtcNow.AddSeconds(2);SaveOptions();Prefs();
            });
            Item(list,T("Проверить обновления","Check for updates"),async ()=>{HideOverlay();await Update(false);});
            if(staged!=null)Item(list,T("Запустить обновление","Restart with update"),ApplyUpdate);
            Item(list,T("Релизы на GitHub","GitHub releases"),()=>{
                try {Process.Start(new ProcessStartInfo(ReleaseRoot){UseShellExecute=true});}catch(Exception e){Note(e.Message);}
            });
        }
        void Wifi()
        {
            string note=T("Только для доверенной домашней сети. Пульт работает по HTTP без шифрования. Разрешай доступ только в частной сети. После отключения PIN меняется.",
                "Use only on trusted home Wi-Fi. HTTP is unencrypted. Allow private networks only. Restarting the remote rotates the PIN.");
            var list=Dialog(T("Пульт по Wi-Fi","Wi-Fi remote"),note);
            if(remote==null)
            {
                try
                {
                    foreach(var address in Remote.Addresses())
                    {
                        var ip=address;
                        Item(list,T("Включить на ","Enable on ")+ip,()=>{
                            try
                            {
                                Remote session=null;
                                session=new Remote(ip,body=>window.Dispatcher.Invoke(()=>closed || remote!=session?null:Handle(body)));
                                remote=session;Btn("Wifi").Content="● Wi-Fi";Wifi();
                            }
                            catch(Exception e){StopRemote();HideOverlay();Note(e.Message);}
                        });
                    }
                    if(list.Children.Count==0)Ui<TextBox>("Details").Text=T("Не найден частный адрес Wi-Fi или Ethernet.","No private Wi-Fi or Ethernet address found.");
                }catch(Exception e){Ui<TextBox>("Details").Text=e.Message;}
                return;
            }
            var image=new Image{Source=Qr.Draw(remote.Url+"#"+remote.Pin),Width=185,Height=185,Margin=new Thickness(0,0,0,9)};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.NearestNeighbor);
            list.Children.Add(image);
            Item(list,T("Отключить пульт","Stop remote"),()=>{StopRemote();HideOverlay();});
            Ui<TextBox>("Details").Text=T("Отсканируй QR или введи адрес и PIN на телефоне.","Scan the QR code or enter this address and PIN on the phone.")+"\n"+remote.Url+"     PIN   "+remote.Pin+"\n\n"+note;
        }
        void StopRemote()
        {
            var old=remote;remote=null;if(old!=null)old.Dispose();Btn("Wifi").Content="Wi-Fi";
        }
        string Handle(string body)
        {
            int number;
            if(body=="on" || body=="off"){if(online)SetPower(body=="on");}
            else if(body.StartsWith("level=") && int.TryParse(body.Substring(6),out number) && number>=1 && number<=100)Level.Value=number;
            else if(body.StartsWith("fx=") && int.TryParse(body.Substring(3),out number) && number>=0 && number<Custom)
            {Tab(0);SetMode(number);}
            else if(body.StartsWith("rgb=") && Valid(body.Substring(4))){Tab(0);Choose(Parse(body.Substring(4)));}
            else if(body!="hello")return null;
            return new JavaScriptSerializer().Serialize(new{online=online,mode=Label("Now").Text,id=mode,level=(int)Level.Value,color="#"+Code(selected),effects=effects});
        }
        void TestFour()
        {
            Assert(Qr.Draw("http://192.168.10.11:50012/#1234567890").PixelWidth==37);
            Assert(Handle("fx=100")==null && Handle("level=101")==null && Handle("fx=-2")==null && Handle("shell")==null);
            Assert(Handle("rgb=ab10ff")!=null && Code(selected)=="AB10FF");
            Assert(Handle("level=57")!=null && Level.Value==57);
            Assert(Handle("fx=12")!=null && mode==12);
            Level.Value=60;Choose(Parse("9D4AFF"));
            Assert(Code(Average(new[]{Parse("FF0000"),Parse("0000FF")},1))=="800080");
            string tag,hash;
            Assert(ReadManifest("4.1.0 studio-4.8 "+new string('a',64),out tag,out hash)>new Version(4,0,0));
            foreach(int tempo in new[]{90,120,145})
            {
                var fft=new Analyzer(48000);
                int hits=0,estimate=0;
                for(int i=0;i<48000*7;i++)
                {
                    double time=(i/48000.0)%(60.0/tempo);
                    fft.Push(Math.Sin(2*Math.PI*92*time)*Math.Exp(-30*time)*0.7);
                    if(fft.Last!=null)
                    {
                        if(fft.Last.Hit)hits++;
                        estimate=fft.Last.Bpm;fft.Last=null;
                    }
                }
                if(Math.Abs(tempo-estimate)>3 || hits<8)throw new Exception("Tempo "+tempo+" detected "+estimate+" hits "+hits);
            }
            Weights[0]=18;Assert(Segment(.46)==0);Weights[0]=6;
            using(var loop=new Remote(IPAddress.Loopback,cmd=>cmd=="hello"?"{\"ok\":true}":null))
            {
                using(var web=new WebClient())
                {
                    web.Proxy=null;
                    Assert(web.DownloadString(loop.Url).Contains("LUMA"));
                    web.Headers["X-Luma"]="invalid";
                    bool rejected=false;
                    try{web.UploadString(loop.Url+"control","POST","hello");}
                    catch(WebException ex){rejected=((HttpWebResponse)ex.Response).StatusCode==HttpStatusCode.Forbidden;}
                    Assert(rejected);
                    web.Headers["X-Luma"]=loop.Pin;
                    Assert(web.UploadString(loop.Url+"control","POST","hello").Contains("true"));
                }
            }
            var code=Qr.Draw("http://192.168.10.11:50012/#1234567890");
            var bits=new byte[37*37];code.CopyPixels(bits,37,0);
            File.WriteAllBytes("qr-test.gray",bits);
            // Exercise the real resampling path on an off-screen test pattern.
            using(var bmp=new System.Drawing.Bitmap(640,360))
            using(var gfx=System.Drawing.Graphics.FromImage(bmp))
            {
                gfx.Clear(System.Drawing.Color.Red);
                gfx.FillRectangle(System.Drawing.Brushes.Blue,90,65,460,230);
                gfx.Flush();
                IntPtr dc=CreateCompatibleDC(IntPtr.Zero);
                IntPtr handle=bmp.GetHbitmap();
                IntPtr old=SelectObject(dc,handle);
                try
                {
                    var r=new System.Drawing.Rectangle(0,0,640,360);
                    var edge=Average(Sample(r,0,dc),1);
                    var center=Average(Sample(r,2,dc),1);
                    if(!(edge.R>=250 && edge.B<5 && center.B>=250 && center.R<5))throw new Exception("Screen test "+edge+" / "+center);
                    Tab(3);SetMode(DisplayMode);
                    var colors=Sample(r,1,dc);
                    for(int i=0;i<16;i++)cells[i].Background=new SolidColorBrush(colors[i]);
                    Label("ScreenStatus").Text=T("Тестовые цвета","Sample colors");
                    ambience=Average(colors,1);Preview(RenderFrame());
                    Snapshot("Studio-screen.png");Tab(0);
                }
                finally{SelectObject(dc,old);DeleteObject(handle);DeleteDC(dc);}
            }
        }
    }
}