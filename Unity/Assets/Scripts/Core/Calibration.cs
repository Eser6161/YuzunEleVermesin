using System;
using System.Collections.Generic;

namespace TabuYuz.Core
{
    /// <summary>
    /// Oyuncunun nötr yüzünü ölçer. Bazı insanların yüzü doğal olarak gülümser ya da asıktır;
    /// bu taban değer çıkarılıp kalan aralık 0..1'e ölçeklenir.
    /// </summary>
    public sealed class Calibration
    {
        private readonly Dictionary<string, float> _sum = new Dictionary<string, float>();
        private readonly Dictionary<string, float> _baseline = new Dictionary<string, float>();
        private int _n;

        public bool IsReady { get; private set; }
        public int SampleCount { get { return _n; } }

        public void Reset()
        {
            _sum.Clear();
            _baseline.Clear();
            _n = 0;
            IsReady = false;
        }

        public void AddNeutralFrame(BlendshapeFrame frame)
        {
            foreach (var kv in frame.All)
            {
                float s;
                _sum.TryGetValue(kv.Key, out s);
                _sum[kv.Key] = s + kv.Value;
            }
            _n++;
        }

        public void Finish()
        {
            if (_n == 0) return;
            _baseline.Clear();
            foreach (var kv in _sum) _baseline[kv.Key] = kv.Value / _n;
            IsReady = true;
        }

        public BlendshapeFrame Apply(BlendshapeFrame raw)
        {
            if (!IsReady) return raw;
            var result = new BlendshapeFrame();
            foreach (var kv in raw.All)
            {
                float b;
                _baseline.TryGetValue(kv.Key, out b);
                float range = Math.Max(0.2f, 1f - b);
                result[kv.Key] = MathUtil.Clamp01((kv.Value - b) / range);
            }
            return result;
        }
    }
}
