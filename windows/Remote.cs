using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luma
{
    // One explicit RFC1918 interface per session. No routes to the desktop or filesystem.
    internal sealed class Remote : IDisposable
    {
        public readonly string Url,Pin;
        readonly string host,html;
        readonly TcpListener listener;
        readonly Func<string,string> dispatch;
        volatile bool closed;
        int failures;
        DateTime cooldown;
        static bool Private(IPAddress ip)
        {
            var a=ip.GetAddressBytes();
            return a.Length==4 && (a[0]==10 || a[0]==192 && a[1]==168 || a[0]==172 && a[1]>=16 && a[1]<=31);
        }
        public static IEnumerable<IPAddress> Addresses()
        {
            return NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up &&
                (n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211 || n.NetworkInterfaceType==NetworkInterfaceType.Ethernet))
                .SelectMany(n=>n.GetIPProperties().UnicastAddresses).Select(a=>a.Address).Where(Private).Distinct();
        }
        public Remote(IPAddress address,Func<string,string> handler)
        {
            if(!Private(address) && !IPAddress.IsLoopback(address))throw new ArgumentException("LAN");
            using(var sr=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Remote.html")))
                html=sr.ReadToEnd().Replace("%%lang%%",Language.English?"en":"ru");
            var bytes=new byte[4];using(var gen=RandomNumberGenerator.Create())gen.GetBytes(bytes);
            Pin=BitConverter.ToUInt32(bytes,0).ToString("D10");
            dispatch=handler;
            listener=new TcpListener(address,0);
            listener.Start(8);
            host=listener.LocalEndpoint.ToString();
            Url="http://"+host+"/";
            Task.Run((Action)Run);
        }
        void Run()
        {
            while(!closed)
            {
                try
                {
                    using(var c=listener.AcceptTcpClient())
                    {
                        var peer=((IPEndPoint)c.Client.RemoteEndPoint).Address;
                        if(!Private(peer) && !IPAddress.IsLoopback(peer))continue;
                        c.ReceiveTimeout=1800;c.SendTimeout=1800;
                        Handle(c.GetStream());
                    }
                }
                catch(Exception){if(closed)return;}
            }
        }
        void Handle(NetworkStream stream)
        {
            var raw=new List<byte>();int tail=0;
            DateTime end=DateTime.UtcNow.AddSeconds(3);
            while(tail!=0x0d0a0d0a)
            {
                if(raw.Count>=8192 || DateTime.UtcNow>end)return;
                int b=stream.ReadByte();if(b<0)return;
                raw.Add((byte)b);tail=(tail<<8)|b;
            }
            string[] lines=Encoding.ASCII.GetString(raw.ToArray()).Split(new[]{"\r\n"},StringSplitOptions.RemoveEmptyEntries);
            var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(string line in lines.Skip(1))
            {
                int i=line.IndexOf(':');if(i<=0)return;headers.Add(line.Substring(0,i),line.Substring(i+1).Trim());
            }
            Func<string,string> get=k=>headers.ContainsKey(k)?headers[k]:"";
            if(get("Host")!=host || closed)return;
            if(lines[0]=="GET / HTTP/1.1"){Reply(stream,"200 OK","text/html",html);return;}
            int len;
            if(lines[0]!="POST /control HTTP/1.1" || (get("Origin")!="" && get("Origin")!="http://"+host)
                || get("Transfer-Encoding")!="" || !int.TryParse(get("Content-Length"),out len) || len<1 || len>24)
            {Reply(stream,"400 Bad Request","text/plain","");return;}
            if(DateTime.UtcNow<cooldown || get("X-Luma")!=Pin)
            {
                if(++failures>=8){cooldown=DateTime.UtcNow.AddSeconds(30);failures=0;}
                Reply(stream,"403 Forbidden","text/plain","");return;
            }
            failures=0;
            byte[] data=new byte[len];int pos=0;
            while(pos<len)
            {
                int read=stream.Read(data,pos,len-pos);if(read<1 || DateTime.UtcNow>end)return;pos+=read;
            }
            if(closed)return;
            string result=dispatch(Encoding.ASCII.GetString(data));
            Reply(stream,result==null?"400 Bad Request":"200 OK","application/json",result??"");
        }
        static void Reply(Stream s,string status,string mime,string value)
        {
            var data=Encoding.UTF8.GetBytes(value);
            string header="HTTP/1.1 "+status+"\r\nConnection: close\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\nContent-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'\r\nContent-Type: "+mime+"; charset=utf-8\r\nContent-Length: "+data.Length+"\r\n\r\n";
            var bytes=Encoding.ASCII.GetBytes(header);
            s.Write(bytes,0,bytes.Length);s.Write(data,0,data.Length);
        }
        public void Dispose(){closed=true;listener.Stop();}
    }

    // Version 3-L, byte mode, one RS block, fixed mask 0. No third-party QR service.
    internal static class Qr
    {
        static int Product(int a,int b)
        {
            int v=0;
            for(;b!=0;b>>=1){if((b&1)!=0)v^=a;a=(a<<1)^((a&128)!=0?285:0);}
            return v;
        }
        static byte[] Encode(string value)
        {
            var data=Encoding.ASCII.GetBytes(value);
            if(data.Length>53) throw new ArgumentOutOfRangeException();
            byte[] words=new byte[70];
            words[0]=(byte)(64|(data.Length>>4));words[1]=(byte)(data.Length<<4);
            for(int i=0;i<data.Length;i++){words[i+1]|=(byte)(data[i]>>4);words[i+2]=(byte)(data[i]<<4);}
            for(int i=data.Length+2;i<55;i++)words[i]=(byte)((i-data.Length)%2==0?236:17);
            int[] divisor=new int[16];divisor[0]=1;
            for(int d=0,a=1;d<15;d++,a=Product(a,2))
                for(int j=d+1;j>0;j--)divisor[j]^=Product(divisor[j-1],a);
            for(int i=0;i<55;i++)
            {
                int k=words[i]^words[55];
                for(int j=0;j<15;j++)words[j+55]=(byte)((j==14?0:words[j+56])^Product(divisor[j+1],k));
            }
            return words;
        }
        public static BitmapSource Draw(string value)
        {
            const int n=29;
            var data=Encode(value);var bits=new bool?[n,n];
            for(int i=0;i<n;i++)bits[6,i]=bits[i,6]=i%2==0;
            for(int f=0;f<3;f++)for(int x=-4;x<=4;x++)for(int y=-4;y<=4;y++)
            {
                int xx=(f==1?25:3)+x,yy=(f==2?25:3)+y,r=Math.Max(Math.Abs(x),Math.Abs(y));
                if(xx>=0 && xx<n && yy>=0 && yy<n)bits[xx,yy]=r!=2&&r!=4;
            }
            for(int x=-2;x<=2;x++)for(int y=-2;y<=2;y++)bits[22+x,22+y]=Math.Max(Math.Abs(x),Math.Abs(y))!=1;
            for(int i=0;i<15;i++)
            {
                bool v=(0x77c4&(1<<i))!=0;
                if(i<8)bits[8,i<6?i:i+1]=v;else bits[i==8?7:14-i,8]=v;
                if(i<8)bits[28-i,8]=v;else bits[8,14+i]=v;
            }
            bits[8,21]=true;
            int k=0;
            for(int x=28;x>=1;x-=2)
            {
                if(x==6)x--;
                for(int z=0;z<29;z++)for(int dx=0;dx<2;dx++)
                {
                    int y=((x+1)&2)==0?28-z:z,xx=x-dx;
                    if(bits[xx,y].HasValue)continue;
                    bits[xx,y]=(k<560 && (data[k/8]&(128>>(k%8)))!=0)^((xx+y)%2==0);k++;
                }
            }
            if(k!=567)throw new InvalidOperationException("QR layout");
            var image=new byte[37*37];
            for(int i=0;i<image.Length;i++)
            {
                int x=i%37-4,y=i/37-4;
                image[i]=(byte)(x>=0 && x<n && y>=0 && y<n && bits[x,y]==true?0:255);
            }
            return BitmapSource.Create(37,37,96,96,PixelFormats.Gray8,null,image,37);
        }
    }
}