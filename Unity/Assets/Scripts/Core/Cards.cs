using System;
using System.Collections.Generic;

namespace TabuYuz.Core
{
    public sealed class Card
    {
        public string Word;
        /// <summary>Anlatırken yüzde belirmesi yasak duygular.</summary>
        public Emotion[] Forbidden;
        /// <summary>Doluysa "Ters Yüz" kartı: bu duyguyu yüzünle göstermelisin (bonus).</summary>
        public Emotion? Required;

        public bool IsReverse { get { return Required.HasValue; } }

        public Card(string word, Emotion[] forbidden, Emotion? required = null)
        {
            Word = word;
            Forbidden = forbidden;
            Required = required;
        }
    }

    public sealed class CardDeck
    {
        private readonly List<Card> _cards;
        private readonly Random _rng;
        private List<Card> _queue = new List<Card>();
        private int _index;

        public CardDeck(IList<Card> cards, int seed)
        {
            _cards = new List<Card>(cards);
            _rng = new Random(seed);
            Reshuffle();
        }

        public Card Next()
        {
            if (_index >= _queue.Count) Reshuffle();
            return _queue[_index++];
        }

        private void Reshuffle()
        {
            Card last = _queue.Count > 0 ? _queue[_queue.Count - 1] : null;
            _queue = new List<Card>(_cards);
            for (int i = _queue.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                var t = _queue[i];
                _queue[i] = _queue[j];
                _queue[j] = t;
            }
            // Deste yeniden karışınca az önceki (belki yanmış) kart hemen geri gelmesin.
            if (_queue.Count > 1 && _queue[0] == last)
            {
                _queue[0] = _queue[_queue.Count - 1];
                _queue[_queue.Count - 1] = last;
            }
            _index = 0;
        }

        public static List<Card> DefaultTurkish()
        {
            var H = Emotion.Happiness;
            var A = Emotion.Anger;
            var S = Emotion.Sadness;
            var P = Emotion.Surprise;
            var D = Emotion.Disgust;
            var F = Emotion.Fear;
            return new List<Card>
            {
                new Card("Doğum günü", new[] { H, P }),
                new Card("Trafik sıkışıklığı", new[] { A, D }),
                new Card("Korku filmi", new[] { F, P }),
                new Card("Ayrılık", new[] { S }),
                new Card("Piyango çıkması", new[] { H, P }),
                new Card("Çürük süt", new[] { D }),
                new Card("Sınav sonucu", new[] { F, S }),
                new Card("Sürpriz parti", new[] { P, H }),
                new Card("Kayıp cüzdan", new[] { S, A }),
                new Card("Dişçi", new[] { F }),
                new Card("Uzun kuyruk", new[] { A }),
                new Card("Komik video", new[] { H }),
                new Card("Hamamböceği", new[] { D, F }),
                new Card("Kırık telefon ekranı", new[] { S, A }),
                new Card("Hediye açmak", new[] { H, P }),
                new Card("Spoiler yemek", new[] { A, S }),
                new Card("Asansörde mahsur kalmak", new[] { F }),
                new Card("Pis tuvalet", new[] { D }),
                // Ters Yüz kartları: doğal duygu yasak, zıttını yüzünle göstermelisin.
                new Card("Cenaze", new[] { S }, H),
                new Card("Düğün", new[] { H }, S),
                new Card("Maç kaybetmek", new[] { S, A }, H),
                new Card("Dondurma düşürmek", new[] { S }, H),
            };
        }
    }

    /// <summary>Türkçe harf, büyük/küçük harf ve noktalama farklarını yok sayarak karşılaştırır.</summary>
    public static class TextNormalizer
    {
        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (char c in s)
            {
                switch (c)
                {
                    case 'ç': case 'Ç': sb.Append('c'); break;
                    case 'ğ': case 'Ğ': sb.Append('g'); break;
                    case 'ı': case 'I': case 'İ': case 'i': sb.Append('i'); break;
                    case 'ö': case 'Ö': sb.Append('o'); break;
                    case 'ş': case 'Ş': sb.Append('s'); break;
                    case 'ü': case 'Ü': sb.Append('u'); break;
                    default:
                        if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
                        break;
                }
            }
            return sb.ToString();
        }

        public static bool Matches(string guess, string word)
        {
            return Normalize(guess) == Normalize(word) && Normalize(word).Length > 0;
        }
    }
}
