using TabuYuz.Core;

namespace TabuYuz.UnityGlue
{
    /// <summary>
    /// Kamera yokken test için: 6 kaydırıcı (duygu başına) sahte blendshape değerlerine çevrilir.
    /// Gerçek kamera geldiğinde (MediaPipe) aynı IFaceSource arayüzünü uygulayan sınıf bunun yerine geçer.
    /// </summary>
    public sealed class SimulatedFaceSource : IFaceSource
    {
        /// <summary>Emotion sırasıyla: Happiness, Anger, Sadness, Surprise, Disgust, Fear (0..1).</summary>
        public readonly float[] Levels = new float[EmotionInfo.Count];

        public bool TryGetFrame(out BlendshapeFrame frame)
        {
            var f = new BlendshapeFrame();
            float happy = Levels[(int)Emotion.Happiness];
            float anger = Levels[(int)Emotion.Anger];
            float sad = Levels[(int)Emotion.Sadness];
            float surprise = Levels[(int)Emotion.Surprise];
            float disgust = Levels[(int)Emotion.Disgust];
            float fear = Levels[(int)Emotion.Fear];

            Set2(f, "mouthSmile", happy);
            Set2(f, "cheekSquint", happy * 0.6f);

            Set2(f, "browDown", anger);
            Set2(f, "mouthPress", anger * 0.7f);
            Set2(f, "eyeSquint", anger * 0.5f);

            Set2(f, "mouthFrown", sad);
            f["browInnerUp"] = sad;

            Set2(f, "eyeWide", surprise);
            Set2(f, "browOuterUp", surprise);
            f["jawOpen"] = surprise;

            Set2(f, "noseSneer", disgust);
            Set2(f, "mouthUpperUp", disgust * 0.8f);

            f["browInnerUp"] = System.Math.Max(f["browInnerUp"], fear);
            Set2(f, "eyeWide", System.Math.Max(f["eyeWideLeft"], fear));
            Set2(f, "mouthStretch", fear);

            frame = f;
            return true;
        }

        private static void Set2(BlendshapeFrame f, string name, float v)
        {
            f[name + "Left"] = v;
            f[name + "Right"] = v;
        }
    }
}
