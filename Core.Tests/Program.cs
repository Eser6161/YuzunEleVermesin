using System;
using System.Collections.Generic;
using TabuYuz.Core;

internal static class Program
{
    private static int _fails;
    private static int _checks;

    private static void Check(bool ok, string name)
    {
        _checks++;
        if (!ok)
        {
            _fails++;
            Console.WriteLine("FAIL: " + name);
        }
    }

    private static BlendshapeFrame Frame(params object[] kv)
    {
        var f = new BlendshapeFrame();
        for (int i = 0; i < kv.Length; i += 2) f[(string)kv[i]] = Convert.ToSingle(kv[i + 1]);
        return f;
    }

    private static EmotionScores Scores(Emotion e, float v)
    {
        var s = new EmotionScores();
        s[e] = v;
        return s;
    }

    private static int Main()
    {
        TestNormalizer();
        TestScorer();
        TestCalibration();
        TestDetector();
        TestSession();
        TestDeck();
        TestJson();
        TestUdp();
        TestModel();
        TestMouth();
        TestMovement();
        TestAvatar();
        TestBody();
        TestBodyRules();
        TestPose3D();
        TestCardFile();
        TestTalkBurnsCard();
        Console.WriteLine(_checks + " kontrol, " + _fails + " hata.");
        return _fails == 0 ? 0 : 1;
    }

    private static void TestNormalizer()
    {
        Check(TextNormalizer.Matches("curuk SUT!", "Çürük süt"), "normalizer: Türkçe harf ve noktalama");
        Check(TextNormalizer.Matches("ISTANBUL", "İstanbul"), "normalizer: I/İ");
        Check(!TextNormalizer.Matches("", ""), "normalizer: boş tahmin eşleşmez");
        Check(!TextNormalizer.Matches("süt", "Çürük süt"), "normalizer: kısmi eşleşme sayılmaz");
    }

    private static void TestScorer()
    {
        var scorer = new EmotionScorer();
        var neutral = scorer.Score(new BlendshapeFrame());
        bool allZero = true;
        foreach (Emotion e in Enum.GetValues(typeof(Emotion))) if (neutral[e] > 0.01f) allZero = false;
        Check(allZero, "scorer: nötr yüz = tüm skorlar 0");

        var smile = scorer.Score(Frame("mouthSmileLeft", 0.8, "mouthSmileRight", 0.8, "cheekSquintLeft", 0.5, "cheekSquintRight", 0.5));
        Check(smile[Emotion.Happiness] > 0.9f, "scorer: gülümseme mutluluğu yükseltir");
        Check(smile[Emotion.Anger] < 0.1f && smile[Emotion.Sadness] < 0.1f, "scorer: gülümseme öfke/üzüntü vermez");

        var angry = scorer.Score(Frame("browDownLeft", 0.7, "browDownRight", 0.7, "mouthPressLeft", 0.5, "mouthPressRight", 0.5,
            "eyeSquintLeft", 0.4, "eyeSquintRight", 0.4, "noseSneerLeft", 0.3, "noseSneerRight", 0.3));
        Check(angry[Emotion.Anger] > 0.6f, "scorer: kaş çatma öfkeyi yükseltir");
        Check(angry[Emotion.Happiness] < 0.1f, "scorer: öfkeli yüz mutluluk vermez");
    }

    private static void TestCalibration()
    {
        var scorer = new EmotionScorer();
        var cal = new Calibration();
        for (int i = 0; i < 30; i++)
            cal.AddNeutralFrame(Frame("mouthSmileLeft", 0.4, "mouthSmileRight", 0.4));
        cal.Finish();
        Check(cal.IsReady, "calibration: hazır");

        var same = scorer.Score(cal.Apply(Frame("mouthSmileLeft", 0.4, "mouthSmileRight", 0.4)));
        Check(same[Emotion.Happiness] < 0.05f, "calibration: doğal gülümseyen yüz nötr sayılır");
        var big = scorer.Score(cal.Apply(Frame("mouthSmileLeft", 0.9, "mouthSmileRight", 0.9)));
        Check(big[Emotion.Happiness] > 0.45f, "calibration: tabanın üstündeki gülümseme yakalanır");

        var uncal = scorer.Score(Frame("mouthSmileLeft", 0.4, "mouthSmileRight", 0.4));
        Check(uncal[Emotion.Happiness] > 0.4f, "calibration: kalibrasyonsuz haksız ceza riski (kontrol)");
    }

    private static int RunDetector(PenaltyDetector d, EmotionScores s, double from, double to, double fps)
    {
        int beeps = 0;
        Action<Emotion> h = e => beeps++;
        d.Beep += h;
        for (double t = from; t <= to + 1e-9; t += 1.0 / fps) d.Update(t, s);
        d.Beep -= h;
        return beeps;
    }

    private static void TestDetector()
    {
        var card = new Card("Ayrılık", new[] { Emotion.Sadness });

        var d1 = new PenaltyDetector();
        d1.SetCard(card);
        Check(RunDetector(d1, Scores(Emotion.Sadness, 0.8f), 0, 0.3, 30) == 0, "detector: 0.3 sn'de BİİP yok");

        var d2 = new PenaltyDetector();
        d2.SetCard(card);
        Check(RunDetector(d2, Scores(Emotion.Sadness, 0.8f), 0, 0.7, 30) == 1, "detector: 0.5 sn sonra 1 BİİP");

        var d3 = new PenaltyDetector();
        d3.SetCard(card);
        Check(RunDetector(d3, Scores(Emotion.Sadness, 0.8f), 0, 3.1, 30) == 2, "detector: bekleme süresi ile 3.1 sn'de 2 BİİP");

        var d4 = new PenaltyDetector();
        d4.SetCard(card);
        int b = RunDetector(d4, Scores(Emotion.Sadness, 0.8f), 0, 0.2, 30);
        b += RunDetector(d4, new EmotionScores(), 0.2, 2.0, 30);
        Check(b == 0, "detector: kısa sıçrama ceza sayılmaz");

        var d5 = new PenaltyDetector();
        d5.SetCard(card);
        Check(RunDetector(d5, Scores(Emotion.Anger, 1.0f), 0, 2.0, 30) == 0, "detector: yasak olmayan duygu ceza vermez");

        var d6 = new PenaltyDetector();
        d6.SetCard(card);
        RunDetector(d6, Scores(Emotion.Sadness, 0.45f), 0, 1.0, 30);
        Check(d6.Exposure > 0.9f, "detector: Ele Verme Barı eşikte dolar");
        RunDetector(d6, new EmotionScores(), 1.0, 3.0, 30);
        Check(d6.Exposure < 0.05f, "detector: Ele Verme Barı sakinleşince düşer");

        var rev = new Card("Cenaze", new[] { Emotion.Sadness }, Emotion.Happiness);
        var d7 = new PenaltyDetector();
        d7.SetCard(rev);
        int bonus = 0;
        d7.RequiredHeld += () => bonus++;
        var happy = Scores(Emotion.Happiness, 0.8f);
        for (double t = 0; t <= 2.0; t += 1.0 / 30) d7.Update(t, happy);
        Check(bonus == 1, "detector: Ters Yüz bonusu kartta bir kez verilir");
    }

    private static GameSession NewSession(out List<GameEvent> log, int turnsPerPlayer = 1)
    {
        var players = new List<Player>
        {
            new Player("Ali", 0), new Player("Ayşe", 0),
            new Player("Can", 1), new Player("Deniz", 1),
        };
        var deck = new CardDeck(new List<Card> { new Card("Ayrılık", new[] { Emotion.Sadness }) }, 1);
        var session = new GameSession(players, new GameConfig { TurnsPerPlayer = turnsPerPlayer }, deck);
        var events = new List<GameEvent>();
        session.Event += e => events.Add(e);
        log = events;
        return session;
    }

    private static void TestSession()
    {
        List<GameEvent> log;
        var s = NewSession(out log);
        s.StartGame();
        var order = new List<string>();
        for (int i = 0; i < 4; i++)
        {
            order.Add(s.Explainer.Name);
            s.BeginTurn();
            s.Tick(61);
            s.NextTurn();
        }
        Check(string.Join(",", order) == "Ali,Can,Ayşe,Deniz", "session: sıra takımlar arasında dönüyor");
        Check(s.Phase == GamePhase.GameOver, "session: tüm turlardan sonra oyun biter");

        s = NewSession(out log);
        s.StartGame();
        s.BeginTurn();
        s.MarkCorrect();
        Check(s.TeamScores[0] == 10, "session: doğru tahmin +10 anlatıcının takımına");
        s.ApplyBeep(Emotion.Sadness);
        Check(s.TeamScores[0] == 7, "session: BİİP -3");
        s.Pass();
        Check(s.TeamScores[0] == 5, "session: pas -2");

        s = NewSession(out log);
        s.StartGame();
        s.BeginTurn();
        s.ApplyBeep(Emotion.Sadness);
        s.ApplyBeep(Emotion.Sadness);
        s.ApplyBeep(Emotion.Sadness);
        bool burned = log.Exists(e => e.Kind == GameEventKind.CardBurned);
        Check(burned && s.BeepsOnCard == 0 && s.TeamScores[0] == -9, "session: 3. BİİP'te kart yanar ve yeni kart gelir");

        s = NewSession(out log);
        s.StartGame();
        s.BeginTurn();
        Check(!s.SubmitGuess("yanlış"), "session: yanlış tahmin kabul edilmez");
        Check(s.SubmitGuess("AYRILIK"), "session: doğru yazılan tahmin kabul edilir");
        Check(s.TeamScores[0] == 10, "session: tahminle puan yazılır");

        s = NewSession(out log);
        s.StartGame();
        s.MarkCorrect();
        s.ApplyBeep(Emotion.Sadness);
        Check(s.TeamScores[0] == 0, "session: tur başlamadan gelen komutlar yok sayılır");

        s = NewSession(out log, 2);
        Check(s.TotalTurns == 0, "session: StartGame öncesi sıra boş");
        s.StartGame();
        Check(s.TotalTurns == 8, "session: TurnsPerPlayer=2 ile 8 tur");
    }

    private static int RunMouth(Func<double, float> signal, double seconds, out MouthMovementDetector d)
    {
        d = new MouthMovementDetector();
        int events = 0;
        d.Talking += () => events++;
        for (double t = 0; t <= seconds; t += 1.0 / 30) d.Update(t, signal(t), signal(t));
        return events;
    }

    /// <summary>Gerçek mimik kayıtlarında (varsa) konuşma alarmı çıkmamalı. Kayıt yoksa atlanır.</summary>
    private static void TestMouthOnRecordings()
    {
        string dir = null;
        for (var d = new System.IO.DirectoryInfo(AppContext.BaseDirectory); d != null && dir == null; d = d.Parent)
        {
            string c = System.IO.Path.Combine(d.FullName, "Tools", "data");
            if (System.IO.Directory.Exists(c)) dir = c;
        }
        if (dir == null) { Console.WriteLine("(mimik kaydı yok, kayıt testi atlandı)"); return; }

        var inv = System.Globalization.CultureInfo.InvariantCulture;
        int alarms = 0, clear = 0, frames = 0;
        foreach (var file in System.IO.Directory.GetFiles(dir, "*.csv"))
        {
            var lines = System.IO.File.ReadAllLines(file);
            var head = new List<string>(lines[0].Split(','));
            int jaw = head.IndexOf("jawOpen"), fun = head.IndexOf("mouthFunnel"), puc = head.IndexOf("mouthPucker");
            var det = new MouthMovementDetector();
            det.Talking += () => alarms++;
            string seg = null;
            for (int i = 1; i < lines.Length; i++)
            {
                var p = lines[i].Split(',');
                if (p.Length < head.Count) continue;
                if (p[1] + p[2] != seg) { seg = p[1] + p[2]; det.Reset(); }
                var f = new BlendshapeFrame();
                f["jawOpen"] = float.Parse(p[jaw], inv);
                f["mouthFunnel"] = float.Parse(p[fun], inv);
                f["mouthPucker"] = float.Parse(p[puc], inv);
                det.Update(double.Parse(p[3], inv), f);
                if (det.IsClearlyTalking) clear++;
                frames++;
            }
        }
        Check(alarms == 0, "ağız: mimik kayıtlarında konuşma alarmı yok (" + alarms + ")");
        Check(clear == 0, "ağız: mimik kayıtlarında tahmin anı kontrolü tetiklenmez (" + clear + "/" + frames + " kare)");
    }

    private static void TestMouth()
    {
        MouthMovementDetector d;
        Check(RunMouth(t => 0.02f, 4, out d) == 0, "ağız: kapalı ağız konuşma değil");
        Check(RunMouth(t => 0.35f + 0.3f * (float)Math.Sin(2 * Math.PI * 4 * t), 3, out d) >= 1, "ağız: 4 Hz aç-kapa konuşma sayılır");
        Check(RunMouth(t => 0.35f + 0.3f * (float)Math.Sin(2 * Math.PI * 0.4 * t), 6, out d) == 0, "ağız: yavaş esneme konuşma değil");
        Check(RunMouth(t => 0.05f + 0.02f * (float)Math.Sin(2 * Math.PI * 4 * t), 4, out d) == 0, "ağız: çok küçük titreme konuşma değil");
        Check(RunMouth(t => t < 0.5 ? 0.6f : 0.05f, 4, out d) == 0, "ağız: tek seferlik ağız açma konuşma değil");

        Func<double, double, float> bump = (t, at) => (float)Math.Exp(-Math.Pow((t - at) / 0.06, 2));
        Check(RunMouth(t => 0.02f + 0.1f * (bump(t, 1.0) + bump(t, 1.25)), 4, out d) == 1, "ağız: iki heceli kısa kelime bir kez yakalanır");
        Check(RunMouth(t => 0.02f + 0.06f * (bump(t, 1.0) + bump(t, 1.2) + bump(t, 1.4) + bump(t, 1.6)), 4, out d) == 1, "ağız: ağzını az oynatarak konuşma yakalanır");
        Check(RunMouth(t => 0.02f + 0.5f * bump(t, 1.0), 4, out d) == 0, "ağız: tek kısa açılış konuşma değil");
        TestMouthOnRecordings();

        int ev = RunMouth(t => 0.35f + 0.3f * (float)Math.Sin(2 * Math.PI * 4 * t), 2.2, out d);
        Check(ev == 1, "ağız: bekleme süresi içinde tekrar BİİP yok");

        var f = new BlendshapeFrame();
        f["jawOpen"] = 0.4f;
        f["mouthFunnel"] = 0.2f;
        var det = new MouthMovementDetector();
        det.Update(0, f);
        Check(det.Cycles == 0, "ağız: BlendshapeFrame ile güncelleme çalışır");
    }

    private static bool Same(byte[] a, byte[] b)
    {
        return a[0] == b[0] && a[1] == b[1] && a[2] == b[2];
    }

    private static AvatarRenderer RenderFace(BlendshapeFrame f)
    {
        var s = new FaceAvatarState();
        s.Update(0, f);
        var r = new AvatarRenderer(200);
        r.Render(s);
        return r;
    }

    private static byte[] PixelAtFace(AvatarRenderer r, float x, float y)
    {
        float px, py;
        r.FacePointToPixel(x, y, out px, out py);
        return r.GetPixel((int)px, (int)py);
    }

    /// <summary>Verilen sütunda dudak renginin en üst satırı (y alttan).</summary>
    private static int TopLipRow(AvatarRenderer r, float faceX)
    {
        float px, py;
        r.FacePointToPixel(faceX, 0f, out px, out py);
        int top = -1;
        for (int y = 0; y < r.Size / 2; y++)
            if (Same(r.GetPixel((int)px, y), AvatarRenderer.Lip)) top = y;
        return top;
    }

    private static void TestAvatar()
    {
        var neutral = RenderFace(new BlendshapeFrame());
        Check(Same(PixelAtFace(neutral, 0.6f, -0.1f), AvatarRenderer.Skin), "avatar: kafa ten rengi");
        Check(Same(PixelAtFace(neutral, 0.33f, 0.2f), AvatarRenderer.Pupil), "avatar: açık gözde göz bebeği");
        Check(Same(PixelAtFace(neutral, 0.2f, 0.2f), AvatarRenderer.EyeWhite), "avatar: göz akı");
        Check(!Same(PixelAtFace(neutral, 0f, -0.6f), AvatarRenderer.MouthInside), "avatar: kapalı ağız içi görünmez");

        var open = new BlendshapeFrame();
        open["jawOpen"] = 0.8f;
        Check(Same(PixelAtFace(RenderFace(open), 0f, -0.6f), AvatarRenderer.MouthInside), "avatar: çene açılınca ağız içi görünür");

        var blink = new BlendshapeFrame();
        blink["eyeBlinkLeft"] = 1f;
        var b = RenderFace(blink);
        Check(!Same(PixelAtFace(b, 0.33f, 0.2f), AvatarRenderer.Pupil) && Same(PixelAtFace(b, -0.33f, 0.2f), AvatarRenderer.Pupil),
              "avatar: tek göz kırpma sadece o gözü kapatır");

        var smile = new BlendshapeFrame();
        smile["mouthSmileLeft"] = 0.9f;
        smile["mouthSmileRight"] = 0.9f;
        int neutralCorner = TopLipRow(neutral, 0.24f);
        int smileCorner = TopLipRow(RenderFace(smile), 0.26f);
        Check(smileCorner > neutralCorner + 3, "avatar: gülümsemede ağız köşeleri yukarı kalkar");

        var frown = new BlendshapeFrame();
        frown["mouthFrownLeft"] = 0.9f;
        frown["mouthFrownRight"] = 0.9f;
        Check(TopLipRow(RenderFace(frown), 0.24f) < neutralCorner - 3, "avatar: somurtmada ağız köşeleri iner");

        var browUp = new BlendshapeFrame();
        browUp["browInnerUp"] = 1f;
        browUp["browOuterUpLeft"] = 1f;
        browUp["browOuterUpRight"] = 1f;
        Check(Same(PixelAtFace(RenderFace(browUp), 0.3f, 0.52f), AvatarRenderer.Brow)
              && !Same(PixelAtFace(neutral, 0.3f, 0.52f), AvatarRenderer.Brow), "avatar: kaşlar kalkar");

        var st = new FaceAvatarState();
        st.Update(0, new BlendshapeFrame());
        var step = new BlendshapeFrame();
        step["jawOpen"] = 1f;
        st.Update(1.0 / 30, step);
        float mid = st.V[FaceAvatarState.MouthOpen];
        Check(mid > 0.1f && mid < 1f, "avatar: yumuşatma ani sıçramayı kademeli yapar");

        // Görsel kontrol: birkaç ifadeyi yan yana PNG olarak kaydet.
        var frames = new List<BlendshapeFrame>();
        frames.Add(new BlendshapeFrame());
        frames.Add(smile);
        var sad = new BlendshapeFrame();
        sad["mouthFrownLeft"] = 0.7f; sad["mouthFrownRight"] = 0.7f; sad["browInnerUp"] = 0.8f; sad["mouthShrugLower"] = 0.6f;
        frames.Add(sad);
        var surprise = new BlendshapeFrame();
        surprise["jawOpen"] = 0.7f; surprise["browInnerUp"] = 0.9f; surprise["browOuterUpLeft"] = 0.9f; surprise["browOuterUpRight"] = 0.9f;
        surprise["eyeWideLeft"] = 0.8f; surprise["eyeWideRight"] = 0.8f;
        frames.Add(surprise);
        var angry = new BlendshapeFrame();
        angry["browDownLeft"] = 0.9f; angry["browDownRight"] = 0.9f; angry["mouthPressLeft"] = 0.6f; angry["eyeSquintLeft"] = 0.5f; angry["eyeSquintRight"] = 0.5f;
        frames.Add(angry);
        var disgust = new BlendshapeFrame();
        disgust["noseSneerLeft"] = 0.9f; disgust["noseSneerRight"] = 0.9f; disgust["mouthUpperUpLeft"] = 0.6f; disgust["browDownLeft"] = 0.4f; disgust["browDownRight"] = 0.4f;
        frames.Add(disgust);
        var tilt = new BlendshapeFrame();
        tilt["eyeBlinkLeft"] = 1f; tilt["mouthPucker"] = 0.9f; tilt["headRoll"] = 15f; tilt["headYaw"] = 20f;
        frames.Add(tilt);

        string outPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Tools", "avatar_preview.png"));
        PngWriter.WriteStrip(outPath, frames.ConvertAll(RenderFace));
        Check(System.IO.File.Exists(outPath), "avatar: önizleme PNG yazıldı");
    }

    // ---------- Vücut + eller ----------

    /// <summary>Köprünün göndereceği gibi bir paket üretir (görüntü koordinatı, y aşağı).</summary>
    private static BlendshapeFrame BodyPacket(float[,] pts, float[,] leftHand, float[,] rightHand)
    {
        var f = new BlendshapeFrame();
        for (int i = 0; i < PoseFrame.Count; i++)
        {
            f["p" + i + "x"] = pts[i, 0];
            f["p" + i + "y"] = pts[i, 1];
            f["p" + i + "v"] = pts[i, 2];
        }
        if (leftHand != null)
            for (int i = 0; i < 21; i++) { f["lh" + i + "x"] = leftHand[i, 0]; f["lh" + i + "y"] = leftHand[i, 1]; }
        if (rightHand != null)
            for (int i = 0; i < 21; i++) { f["rh" + i + "x"] = rightHand[i, 0]; f["rh" + i + "y"] = rightHand[i, 1]; }
        return f;
    }

    private static float[,] BasePose()
    {
        var p = new float[PoseFrame.Count, 3];
        for (int i = 0; i < PoseFrame.Count; i++) { p[i, 0] = 0.5f; p[i, 1] = 1.2f; p[i, 2] = 0.1f; } // görünmez
        Action<int, float, float> set = (i, x, y) => { p[i, 0] = x; p[i, 1] = y; p[i, 2] = 0.99f; };
        // Masada oturan, web kamerasına bakan birinin yaklaşık oranları.
        set(PoseFrame.Nose, 0.5f, 0.42f);
        set(PoseFrame.LeftEar, 0.44f, 0.40f);
        set(PoseFrame.RightEar, 0.56f, 0.40f);
        set(PoseFrame.LeftShoulder, 0.36f, 0.62f);
        set(PoseFrame.RightShoulder, 0.64f, 0.62f);
        set(PoseFrame.LeftElbow, 0.31f, 0.82f);
        set(PoseFrame.RightElbow, 0.69f, 0.82f);
        set(PoseFrame.LeftWrist, 0.30f, 0.98f);
        set(PoseFrame.RightWrist, 0.70f, 0.98f);
        return p;
    }

    /// <summary>Bilekten açılan beş parmaklı sentetik el. angleDeg: parmakların yönü (90 = yukarı).</summary>
    private static float[,] MakeHand(float wx, float wy, float angleDeg, float size)
    {
        var h = new float[21, 2];
        h[0, 0] = wx; h[0, 1] = wy;
        for (int finger = 0; finger < 5; finger++)
        {
            double a = (angleDeg + (finger - 2) * 18) * Math.PI / 180.0;
            float len = finger == 0 ? 0.75f : 1f;
            for (int k = 1; k <= 4; k++)
            {
                float d = size * len * (0.35f + 0.2f * k);
                h[1 + finger * 4 + k - 1, 0] = wx + (float)Math.Cos(a) * d;
                h[1 + finger * 4 + k - 1, 1] = wy - (float)Math.Sin(a) * d; // görüntüde y aşağı
            }
        }
        return h;
    }

    private static int CountColor(AvatarRenderer r, byte[] c, int x0, int y0, int x1, int y1)
    {
        int n = 0;
        for (int y = Math.Max(0, y0); y < Math.Min(r.Size, y1); y++)
            for (int x = Math.Max(0, x0); x < Math.Min(r.Size, x1); x++)
                if (Same(r.GetPixel(x, y), c)) n++;
        return n;
    }

    private static AvatarRenderer RenderBodyFrom(BlendshapeFrame packet)
    {
        PoseFrame pose;
        PoseFrame.TryFromFrame(packet, out pose);
        var s = new FaceAvatarState();
        s.Update(0, packet);
        var r = new AvatarRenderer(200);
        r.RenderBody(s, pose);
        return r;
    }

    private static void TestBody()
    {
        PoseFrame none;
        Check(!PoseFrame.TryFromFrame(new BlendshapeFrame(), out none), "vücut: pakette vücut yoksa okunmaz");

        var down = BodyPacket(BasePose(), null, null);
        PoseFrame p;
        Check(PoseFrame.TryFromFrame(down, out p) && Math.Abs(p.X[PoseFrame.LeftShoulder] - 0.36f) < 1e-5f
              && !p.HasHand[0] && !p.HasHand[1], "vücut: noktalar okunur, el yoksa el yok");

        var waveHand = MakeHand(0.76f, 0.3f, 80f, 0.09f);
        var wavePose = BasePose();
        wavePose[PoseFrame.RightElbow, 0] = 0.73f; wavePose[PoseFrame.RightElbow, 1] = 0.47f;
        wavePose[PoseFrame.RightWrist, 0] = 0.76f; wavePose[PoseFrame.RightWrist, 1] = 0.3f;
        var wave = BodyPacket(wavePose, null, waveHand);
        wave["mouthSmileLeft"] = 0.8f; wave["mouthSmileRight"] = 0.8f;
        Check(PoseFrame.TryFromFrame(wave, out p) && p.HasHand[1] && !p.HasHand[0]
              && Math.Abs(p.HandX[1][8] - waveHand[8, 0]) < 1e-5f, "vücut: sağ bilekteki el ve parmak noktaları okunur");

        var rDown = RenderBodyFrom(down);
        Check(Same(rDown.GetPixel(100, 40), AvatarRenderer.Shirt), "vücut: gövde gömlek renginde");
        Check(rDown.LastFaceY > 72 + 10 && rDown.LastFaceScale > 5f, "vücut: kafa omuzların üstünde çizilir");
        Check(Same(rDown.GetPixel((int)rDown.LastFaceX, (int)(rDown.LastFaceY - 0.6f * rDown.LastFaceScale)), AvatarRenderer.Skin),
              "vücut: yüz kafanın yerinde çizilir");

        var rWave = RenderBodyFrom(wave);
        int skinUpRightDown = CountColor(rDown, AvatarRenderer.Skin, 130, 110, 200, 200);
        int skinUpRightWave = CountColor(rWave, AvatarRenderer.Skin, 130, 110, 200, 200);
        Check(skinUpRightWave > skinUpRightDown + 150, "vücut: kalkan kol ve parmaklar yukarıda görünür");

        var faceOnly = new BlendshapeFrame();
        var rf = RenderBodyFrom(faceOnly);
        Check(Same(rf.GetPixel(100, 100), AvatarRenderer.Skin) && !Same(rf.GetPixel(100, 20), AvatarRenderer.Shirt),
              "vücut: vücut yoksa sadece büyük yüz çizilir");

        var mirrored = new AvatarRenderer(200) { Mirror = false };
        PoseFrame wp;
        PoseFrame.TryFromFrame(wave, out wp);
        mirrored.RenderBody(new FaceAvatarState(), wp);
        int skinUpLeftMirror = CountColor(mirrored, AvatarRenderer.Skin, 0, 110, 70, 200);
        Check(skinUpLeftMirror > 150, "vücut: Mirror=false sağ-solu çevirir");

        // Görsel kontrol.
        var thinkPose = BasePose();
        thinkPose[PoseFrame.LeftElbow, 0] = 0.33f; thinkPose[PoseFrame.LeftElbow, 1] = 0.76f;
        thinkPose[PoseFrame.LeftWrist, 0] = 0.43f; thinkPose[PoseFrame.LeftWrist, 1] = 0.5f;
        thinkPose[PoseFrame.RightElbow, 0] = 0.67f; thinkPose[PoseFrame.RightElbow, 1] = 0.76f;
        thinkPose[PoseFrame.RightWrist, 0] = 0.57f; thinkPose[PoseFrame.RightWrist, 1] = 0.5f;
        var think = BodyPacket(thinkPose, MakeHand(0.43f, 0.5f, 75f, 0.06f), MakeHand(0.57f, 0.5f, 105f, 0.06f));
        think["jawOpen"] = 0.7f; think["eyeWideLeft"] = 0.8f; think["eyeWideRight"] = 0.8f; think["browInnerUp"] = 0.9f;

        var shrugPose = BasePose();
        shrugPose[PoseFrame.LeftElbow, 0] = 0.25f; shrugPose[PoseFrame.LeftElbow, 1] = 0.76f;
        shrugPose[PoseFrame.LeftWrist, 0] = 0.15f; shrugPose[PoseFrame.LeftWrist, 1] = 0.64f;
        shrugPose[PoseFrame.RightElbow, 0] = 0.75f; shrugPose[PoseFrame.RightElbow, 1] = 0.76f;
        shrugPose[PoseFrame.RightWrist, 0] = 0.85f; shrugPose[PoseFrame.RightWrist, 1] = 0.64f;
        var shrug = BodyPacket(shrugPose, MakeHand(0.15f, 0.64f, 150f, 0.06f), MakeHand(0.85f, 0.64f, 30f, 0.06f));
        shrug["mouthFrownLeft"] = 0.7f; shrug["mouthFrownRight"] = 0.7f; shrug["browInnerUp"] = 0.7f;

        string outPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Tools", "avatar_body_preview.png"));
        PngWriter.WriteStrip(outPath, new List<AvatarRenderer> { rDown, rWave, RenderBodyFrom(think), RenderBodyFrom(shrug), rf });
        Check(System.IO.File.Exists(outPath), "vücut: önizleme PNG yazıldı");
    }

    private static void TestPose3D()
    {
        AvatarPose3D a;
        Check(!AvatarPose3D.TryFrom(null, true, out a), "3B poz: veri yoksa false");

        PoseFrame none = new PoseFrame();
        none.Set(PoseFrame.LeftShoulder, 0.4f, 0.6f, 0.1f);
        none.Set(PoseFrame.RightShoulder, 0.6f, 0.6f, 0.1f);
        Check(!AvatarPose3D.TryFrom(none, true, out a), "3B poz: omuz görünmüyorsa false");

        PoseFrame p;
        PoseFrame.TryFromFrame(BodyPacket(BasePose(), null, null), out p);
        Check(AvatarPose3D.TryFrom(p, true, out a) && a.FromBody, "3B poz: omuzlar görünürse üretilir");
        Check(Math.Abs(a.Shoulder[0].X + 0.5f) < 1e-3f && Math.Abs(a.Shoulder[1].X - 0.5f) < 1e-3f
              && Math.Abs(a.Shoulder[0].Y) < 1e-3f, "3B poz: omuz genişliği 1, orijin omuz ortası");
        Check(a.HasWrist[0] && a.Wrist[0].Y < -1f && a.Elbow[0].Y < 0f && a.Elbow[0].Y > a.Wrist[0].Y, "3B poz: kollar aşağıda, dirsek bileğin üstünde");
        Check(a.Head.Y > 0.5f && Math.Abs(a.Head.X) < 1e-3f && a.HeadRadius >= 0.4f && a.HeadRadius <= 0.62f, "3B poz: kafa omuzların üstünde ve ortada");

        AvatarPose3D m;
        AvatarPose3D.TryFrom(p, false, out m);
        Check(Math.Abs(m.Shoulder[0].X - 0.5f) < 1e-3f && Math.Abs(m.Wrist[0].X + a.Wrist[0].X) < 1e-3f, "3B poz: ayna kapalıyken sağ-sol çevrilir");

        var wavePose = BasePose();
        wavePose[PoseFrame.RightElbow, 0] = 0.73f; wavePose[PoseFrame.RightElbow, 1] = 0.47f;
        wavePose[PoseFrame.RightWrist, 0] = 0.76f; wavePose[PoseFrame.RightWrist, 1] = 0.3f;
        PoseFrame wp;
        PoseFrame.TryFromFrame(BodyPacket(wavePose, null, MakeHand(0.76f, 0.3f, 80f, 0.09f)), out wp);
        AvatarPose3D w;
        AvatarPose3D.TryFrom(wp, true, out w);
        Check(w.Wrist[1].Y > 1f && w.HasHand[1] && !w.HasHand[0], "3B poz: kalkan kol yukarıda, el noktaları var");
        Check(w.Hand[1][8].Y > w.Hand[1][0].Y, "3B poz: parmak ucu bilekten yukarıda");
        Check(Math.Abs(w.Hand[1][0].X - w.Wrist[1].X) < 1e-3f, "3B poz: el bilekle aynı yerden başlar");

        var d = AvatarPose3D.Default();
        Check(!d.FromBody && d.HasWrist[0] && d.HasWrist[1] && !d.HasHand[0] && d.Head.Y > 0.5f, "3B poz: varsayılan duruş");
    }

    private static void TestBodyRules()
    {
        List<GameEvent> log;
        var s = NewSession(out log);
        s.StartGame();
        s.ApplyTalkPenalty();
        s.ApplyFreezePenalty();
        Check(s.TeamScores[0] == 0, "kural: tur başlamadan konuşma/donma cezası yok");

        s.BeginTurn();
        s.ApplyTalkPenalty();
        Check(s.TeamScores[0] == -3 && s.Explainer.Stats.Talks == 1, "kural: konuşma cezası -3");
        s.ApplyFreezePenalty();
        Check(s.TeamScores[0] == -4 && s.Explainer.Stats.Freezes == 1, "kural: donma cezası -1");

        s.Tick(61);
        Check(s.Phase == GamePhase.TurnOver, "kural: tur bitti");
        Check(s.ApplyMovementBonus(0.5f) && s.TeamScores[0] == -1, "kural: tur sonunda hareket bonusu +3");
        Check(!s.ApplyMovementBonus(0.9f) && s.TeamScores[0] == -1, "kural: hareket bonusu turda bir kez");

        s.NextTurn();
        s.BeginTurn();
        Check(!s.ApplyMovementBonus(0.2f) && s.TeamScores[1] == 0, "kural: eşik altı hareket bonus almaz");
    }

    private static PoseFrame Pose(double t, float wristOffset)
    {
        var p = new PoseFrame();
        p.Set(PoseFrame.LeftShoulder, 0.6f, 0.5f);
        p.Set(PoseFrame.RightShoulder, 0.3f, 0.5f);
        p.Set(PoseFrame.LeftElbow, 0.65f, 0.65f);
        p.Set(PoseFrame.RightElbow, 0.25f, 0.65f);
        p.Set(PoseFrame.LeftWrist, 0.7f + wristOffset, 0.8f);
        p.Set(PoseFrame.RightWrist, 0.2f - wristOffset, 0.8f);
        p.Set(PoseFrame.Nose, 0.45f, 0.35f);
        return p;
    }

    private static void TestMovement()
    {
        var still = new MovementAnalyzer();
        int frozen = 0;
        still.Frozen += () => frozen++;
        for (double t = 0; t <= 5; t += 1.0 / 30) still.Update(t, Pose(t, 0f));
        Check(frozen == 1 && still.IsFrozen, "hareket: donup kalınca tek 'Frozen' olayı");
        Check(still.TurnAverage < 0.05f, "hareket: hareketsiz ortalama düşük");

        var wave = new MovementAnalyzer();
        int waveFrozen = 0;
        wave.Frozen += () => waveFrozen++;
        for (double t = 0; t <= 5; t += 1.0 / 30) wave.Update(t, Pose(t, 0.15f * (float)Math.Sin(2 * Math.PI * 2 * t)));
        Check(waveFrozen == 0 && !wave.IsFrozen, "hareket: el sallayınca donma yok");
        Check(wave.Activity > 0.5f && wave.TurnAverage > 0.4f, "hareket: el sallayınca aktivite yüksek");

        var recover = new MovementAnalyzer();
        for (double t = 0; t <= 4; t += 1.0 / 30) recover.Update(t, Pose(t, 0f));
        bool wasFrozen = recover.IsFrozen;
        for (double t = 4; t <= 5.5; t += 1.0 / 30) recover.Update(t, Pose(t, 0.15f * (float)Math.Sin(2 * Math.PI * 2 * t)));
        Check(wasFrozen && !recover.IsFrozen, "hareket: hareket başlayınca donma biter");

        var hidden = new MovementAnalyzer();
        int hf = 0;
        hidden.Frozen += () => hf++;
        for (double t = 0; t <= 5; t += 1.0 / 30)
        {
            var p = Pose(t, 0f);
            p.Visibility[PoseFrame.LeftShoulder] = 0.1f;
            hidden.Update(t, p);
        }
        Check(hf == 0, "hareket: omuz görünmüyorsa hareketsiz sayılmaz");
    }

    private static void TestModel()
    {
        LinearEmotionModel tiny;
        string tinyJson = "{\"emotions\":[\"happiness\",\"anger\"],\"blendshapes\":[\"a\",\"b\"],"
                        + "\"W\":[[2.0,0.0],[0.0,-1.5]],\"b\":[-1.0,0.5]}";
        Check(LinearEmotionModel.TryLoad(tinyJson, out tiny), "model: küçük JSON yüklenir");
        var f = new BlendshapeFrame();
        f["a"] = 1f; f["b"] = 0f;
        var s = tiny.Score(f);
        Check(Math.Abs(s[Emotion.Happiness] - 0.7310586f) < 1e-4f, "model: sigmoid(2*1-1) = 0.731");
        Check(Math.Abs(s[Emotion.Anger] - 0.6224593f) < 1e-4f, "model: sigmoid(0.5) = 0.622");
        Check(s[Emotion.Sadness] == 0f, "model: dosyada olmayan duygu 0");

        LinearEmotionModel bad;
        Check(!LinearEmotionModel.TryLoad("{\"emotions\":[\"happiness\"]}", out bad), "model: eksik alan reddedilir");
        Check(!LinearEmotionModel.TryLoad("{\"emotions\":[\"mutlu\"],\"blendshapes\":[],\"W\":[[]],\"b\":[0]}", out bad), "model: bilinmeyen duygu reddedilir");
        Check(!LinearEmotionModel.TryLoad("bozuk", out bad), "model: bozuk JSON reddedilir");

        // Python'da eğitilip dışa aktarılan gerçek model: C# çıktısı Python'unkiyle aynı olmalı.
        string path = System.IO.Path.Combine(AppContext.BaseDirectory, "emotion_model.json");
        string json = System.IO.File.ReadAllText(path);
        LinearEmotionModel real;
        Check(LinearEmotionModel.TryLoad(json, out real), "model: gerçek model dosyası yüklenir");
        var root = (Dictionary<string, object>)MiniJson.Parse(json);
        var names = (List<object>)root["blendshapes"];
        var check = (Dictionary<string, object>)root["check"];
        var xs = (List<object>)check["x"];
        var expected = (List<object>)check["scores"];
        var frame = new BlendshapeFrame();
        for (int i = 0; i < names.Count; i++) frame[(string)names[i]] = (float)(double)xs[i];
        var got = real.Score(frame);
        var emos = (List<object>)root["emotions"];
        bool parity = true;
        for (int k = 0; k < emos.Count; k++)
        {
            Emotion e = (Emotion)Enum.Parse(typeof(Emotion), (string)emos[k], true);
            if (Math.Abs(got[e] - (float)(double)expected[k]) > 1e-3f) parity = false;
        }
        Check(parity, "model: C# skorları Python ile aynı (eşitlik testi)");
        Check(real.FeatureCount == 52, "model: 52 blendshape");
    }

    private static void TestUdp()
    {
        const int port = 52199;
        using (var src = new TabuYuz.UnityGlue.UdpFaceSource(port) { StaleSeconds = 0.3 })
        {
            BlendshapeFrame f;
            Check(!src.TryGetFrame(out f), "udp: veri yokken kare yok");

            using (var sender = new System.Net.Sockets.UdpClient())
            {
                var ep = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, port);
                byte[] old = System.Text.Encoding.UTF8.GetBytes("{\"jawOpen\":0.1}");
                byte[] fresh = System.Text.Encoding.UTF8.GetBytes("{\"jawOpen\":0.9}");
                byte[] junk = System.Text.Encoding.UTF8.GetBytes("bozuk");
                sender.Send(old, old.Length, ep);
                sender.Send(junk, junk.Length, ep);
                sender.Send(fresh, fresh.Length, ep);
            }

            bool got = false;
            for (int i = 0; i < 50 && !got; i++)
            {
                got = src.TryGetFrame(out f);
                if (!got) System.Threading.Thread.Sleep(20);
            }
            Check(got && Math.Abs(f["jawOpen"] - 0.9f) < 1e-6f, "udp: en yeni geçerli paket alınır, bozuk paket yok sayılır");

            System.Threading.Thread.Sleep(450);
            Check(!src.TryGetFrame(out f), "udp: kare eskiyince 'yüz yok'");
        }
    }

    private static void TestJson()
    {
        BlendshapeFrame f;
        Check(BlendshapeJson.TryParse("{\"mouthSmileLeft\": 0.42, \"jawOpen\":1e-05,\"browInnerUp\":0.5}", out f)
              && Math.Abs(f["mouthSmileLeft"] - 0.42f) < 1e-6f && f["jawOpen"] < 1e-4f && f.Count == 3,
              "json: normal ve üstel sayılar");
        Check(BlendshapeJson.TryParse("{}", out f) && f.Count == 0, "json: boş nesne");
        Check(!BlendshapeJson.TryParse("{\"a\":", out f), "json: yarım veri reddedilir");
        Check(!BlendshapeJson.TryParse("[1,2]", out f), "json: nesne olmayan reddedilir");
        Check(!BlendshapeJson.TryParse("{\"a\":xyz}", out f), "json: sayı olmayan değer reddedilir");
        Check(!BlendshapeJson.TryParse(null, out f), "json: null reddedilir");
    }


    private static void TestCardFile()
    {
        var errs = new List<string>();
        var cards = CardFile.Parse("# yorum\n\nDoğum günü | Mutluluk, Şaşkınlık\nCenaze | Üzüntü | Mutluluk\n", errs);
        Check(cards.Count == 2 && errs.Count == 0, "kart dosyası: iki geçerli satır");
        Check(cards[0].Word == "Doğum günü" && cards[0].Forbidden.Length == 2 && !cards[0].IsReverse, "kart dosyası: yasaklar okunur");
        Check(cards[1].IsReverse && cards[1].Required.Value == Emotion.Happiness, "kart dosyası: Ters Yüz okunur");

        errs = new List<string>();
        var bad = CardFile.Parse("Sadece kelime\nA | Neşe\nB | Korku | Korku\n | Korku\nC | Korku\nc | Öfke\nD | \nE | korku, ANGER , fear", errs);
        Check(bad.Count == 2, "kart dosyası: hatalı satırlar atlanır (" + bad.Count + ")");
        Check(bad.Count == 2 && bad[1].Forbidden.Length == 2, "kart dosyası: İngilizce ad ve tekrar yok sayılır");
        Check(errs.Count == 6, "kart dosyası: 6 hata bildirilir (" + errs.Count + ")");
        Check(errs.Count > 0 && errs[0].StartsWith("Satır 1:"), "kart dosyası: satır numarası verilir");

        var def = CardDeck.DefaultTurkish();
        errs = new List<string>();
        var back = CardFile.Parse(CardFile.Serialize(def), errs);
        bool same = back.Count == def.Count && errs.Count == 0;
        for (int i = 0; same && i < def.Count; i++)
        {
            same = back[i].Word == def[i].Word && back[i].Required == def[i].Required && back[i].Forbidden.Length == def[i].Forbidden.Length;
            for (int k = 0; same && k < def[i].Forbidden.Length; k++) same = back[i].Forbidden[k] == def[i].Forbidden[k];
        }
        Check(same, "kart dosyası: yaz-oku gidiş dönüşte aynı kalır");
        Check(CardFile.Parse(null, null).Count == 0, "kart dosyası: null boş döner");
    }

    private static void TestTalkBurnsCard()
    {
        var small = new CardDeck(CardDeck.DefaultTurkish().GetRange(0, 3), 5);
        Card prev = null;
        bool repeat = false;
        for (int i = 0; i < 300; i++)
        {
            var c = small.Next();
            if (c == prev) repeat = true;
            prev = c;
        }
        Check(!repeat, "deste: yeniden karışınca aynı kart üst üste gelmez");

        var s = new GameSession(new List<Player> { new Player("Ali", 0), new Player("Can", 1) },
            new GameConfig(), new CardDeck(CardDeck.DefaultTurkish(), 3));
        var log = new List<GameEvent>();
        s.Event += e => log.Add(e);
        s.StartGame();
        s.BeginTurn();
        var said = s.CurrentCard;
        log.Clear();
        s.ApplyTalkPenalty();
        Check(s.CurrentCard != said, "konuşma: kart değişir");
        Check(log.Count == 3 && log[0].Kind == GameEventKind.Talking && log[1].Kind == GameEventKind.CardBurned
            && log[1].Card == said && log[2].Kind == GameEventKind.CardChanged, "konuşma: ceza, yanma, yeni kart sırası");
        Check(!s.SubmitGuess(said.Word) && s.TeamScores[0] == -3, "konuşma: yanan kelimeyi bilmek puan getirmez");

        s.MarkCorrect();
        Check(s.IsCorrectLocked && s.TeamScores[0] == -3, "konuşma: hemen ardından Doğru yeni karta puan yazmaz");
        s.Tick(2.1);
        s.MarkCorrect();
        Check(!s.IsCorrectLocked && s.TeamScores[0] == 7, "konuşma: kilit bitince doğru tahmin sayılır");

        var card = s.CurrentCard;
        Check(s.SubmitGuess(card.Word, true) && s.TeamScores[0] == 4 && s.CurrentCard != card
            && s.Explainer.Stats.Correct == 1, "konuşma: konuşurken bilinen kelime puan yerine ceza getirir");

        s.Tick(61);
        s.NextTurn();
        s.BeginTurn();
        Check(!s.IsCorrectLocked, "konuşma: kilit sonraki tura taşınmaz");
    }

    private static void TestDeck()
    {
        var cards = CardDeck.DefaultTurkish();
        var a = new CardDeck(cards, 7);
        var b = new CardDeck(cards, 7);
        bool same = true;
        var seen = new HashSet<string>();
        for (int i = 0; i < cards.Count; i++)
        {
            var ca = a.Next();
            var cb = b.Next();
            if (ca.Word != cb.Word) same = false;
            seen.Add(ca.Word);
        }
        Check(same, "deck: aynı tohum aynı sıra");
        Check(seen.Count == cards.Count, "deck: bir tur dolaşınca tekrar yok");
        int reverse = cards.FindAll(c => c.IsReverse).Count;
        Check(reverse >= 3, "deck: Ters Yüz kartları var");
    }
}
