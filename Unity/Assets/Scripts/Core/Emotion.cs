namespace TabuYuz.Core
{
    public enum Emotion
    {
        Happiness = 0,
        Anger = 1,
        Sadness = 2,
        Surprise = 3,
        Disgust = 4,
        Fear = 5
    }

    public static class EmotionInfo
    {
        public const int Count = 6;

        public static string TurkishName(Emotion e)
        {
            switch (e)
            {
                case Emotion.Happiness: return "Mutluluk";
                case Emotion.Anger: return "Öfke";
                case Emotion.Sadness: return "Üzüntü";
                case Emotion.Surprise: return "Şaşkınlık";
                case Emotion.Disgust: return "İğrenme";
                case Emotion.Fear: return "Korku";
                default: return e.ToString();
            }
        }
    }

    internal static class MathUtil
    {
        public static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }
    }
}
