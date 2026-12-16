using System;
using System.Linq;
using System.Threading.Tasks;
using Windows.Media.Control;

namespace Luma
{
    // Windows exposes track and transport state. No account token or web requests.
    internal sealed class SpotifySession
    {
        GlobalSystemMediaTransportControlsSessionManager manager;
        bool reading;
        DateTime next;
        string song;
        public string Title=Language.Get("Ожидание Spotify Desktop…");
        public bool Changed,Playing;
        public double Hue=270;
        public async void Refresh()
        {
            if(reading || DateTime.UtcNow<next)return;
            reading=true;
            try
            {
                if(manager==null) manager=await BluetoothLink.Finish(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                var s=manager.GetSessions().Where(x=>x.SourceAppUserModelId.IndexOf("spotify",StringComparison.OrdinalIgnoreCase)>=0)
                    .OrderByDescending(x=>x.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    .FirstOrDefault();
                if(s==null){Playing=false;Title=Language.Get("Запусти трек в Spotify Desktop на этом ПК");return;}
                Playing=s.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                var meta=await BluetoothLink.Finish(s.TryGetMediaPropertiesAsync());
                string track=(meta.Artist+" · "+meta.Title).Trim(' ','·');
                if(track.Length==0)track="Spotify";
                if(track!=song)
                {
                    song=track;Changed=true;
                    uint hash=2166136261;
                    foreach(char c in track) hash=unchecked((hash^c)*16777619);
                    Hue=hash%360;
                }
                Title=(Playing ? "▶  " : Language.Get("Пауза  ·  "))+track;
            }
            catch(Exception){Playing=false;Title=Language.Get("Медиасессия недоступна. Попробуй «Звук Windows».");manager=null;}
            finally{reading=false;next=DateTime.UtcNow.AddMilliseconds(650);}
        }
    }
}