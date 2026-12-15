using System.Collections.Generic;

namespace TabuYuz.Core
{
    /// <summary>
    /// Bir kamera karesindeki yüz ifadesi değerleri (MediaPipe blendshape adlarıyla, 0..1).
    /// Örn: "mouthSmileLeft", "browDownRight", "jawOpen".
    /// </summary>
    public sealed class BlendshapeFrame
    {
        private readonly Dictionary<string, float> _v = new Dictionary<string, float>();

        public float this[string name]
        {
            get
            {
                float x;
                return _v.TryGetValue(name, out x) ? x : 0f;
            }
            set { _v[name] = value; }
        }

        public bool Has(string name)
        {
            return _v.ContainsKey(name);
        }

        public IEnumerable<KeyValuePair<string, float>> All { get { return _v; } }
        public int Count { get { return _v.Count; } }
    }

    /// <summary>Altı duygunun 0..1 skorları.</summary>
    public sealed class EmotionScores
    {
        private readonly float[] _v = new float[EmotionInfo.Count];

        public float this[Emotion e]
        {
            get { return _v[(int)e]; }
            set { _v[(int)e] = value; }
        }
    }

    /// <summary>
    /// Yüz verisi kaynağı. Şimdilik simülatör, sonra MediaPipe (kamera) bunu uygular.
    /// </summary>
    public interface IFaceSource
    {
        bool TryGetFrame(out BlendshapeFrame frame);
    }
}
