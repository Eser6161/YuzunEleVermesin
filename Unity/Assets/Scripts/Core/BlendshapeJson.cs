using System.Globalization;

namespace TabuYuz.Core
{
    /// <summary>
    /// {"mouthSmileLeft":0.42,"jawOpen":0.1,...} biçimindeki düz JSON'u BlendshapeFrame'e çevirir.
    /// (Unity'nin JsonUtility'si sözlük okuyamadığı için küçük, bağımlılıksız bir ayrıştırıcı.)
    /// </summary>
    public static class BlendshapeJson
    {
        public static bool TryParse(string json, out BlendshapeFrame frame)
        {
            frame = null;
            if (string.IsNullOrEmpty(json)) return false;

            var f = new BlendshapeFrame();
            int i = 0;
            int n = json.Length;

            SkipWs(json, ref i);
            if (i >= n || json[i] != '{') return false;
            i++;

            while (true)
            {
                SkipWs(json, ref i);
                if (i >= n) return false;
                if (json[i] == '}') break;
                if (json[i] == ',') { i++; continue; }
                if (json[i] != '"') return false;

                int start = ++i;
                while (i < n && json[i] != '"') i++;
                if (i >= n) return false;
                string name = json.Substring(start, i - start);
                i++;

                SkipWs(json, ref i);
                if (i >= n || json[i] != ':') return false;
                i++;
                SkipWs(json, ref i);

                int numStart = i;
                while (i < n && json[i] != ',' && json[i] != '}' && !char.IsWhiteSpace(json[i])) i++;
                float value;
                if (!float.TryParse(json.Substring(numStart, i - numStart), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                    return false;
                f[name] = value;
            }

            frame = f;
            return true;
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }
    }
}
