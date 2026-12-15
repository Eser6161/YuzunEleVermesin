using UnityEngine;

namespace TabuYuz.UnityGlue
{
    /// <summary>BİİP seslerini kodla üretir (ses dosyası gerekmez) ve çalar.</summary>
    public sealed class BeepSound
    {
        private const int Rate = 44100;
        private readonly AudioSource _source;
        private readonly AudioClip _beep, _good, _bad, _tick;

        public BeepSound(GameObject host)
        {
            _source = host.GetComponent<AudioSource>();
            if (_source == null) _source = host.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _beep = Make("beep", 0.28f, t => Square(t, 880f) * 0.5f + Square(t, 660f) * 0.3f, 0.01f, 0.05f);
            _bad = Make("bad", 0.35f, t => Mathf.Sin(2f * Mathf.PI * (330f - 130f * t / 0.35f) * t) * 0.7f, 0.005f, 0.1f);
            _good = Make("good", 0.30f, t => Mathf.Sin(2f * Mathf.PI * (t < 0.14f ? 660f : 990f) * t) * 0.6f, 0.005f, 0.06f);
            _tick = Make("tick", 0.06f, t => Mathf.Sin(2f * Mathf.PI * 1200f * t) * 0.5f, 0.002f, 0.03f);
        }

        /// <summary>Ele verme cezası (BİİP).</summary>
        public void PlayBeep() { Play(_beep, 0.6f); }
        /// <summary>Ceza ama BİİP'ten hafif: hareketsizlik, konuşma.</summary>
        public void PlayBad() { Play(_bad, 0.6f); }
        /// <summary>Doğru tahmin ya da bonus.</summary>
        public void PlayGood() { Play(_good, 0.6f); }
        public void PlayTick() { Play(_tick, 0.4f); }

        private void Play(AudioClip c, float volume)
        {
            if (_source != null && c != null) _source.PlayOneShot(c, volume);
        }

        private static float Square(float t, float freq)
        {
            return Mathf.Sin(2f * Mathf.PI * freq * t) >= 0f ? 1f : -1f;
        }

        private static AudioClip Make(string name, float seconds, System.Func<float, float> wave, float attack, float release)
        {
            int n = (int)(seconds * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Min(1f, t / attack) * Mathf.Min(1f, (seconds - t) / release);
                data[i] = wave(t) * Mathf.Clamp01(env);
            }
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
