using System;
using System.Collections.Generic;
using System.Text;

namespace TabuYuz.Core
{
    /// <summary>
    /// Kart paketini düz metin dosyası olarak okur/yazar. Her satır bir kart:
    ///   Kelime | Yasak duygu, Yasak duygu
    ///   Kelime | Yasak duygu | Gösterilmesi gereken duygu   (Ters Yüz kartı)
    /// '#' ile başlayan satırlar yorumdur. Duygu adları Türkçe ya da İngilizce yazılabilir.
    /// </summary>
    public static class CardFile
    {
        public static bool TryParseEmotion(string text, out Emotion e)
        {
            e = Emotion.Happiness;
            switch (TextNormalizer.Normalize(text))
            {
                case "mutluluk": case "mutlu": case "happiness": case "happy": e = Emotion.Happiness; return true;
                case "ofke": case "sinir": case "anger": case "angry": e = Emotion.Anger; return true;
                case "uzuntu": case "uzgun": case "sadness": case "sad": e = Emotion.Sadness; return true;
                case "saskinlik": case "saskin": case "surprise": case "surprised": e = Emotion.Surprise; return true;
                case "igrenme": case "igrenc": case "disgust": e = Emotion.Disgust; return true;
                case "korku": case "fear": case "scared": e = Emotion.Fear; return true;
            }
            return false;
        }

        /// <summary>Geçerli satırları kart yapar, hatalı satırları (satır numarasıyla) errors'a yazar.</summary>
        public static List<Card> Parse(string text, List<string> errors)
        {
            var cards = new List<Card>();
            var seen = new HashSet<string>();
            if (text == null) return cards;
            string[] lines = text.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string[] parts = line.Split('|');
                string word = parts[0].Trim();
                if (parts.Length < 2 || word.Length == 0)
                {
                    Err(errors, i, "Biçim: Kelime | Yasak duygu, Yasak duygu");
                    continue;
                }
                if (parts.Length > 3) { Err(errors, i, "En fazla 3 bölüm olabilir"); continue; }

                var forbidden = new List<Emotion>();
                bool bad = false;
                foreach (string name in parts[1].Split(','))
                {
                    if (name.Trim().Length == 0) continue;
                    Emotion e;
                    if (!TryParseEmotion(name, out e)) { Err(errors, i, "Bilinmeyen duygu: " + name.Trim()); bad = true; break; }
                    if (!forbidden.Contains(e)) forbidden.Add(e);
                }
                if (bad) continue;
                if (forbidden.Count == 0) { Err(errors, i, "En az bir yasak duygu gerekli"); continue; }

                Emotion? required = null;
                if (parts.Length == 3 && parts[2].Trim().Length > 0)
                {
                    Emotion r;
                    if (!TryParseEmotion(parts[2], out r)) { Err(errors, i, "Bilinmeyen duygu: " + parts[2].Trim()); continue; }
                    if (forbidden.Contains(r)) { Err(errors, i, "İstenen duygu aynı zamanda yasak olamaz"); continue; }
                    required = r;
                }

                if (!seen.Add(TextNormalizer.Normalize(word))) { Err(errors, i, "Aynı kelime iki kez var: " + word); continue; }
                cards.Add(new Card(word, forbidden.ToArray(), required));
            }
            return cards;
        }

        private static void Err(List<string> errors, int lineIndex, string msg)
        {
            if (errors != null) errors.Add("Satır " + (lineIndex + 1) + ": " + msg);
        }

        public static string Serialize(IList<Card> cards)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Yüzün Ele Vermesin - kart paketi");
            sb.AppendLine("# Biçim: Kelime | Yasak duygu, Yasak duygu | (Ters Yüz ise) göstermen gereken duygu");
            sb.AppendLine("# Duygular: Mutluluk, Öfke, Üzüntü, Şaşkınlık, İğrenme, Korku");
            foreach (var c in cards)
            {
                sb.Append(c.Word).Append(" | ");
                for (int i = 0; i < c.Forbidden.Length; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(EmotionInfo.TurkishName(c.Forbidden[i]));
                }
                if (c.Required.HasValue) sb.Append(" | ").Append(EmotionInfo.TurkishName(c.Required.Value));
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
