using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace TabuYuz.Core
{
    /// <summary>
    /// Küçük, bağımlılıksız JSON okuyucu. Nesne -> Dictionary, dizi -> List, sayı -> double,
    /// metin -> string. Model dosyasındaki iç içe dizileri okumak için gerekli.
    /// </summary>
    public static class MiniJson
    {
        public static object Parse(string s)
        {
            int i = 0;
            object v = ParseValue(s, ref i);
            SkipWs(s, ref i);
            if (i != s.Length) throw new FormatException("JSON sonunda fazlalık var");
            return v;
        }

        private static object ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) throw new FormatException("JSON beklenmedik şekilde bitti");
            char c = s[i];
            if (c == '{') return ParseObject(s, ref i);
            if (c == '[') return ParseArray(s, ref i);
            if (c == '"') return ParseString(s, ref i);
            if (Match(s, i, "true")) { i += 4; return true; }
            if (Match(s, i, "false")) { i += 5; return false; }
            if (Match(s, i, "null")) { i += 4; return null; }
            return ParseNumber(s, ref i);
        }

        private static Dictionary<string, object> ParseObject(string s, ref int i)
        {
            var d = new Dictionary<string, object>();
            i++;
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return d; }
            while (true)
            {
                SkipWs(s, ref i);
                string key = ParseString(s, ref i);
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new FormatException("':' bekleniyordu");
                i++;
                d[key] = ParseValue(s, ref i);
                SkipWs(s, ref i);
                if (i >= s.Length) throw new FormatException("'}' bekleniyordu");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; return d; }
                throw new FormatException("',' veya '}' bekleniyordu");
            }
        }

        private static List<object> ParseArray(string s, ref int i)
        {
            var l = new List<object>();
            i++;
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return l; }
            while (true)
            {
                l.Add(ParseValue(s, ref i));
                SkipWs(s, ref i);
                if (i >= s.Length) throw new FormatException("']' bekleniyordu");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; return l; }
                throw new FormatException("',' veya ']' bekleniyordu");
            }
        }

        private static string ParseString(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '"') throw new FormatException("'\"' bekleniyordu");
            i++;
            var sb = new StringBuilder();
            while (i < s.Length && s[i] != '"')
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    i++;
                    char e = s[i];
                    if (e == 'n') sb.Append('\n');
                    else if (e == 't') sb.Append('\t');
                    else if (e == 'u' && i + 4 < s.Length)
                    {
                        sb.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16));
                        i += 4;
                    }
                    else sb.Append(e);
                }
                else sb.Append(s[i]);
                i++;
            }
            if (i >= s.Length) throw new FormatException("metin kapanmadı");
            i++;
            return sb.ToString();
        }

        private static double ParseNumber(string s, ref int i)
        {
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            double v;
            if (i == start || !double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                throw new FormatException("sayı okunamadı");
            return v;
        }

        private static bool Match(string s, int i, string word)
        {
            return string.CompareOrdinal(s, i, word, 0, word.Length) == 0;
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }
    }

    /// <summary>
    /// Veriden öğrenilmiş duygu modeli: her duygu için ayrı lojistik regresyon
    /// (skor = sigmoid(w · blendshape + b)). Girdi KALİBRE EDİLMİŞ blendshape'lerdir.
    /// Ağırlıklar Tools/analyze.py --export ile üretilen JSON dosyasından okunur.
    /// </summary>
    public sealed class LinearEmotionModel
    {
        private string[] _blendshapes;
        private Emotion[] _emotions;
        private float[][] _weights;
        private float[] _bias;

        public int FeatureCount { get { return _blendshapes.Length; } }

        public static bool TryLoad(string json, out LinearEmotionModel model)
        {
            model = null;
            if (string.IsNullOrEmpty(json)) return false;
            try
            {
                var root = (Dictionary<string, object>)MiniJson.Parse(json);
                var names = (List<object>)root["blendshapes"];
                var emos = (List<object>)root["emotions"];
                var w = (List<object>)root["W"];
                var b = (List<object>)root["b"];
                if (emos.Count != w.Count || emos.Count != b.Count) return false;

                var m = new LinearEmotionModel();
                m._blendshapes = new string[names.Count];
                for (int i = 0; i < names.Count; i++) m._blendshapes[i] = (string)names[i];

                m._emotions = new Emotion[emos.Count];
                m._weights = new float[emos.Count][];
                m._bias = new float[emos.Count];
                for (int k = 0; k < emos.Count; k++)
                {
                    Emotion e;
                    if (!Enum.TryParse((string)emos[k], true, out e)) return false;
                    m._emotions[k] = e;
                    var row = (List<object>)w[k];
                    if (row.Count != names.Count) return false;
                    m._weights[k] = new float[row.Count];
                    for (int i = 0; i < row.Count; i++) m._weights[k][i] = (float)(double)row[i];
                    m._bias[k] = (float)(double)b[k];
                }
                model = m;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public EmotionScores Score(BlendshapeFrame calibrated)
        {
            var x = new float[_blendshapes.Length];
            for (int i = 0; i < x.Length; i++) x[i] = calibrated[_blendshapes[i]];

            var s = new EmotionScores();
            for (int k = 0; k < _emotions.Length; k++)
            {
                float z = _bias[k];
                float[] w = _weights[k];
                for (int i = 0; i < x.Length; i++) z += w[i] * x[i];
                s[_emotions[k]] = Sigmoid(z);
            }
            return s;
        }

        private static float Sigmoid(float z)
        {
            if (z > 30f) z = 30f;
            if (z < -30f) z = -30f;
            return 1f / (1f + (float)Math.Exp(-z));
        }
    }
}
