using System;
using System.Collections.Generic;

namespace TabuYuz.Core
{
    /// <summary>
    /// Yasak duygu belirli süre eşiğin üstünde kalırsa "BİİP" üretir (tek karelik sıçramalar sayılmaz).
    /// Zaman dışarıdan verilir, bu yüzden deterministik ve test edilebilir.
    /// Online'da bu sınıf anlatıcının cihazında çalışır, sadece Beep olayı ağa gider.
    /// </summary>
    public sealed class PenaltyDetector
    {
        public float Threshold = 0.45f;
        public float HoldSeconds = 0.5f;
        public float CooldownSeconds = 1.5f;
        public float RequiredHoldSeconds = 1.0f;
        public float MaxFrameGap = 0.25f;

        public event Action<Emotion> Beep;
        public event Action RequiredHeld;

        /// <summary>"Ele Verme Barı": 0 (sakin) .. 1 (eşiğe ulaştı), yumuşatılmış.</summary>
        public float Exposure { get; private set; }

        private readonly HashSet<Emotion> _forbidden = new HashSet<Emotion>();
        private Emotion? _required;
        private bool _requiredAwarded;
        private double _lastTime = -1;
        private double _cooldownUntil;
        private float _holdTimer;
        private float _requiredTimer;

        public void SetCard(Card card)
        {
            Reset();
            _forbidden.Clear();
            _required = null;
            if (card == null) return;
            foreach (var e in card.Forbidden) _forbidden.Add(e);
            _required = card.Required;
        }

        public void Reset()
        {
            Exposure = 0f;
            _lastTime = -1;
            _cooldownUntil = 0;
            _holdTimer = 0f;
            _requiredTimer = 0f;
            _requiredAwarded = false;
        }

        public void Update(double time, EmotionScores s)
        {
            float dt = 0f;
            if (_lastTime >= 0)
                dt = (float)Math.Min(MaxFrameGap, Math.Max(0.0, time - _lastTime));
            _lastTime = time;

            Emotion worstEmotion = Emotion.Happiness;
            float worst = 0f;
            bool any = false;
            foreach (var e in _forbidden)
            {
                float v = s[e];
                if (!any || v > worst)
                {
                    worst = v;
                    worstEmotion = e;
                    any = true;
                }
            }

            float target = MathUtil.Clamp01(worst / Threshold);
            float alpha = 1f - (float)Math.Exp(-dt * 8f);
            Exposure += (target - Exposure) * alpha;

            if (any)
            {
                if (time < _cooldownUntil)
                {
                    _holdTimer = 0f;
                }
                else if (worst >= Threshold)
                {
                    _holdTimer += dt;
                    if (_holdTimer >= HoldSeconds)
                    {
                        _holdTimer = 0f;
                        _cooldownUntil = time + CooldownSeconds;
                        var h = Beep;
                        if (h != null) h(worstEmotion);
                    }
                }
                else
                {
                    _holdTimer = 0f;
                }
            }

            if (_required.HasValue && !_requiredAwarded)
            {
                if (s[_required.Value] >= Threshold)
                {
                    _requiredTimer += dt;
                    if (_requiredTimer >= RequiredHoldSeconds)
                    {
                        _requiredAwarded = true;
                        var h = RequiredHeld;
                        if (h != null) h();
                    }
                }
                else
                {
                    _requiredTimer = 0f;
                }
            }
        }
    }
}
