namespace TabuYuz.Core
{
    /// <summary>
    /// Blendshape değerlerinden duygu skoru üretir (açıklanabilir, kural tabanlı yöntem).
    /// Tezde ikinci bir yöntemle (CNN) karşılaştırılacak. Ağırlıklar gerçek kamerayla ayarlanmalı.
    /// </summary>
    public sealed class EmotionScorer
    {
        /// <summary>Duygu sırasıyla: Happiness, Anger, Sadness, Surprise, Disgust, Fear.</summary>
        public float[] Gain = { 1.5f, 2.0f, 2.0f, 1.6f, 2.0f, 1.8f };

        public EmotionScores Score(BlendshapeFrame f)
        {
            var s = new EmotionScores();

            float happy = 0.75f * Avg(f, "mouthSmileLeft", "mouthSmileRight")
                        + 0.25f * Avg(f, "cheekSquintLeft", "cheekSquintRight");

            float anger = 0.50f * Avg(f, "browDownLeft", "browDownRight")
                        + 0.20f * Avg(f, "mouthPressLeft", "mouthPressRight")
                        + 0.15f * Avg(f, "noseSneerLeft", "noseSneerRight")
                        + 0.15f * Avg(f, "eyeSquintLeft", "eyeSquintRight");

            float sad = 0.55f * Avg(f, "mouthFrownLeft", "mouthFrownRight")
                      + 0.45f * f["browInnerUp"];

            float surprise = 0.20f * f["browInnerUp"]
                           + 0.25f * Avg(f, "browOuterUpLeft", "browOuterUpRight")
                           + 0.30f * Avg(f, "eyeWideLeft", "eyeWideRight")
                           + 0.25f * f["jawOpen"];

            float disgust = 0.50f * Avg(f, "noseSneerLeft", "noseSneerRight")
                          + 0.30f * Avg(f, "mouthUpperUpLeft", "mouthUpperUpRight")
                          + 0.20f * Avg(f, "browDownLeft", "browDownRight");

            float fear = 0.35f * Avg(f, "eyeWideLeft", "eyeWideRight")
                       + 0.30f * f["browInnerUp"]
                       + 0.25f * Avg(f, "mouthStretchLeft", "mouthStretchRight")
                       + 0.10f * f["jawOpen"];

            s[Emotion.Happiness] = MathUtil.Clamp01(happy * Gain[0]);
            s[Emotion.Anger] = MathUtil.Clamp01(anger * Gain[1]);
            s[Emotion.Sadness] = MathUtil.Clamp01(sad * Gain[2]);
            s[Emotion.Surprise] = MathUtil.Clamp01(surprise * Gain[3]);
            s[Emotion.Disgust] = MathUtil.Clamp01(disgust * Gain[4]);
            s[Emotion.Fear] = MathUtil.Clamp01(fear * Gain[5]);
            return s;
        }

        private static float Avg(BlendshapeFrame f, string left, string right)
        {
            return (f[left] + f[right]) * 0.5f;
        }
    }
}
