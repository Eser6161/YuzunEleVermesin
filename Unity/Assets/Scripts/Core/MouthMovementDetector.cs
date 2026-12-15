using System;
using System.Collections.Generic;

namespace TabuYuz.Core
{
    /// <summary>
    /// Anlatıcının sessizce "konuşmasını" (dudak oynatarak kelimeyi söylemesini) yakalar.
    /// Konuşma, çene/dudak sinyalinde saniyede yaklaşık 2,5-6 hızlı aç-kapa döngüsüdür.
    /// Esneme (yavaş), tek seferlik ağız açma ya da küçük titreme bu kalıba uymaz.
    /// Sınırlama: kahkaha da ritmik çene hareketi üretir, gerçek veriyle eşikler ayarlanmalı.
    /// </summary>
    public sealed class MouthMovementDetector
    {
        public float WindowSeconds = 1.2f;
        /// <summary>Konuşma sayılması için gereken aç-kapa sayısı. 2 = iki heceli kısa kelime ("dişçi").</summary>
        public int MinCycles = 2;
        /// <summary>Tahmin anındaki kontrol beklemeden karar verir, o yüzden daha çok döngü ister.</summary>
        public int StrongCycles = 3;
        /// <summary>Yalnızca çene (jawOpen): bu kadar küçük hareket bile sayılır, çünkü mimiklerde çene tekrar tekrar açılıp kapanmaz.</summary>
        public float MinJawAmplitude = 0.05f;
        /// <summary>Çene + dudak büzme: nötr yüzde de biraz oynadığı için eşiği daha yüksek.</summary>
        public float MinAmplitude = 0.08f;
        public float HoldSeconds = 0.4f;
        public float CooldownSeconds = 2f;
        public float MaxFrameGap = 0.25f;

        public event Action Talking;

        /// <summary>Son pencerede sayılan aç-kapa döngüsü.</summary>
        public int Cycles { get; private set; }
        public bool IsTalking { get; private set; }
        /// <summary>Beklemeden güvenilecek kadar belirgin konuşma (tahmin anındaki kontrol için).</summary>
        public bool IsClearlyTalking { get { return Cycles >= StrongCycles; } }

        private struct Sample
        {
            public double Time;
            public float Jaw;
            public float Value;
        }

        private readonly List<Sample> _window = new List<Sample>();
        private double _lastTime = -1;
        private double _cooldownUntil;
        private float _holdTimer;

        public void Reset()
        {
            _window.Clear();
            _lastTime = -1;
            _cooldownUntil = 0;
            _holdTimer = 0f;
            Cycles = 0;
            IsTalking = false;
        }

        /// <summary>Ham (kalibre edilmemiş) blendshape karesini verin.</summary>
        public void Update(double time, BlendshapeFrame f)
        {
            float funnel = Math.Max(f["mouthFunnel"], f["mouthPucker"]);
            Update(time, f["jawOpen"], f["jawOpen"] + 0.5f * funnel);
        }

        public void Update(double time, float jaw, float signal)
        {
            float dt = 0f;
            if (_lastTime >= 0) dt = (float)Math.Min(MaxFrameGap, Math.Max(0.0, time - _lastTime));
            _lastTime = time;

            _window.Add(new Sample { Time = time, Jaw = jaw, Value = signal });
            while (_window.Count > 0 && time - _window[0].Time > WindowSeconds) _window.RemoveAt(0);

            Analyze();

            if (IsTalking)
            {
                if (time < _cooldownUntil) { _holdTimer = 0f; return; }
                _holdTimer += dt;
                if (_holdTimer >= HoldSeconds)
                {
                    _holdTimer = 0f;
                    _cooldownUntil = time + CooldownSeconds;
                    var h = Talking;
                    if (h != null) h();
                }
            }
            else
            {
                _holdTimer = 0f;
            }
        }

        private void Analyze()
        {
            Cycles = Math.Max(CountCycles(true, MinJawAmplitude), CountCycles(false, MinAmplitude));
            IsTalking = Cycles >= MinCycles;
        }

        private int CountCycles(bool jaw, float minAmplitude)
        {
            if (_window.Count < 6) return 0;

            float min = float.MaxValue, max = float.MinValue;
            foreach (var s in _window)
            {
                float v = jaw ? s.Jaw : s.Value;
                if (v < min) min = v;
                if (v > max) max = v;
            }
            float amplitude = max - min;
            if (amplitude < minAmplitude) return 0;

            // Ortalama değil orta nokta: kısa kelimede ağız çoğunlukla kapalıdır, ortalama dibe yapışır ve kapanma görülmez.
            float mid = 0.5f * (min + max);
            float band = amplitude * 0.2f;
            bool high = (jaw ? _window[0].Jaw : _window[0].Value) > mid + band;
            int cycles = 0;
            foreach (var s in _window)
            {
                float v = jaw ? s.Jaw : s.Value;
                if (!high && v > mid + band) { high = true; cycles++; }
                else if (high && v < mid - band) { high = false; }
            }
            return cycles;
        }
    }
}
