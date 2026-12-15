using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using TabuYuz.Core;

namespace TabuYuz.UnityGlue
{
    /// <summary>
    /// Yerel UDP portundan blendshape JSON'u alır (Tools/mediapipe_bridge.py gönderir).
    /// Masaüstünde gerçek kameraya hızlı bağlanmak içindir; mobilde MediaPipe Unity eklentisi
    /// aynı IFaceSource arayüzünü uygulayarak bunun yerine geçecek.
    /// </summary>
    public sealed class UdpFaceSource : IFaceSource, IDisposable
    {
        /// <summary>Bu süreden uzun süredir kare gelmediyse "yüz yok" sayılır.</summary>
        public double StaleSeconds = 0.5;

        private readonly UdpClient _client;
        private BlendshapeFrame _last;
        private DateTime _lastAt = DateTime.MinValue;

        public bool IsReceiving
        {
            get { return (DateTime.UtcNow - _lastAt).TotalSeconds < StaleSeconds; }
        }

        public UdpFaceSource(int port)
        {
            _client = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
            _client.Client.Blocking = false;
        }

        public bool TryGetFrame(out BlendshapeFrame frame)
        {
            // Birikmiş paketleri boşalt, en yenisini tut.
            while (_client.Available > 0)
            {
                IPEndPoint any = new IPEndPoint(IPAddress.Any, 0);
                byte[] data;
                try { data = _client.Receive(ref any); }
                catch (SocketException) { break; }

                BlendshapeFrame parsed;
                if (BlendshapeJson.TryParse(Encoding.UTF8.GetString(data), out parsed))
                {
                    _last = parsed;
                    _lastAt = DateTime.UtcNow;
                }
            }

            frame = IsReceiving ? _last : null;
            return frame != null;
        }

        public void Dispose()
        {
            _client.Close();
        }
    }
}
