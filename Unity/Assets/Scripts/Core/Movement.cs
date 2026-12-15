using System;

namespace TabuYuz.Core
{
    /// <summary>
    /// MediaPipe Pose'un 33 noktası (x, y: 0..1 görüntü koordinatı, visibility: 0..1).
    /// Online'da karşıdaki avatar da bu veriyle hareket eder; video değil sayılar gider.
    /// </summary>
    public sealed class PoseFrame
    {
        public const int Count = 33;
        public const int Nose = 0;
        public const int LeftShoulder = 11, RightShoulder = 12;
        public const int LeftElbow = 13, RightElbow = 14;
        public const int LeftWrist = 15, RightWrist = 16;

        public const int LeftEar = 7, RightEar = 8;
        public const int LeftHip = 23, RightHip = 24;

        /// <summary>Elde 21 nokta (MediaPipe Hands). El 0 = vücudun sol bileğindeki el, el 1 = sağ bilekteki.</summary>
        public const int HandPoints = 21;

        public readonly float[] X = new float[Count];
        public readonly float[] Y = new float[Count];
        public readonly float[] Visibility = new float[Count];

        public readonly float[][] HandX = { new float[HandPoints], new float[HandPoints] };
        public readonly float[][] HandY = { new float[HandPoints], new float[HandPoints] };
        public readonly bool[] HasHand = new bool[2];

        private static readonly string[] KeyX = new string[Count];
        private static readonly string[] KeyY = new string[Count];
        private static readonly string[] KeyV = new string[Count];
        private static readonly string[][] HandKeyX = { new string[HandPoints], new string[HandPoints] };
        private static readonly string[][] HandKeyY = { new string[HandPoints], new string[HandPoints] };

        static PoseFrame()
        {
            for (int i = 0; i < Count; i++)
            {
                KeyX[i] = "p" + i + "x";
                KeyY[i] = "p" + i + "y";
                KeyV[i] = "p" + i + "v";
            }
            string[] prefix = { "lh", "rh" };
            for (int h = 0; h < 2; h++)
                for (int i = 0; i < HandPoints; i++)
                {
                    HandKeyX[h][i] = prefix[h] + i + "x";
                    HandKeyY[h][i] = prefix[h] + i + "y";
                }
        }

        public PoseFrame()
        {
            for (int i = 0; i < Count; i++) Visibility[i] = 1f;
        }

        /// <summary>
        /// Köprünün gönderdiği paketten vücut ve el noktalarını okur (p0x.., lh0x.., rh0x..).
        /// Pakette vücut yoksa false döner.
        /// </summary>
        public static bool TryFromFrame(BlendshapeFrame f, out PoseFrame pose)
        {
            pose = null;
            if (f == null || !f.Has(KeyX[0])) return false;
            var p = new PoseFrame();
            for (int i = 0; i < Count; i++)
            {
                p.X[i] = f[KeyX[i]];
                p.Y[i] = f[KeyY[i]];
                p.Visibility[i] = f.Has(KeyV[i]) ? f[KeyV[i]] : 1f;
            }
            for (int h = 0; h < 2; h++)
            {
                p.HasHand[h] = f.Has(HandKeyX[h][0]);
                if (!p.HasHand[h]) continue;
                for (int i = 0; i < HandPoints; i++)
                {
                    p.HandX[h][i] = f[HandKeyX[h][i]];
                    p.HandY[h][i] = f[HandKeyY[h][i]];
                }
            }
            pose = p;
            return true;
        }

        public void Set(int index, float x, float y, float visibility = 1f)
        {
            X[index] = x;
            Y[index] = y;
            Visibility[index] = visibility;
        }
    }

    /// <summary>
    /// Anlatıcının beden hareketini ölçer. Hız omuz genişliğine göre normalize edilir
    /// (kameraya yakın/uzak olmak sonucu değiştirmesin). Uzun süre donup kalmak "Frozen" olayı üretir:
    /// hareketsiz durup yüzü nötr tutarak yasak ifadeden kaçmak hile sayılır.
    /// </summary>
    public sealed class MovementAnalyzer
    {
        /// <summary>Omuz genişliği/sn cinsinden: bu hızda aktivite 1 olur.</summary>
        public float FullSpeed = 1.5f;
        public float FrozenThreshold = 0.08f;
        public float FrozenSeconds = 3f;
        /// <summary>Aktivite yumuşatma katsayısı (1/sn).</summary>
        public float Smoothing = 3f;
        public float MinVisibility = 0.5f;
        public float MaxFrameGap = 0.25f;

        public event Action Frozen;

        /// <summary>Anlık, yumuşatılmış hareket düzeyi 0..1.</summary>
        public float Activity { get; private set; }
        public bool IsFrozen { get; private set; }

        /// <summary>Tur boyunca zaman ağırlıklı ortalama aktivite (hareket bonusu için).</summary>
        public float TurnAverage { get { return _totalDt > 0 ? _weighted / _totalDt : 0f; } }

        private static readonly int[] Points =
        {
            PoseFrame.LeftWrist, PoseFrame.RightWrist,
            PoseFrame.LeftElbow, PoseFrame.RightElbow, PoseFrame.Nose
        };
        private static readonly float[] Weights = { 1f, 1f, 0.5f, 0.5f, 0.3f };

        private readonly float[] _px = new float[Points.Length];
        private readonly float[] _py = new float[Points.Length];
        private readonly bool[] _has = new bool[Points.Length];
        private double _lastTime = -1;
        private float _stillFor;
        private float _weighted;
        private float _totalDt;

        public void Reset()
        {
            Activity = 0f;
            IsFrozen = false;
            _lastTime = -1;
            _stillFor = 0f;
            _weighted = 0f;
            _totalDt = 0f;
            for (int i = 0; i < _has.Length; i++) _has[i] = false;
        }

        public void Update(double time, PoseFrame f)
        {
            float dt = 0f;
            if (_lastTime >= 0) dt = (float)Math.Min(MaxFrameGap, Math.Max(0.0, time - _lastTime));
            _lastTime = time;

            if (f.Visibility[PoseFrame.LeftShoulder] < MinVisibility || f.Visibility[PoseFrame.RightShoulder] < MinVisibility)
            {
                for (int i = 0; i < _has.Length; i++) _has[i] = false;
                return;
            }
            float dx = f.X[PoseFrame.LeftShoulder] - f.X[PoseFrame.RightShoulder];
            float dy = f.Y[PoseFrame.LeftShoulder] - f.Y[PoseFrame.RightShoulder];
            float width = (float)Math.Sqrt(dx * dx + dy * dy);
            if (width < 0.02f) return;

            float sum = 0f, weightSum = 0f;
            for (int i = 0; i < Points.Length; i++)
            {
                int p = Points[i];
                if (f.Visibility[p] < MinVisibility)
                {
                    _has[i] = false;
                    continue;
                }
                float x = f.X[p], y = f.Y[p];
                if (_has[i] && dt > 0f)
                {
                    float mx = x - _px[i], my = y - _py[i];
                    float speed = (float)Math.Sqrt(mx * mx + my * my) / width / dt;
                    sum += speed * Weights[i];
                    weightSum += Weights[i];
                }
                _px[i] = x;
                _py[i] = y;
                _has[i] = true;
            }

            if (weightSum <= 0f || dt <= 0f) return;

            float instant = MathUtil.Clamp01((sum / weightSum) / FullSpeed);
            float alpha = 1f - (float)Math.Exp(-Smoothing * dt);
            Activity += (instant - Activity) * alpha;
            _weighted += Activity * dt;
            _totalDt += dt;

            if (Activity < FrozenThreshold)
            {
                _stillFor += dt;
                if (_stillFor >= FrozenSeconds && !IsFrozen)
                {
                    IsFrozen = true;
                    var h = Frozen;
                    if (h != null) h();
                }
            }
            else
            {
                _stillFor = 0f;
                IsFrozen = false;
            }
        }
    }
}
