using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;

[assembly: AssemblyVersion("4.0.0.0")]
[assembly: AssemblyFileVersion("4.0.0.0")]
namespace Luma
{
    internal sealed partial class Panel
    {
        const string ReleaseRoot="https://github.com/HecurC/LumaStudio/releases/";
        bool checking;
        string staged,stagedHash;
        DateTime nextUpdate=DateTime.MaxValue;
        static byte[] Download(string url,int limit)
        {
            var req=(HttpWebRequest)WebRequest.Create(url);
            req.Timeout=15000; req.ReadWriteTimeout=15000;
            req.UserAgent="LumaStudio/4.0";
            using(var response=(HttpWebResponse)req.GetResponse())
            using(var stream=response.GetResponseStream())
            using(var data=new MemoryStream())
            {
                if(response.ResponseUri.Scheme!="https")throw new InvalidDataException();
                var bytes=new byte[16384];int count;
                while((count=stream.Read(bytes,0,bytes.Length))>0)
                {
                    if(count+data.Length>limit)throw new InvalidDataException();
                    data.Write(bytes,0,count);
                }
                return data.ToArray();
            }
        }
        static string Hash(byte[] bytes)
        {
            using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        }
        static Version ReadManifest(string manifest,out string tag,out string hash)
        {
            var match=Regex.Match(manifest.Trim(),@"\A(\d{1,4}\.\d{1,4}\.\d{1,4}) (studio-4\.\d+) ([0-9a-f]{64})\z");
            if(!match.Success)throw new InvalidDataException("Manifest");
            tag=match.Groups[2].Value;hash=match.Groups[3].Value;
            return new Version(match.Groups[1].Value);
        }
        async Task Update(bool automatic)
        {
            if(test || checking || closed)return;
            checking=true;
            nextUpdate=DateTime.UtcNow.AddHours(24);
            try
            {
                if(!automatic)Note(T("Проверяю GitHub Releases…","Checking GitHub Releases…"));
                string tag,checksum;
                var meta=await Task.Run(()=>Download(ReleaseRoot+"latest/download/Luma-version.txt",1024));
                var version=ReadManifest(System.Text.Encoding.ASCII.GetString(meta),out tag,out checksum);
                if(version<=Assembly.GetExecutingAssembly().GetName().Version)
                {
                    if(!automatic)Note(T("Установлена актуальная версия.","Already up to date."));
                    return;
                }
                if(closed || (automatic && !autoUpdates))return;
                var data=await Task.Run(()=>Download(ReleaseRoot+"download/"+tag+"/LumaStudio4.exe",16000000));
                if(Hash(data)!=checksum || data.Length<2 || data[0]!=77 || data[1]!=90)throw new InvalidDataException("SHA-256");
                if(closed || (automatic && !autoUpdates))return;
                var dir=Path.Combine(Path.GetDirectoryName(settings),"updates",version.ToString());
                Directory.CreateDirectory(dir);
                string target=Path.Combine(dir,"LumaStudio4.exe");
                File.WriteAllBytes(target,data);
                if(AssemblyName.GetAssemblyName(target).Version.ToString(3)!=version.ToString())throw new InvalidDataException("Version");
                staged=target;stagedHash=checksum;
                Btn("Prefs").Content="↑";
                Note(T("Обновление готово. Открой настройки для перезапуска.","Update downloaded. Open settings to restart."));
                if(!automatic)Prefs();
            }
            catch(Exception e)
            {
                Log(e.Message);
                if(!automatic)Note(T("Обновление недоступно. Проверь интернет или открой GitHub.","Update unavailable. Check your connection or GitHub."));
            }
            finally{checking=false;}
        }
        void ApplyUpdate()
        {
            try
            {
                if(Hash(File.ReadAllBytes(staged))!=stagedHash)throw new InvalidDataException();
                SaveSettings();SaveStudio();SaveOptions();
                Process.Start(new ProcessStartInfo(staged){UseShellExecute=true});
                window.Close();
            } catch(Exception e){Log(e.Message);HideOverlay();Note(T("Обновление не запущено.","Could not start the update."));}
        }
    }
}