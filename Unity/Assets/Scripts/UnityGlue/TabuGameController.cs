using System.Collections.Generic;
using UnityEngine;
using TabuYuz.Core;

namespace TabuYuz.UnityGlue
{
    /// <summary>
    /// Geçici (IMGUI) oyun arayüzü + çekirdek mantığı birbirine bağlayan sınıf.
    /// Boş bir GameObject'e eklemek yeterli. Güzel arayüz (Canvas/UI Toolkit) sonra gelecek;
    /// oyun kuralları GameSession'da olduğu için arayüz değişince kural kodu değişmez.
    /// </summary>
    public class TabuGameController : MonoBehaviour
    {
        public enum Difficulty { Kolay, Normal, Zor }

        public string[] teamA = { "Ali", "Ayşe" };
        public string[] teamB = { "Can", "Deniz" };
        public Difficulty difficulty = Difficulty.Normal;
        public int roundSeconds = 60;

        [Tooltip("Açıksa kameradan (Tools/mediapipe_bridge.py) gelen yüz verisi kullanılır, kapalıysa kaydırıcı simülatörü.")]
        public bool useCamera = true;
        public int udpPort = 52100;

        [Tooltip("Açıksa karşı tarafın gördüğü avatar 3B karakterdir, kapalıysa 2B çizim. Oyun sırasında düğmeyle de değişir.")]
        public bool use3dAvatar = true;

        [Tooltip("Veriden öğrenilmiş model (JSON). Boş bırakılırsa Resources/emotion_model kullanılır; o da yoksa elle yazılmış formüller.")]
        public TextAsset emotionModel;
        private LinearEmotionModel _model;

        // Avatar: karşı tarafın göreceği yüz (video yerine). Ham (kalibre edilmemiş) blendshape ile sürülür.
        private readonly FaceAvatarState _avatarState = new FaceAvatarState();
        private AvatarRenderer _avatarRenderer;
        private Texture2D _avatarTex;
        private Avatar3DView _avatar3D;

        // Beden dili ve konuşma tespiti.
        private readonly MovementAnalyzer _movement = new MovementAnalyzer();
        private readonly MouthMovementDetector _mouth = new MouthMovementDetector();
        private PoseFrame _pose;
        private bool _sawBodyThisTurn;

        private enum Screen { Menu, Settings, Cards, Game }
        private Screen _screen = Screen.Menu;
        private BeepSound _sound;

        // Menü / ayarlar / kart paketi
        private List<Card> _cards;
        private string _cardMsg = "";
        private Vector2 _cardScroll;
        private string _newWord = "";
        private readonly bool[] _newForbidden = new bool[EmotionInfo.Count];
        private int _newRequired = -1; // -1: Ters Yüz değil
        private string _teamAText, _teamBText;

        private GameSession _session;
        private IFaceSource _face;
        private SimulatedFaceSource _sim;
        private UdpFaceSource _udp;
        private readonly Calibration _calib = new Calibration();
        private readonly EmotionScorer _scorer = new EmotionScorer();
        private readonly PenaltyDetector _detector = new PenaltyDetector();
        private EmotionScores _scores = new EmotionScores();

        private bool _calibrating;
        private float _calibTimer;
        private float _beepFlash;
        private string _guess = "";
        private string _lastEvent = "";

        private void Awake()
        {
            Init();
        }

        // Play modunda kod yeniden derlenirse Unity bu sınıfın alanlarını sıfırlar:
        // OnEnable'da durumu yeniden kurup oyunu baştan başlatıyoruz, kamera soketini OnDisable'da bırakıyoruz.
        private void OnEnable()
        {
            if (_avatarRenderer == null)
            {
                Init();
            }
            else if (useCamera && _udp == null)
            {
                try
                {
                    _udp = new UdpFaceSource(udpPort);
                    _face = _udp;
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("UDP yüz kaynağı açılamadı: " + ex.Message);
                }
            }
        }

        private void OnDisable()
        {
            if (_udp != null) _udp.Dispose();
            _udp = null;
        }

        private void Init()
        {
            LoadSettings();
            LoadCards();
            _sound = new BeepSound(gameObject);

            var modelAsset = emotionModel != null ? emotionModel : Resources.Load<TextAsset>("emotion_model");
            if (modelAsset != null && LinearEmotionModel.TryLoad(modelAsset.text, out _model))
                Debug.Log("Öğrenilmiş duygu modeli yüklendi (" + _model.FeatureCount + " özellik).");
            else
            {
                _model = null;
                Debug.LogWarning("Duygu modeli bulunamadı, elle yazılmış formüller kullanılıyor.");
            }

            _detector.Beep += e => _session.ApplyBeep(e);
            _detector.RequiredHeld += () => _session.ApplyReverseBonus();

            _movement.FrozenSeconds = 4f;
            _movement.Frozen += () => _session.ApplyFreezePenalty();
            _mouth.Talking += () => _session.ApplyTalkPenalty();

            _avatarRenderer = new AvatarRenderer(200);
            _avatarTex = new Texture2D(_avatarRenderer.Size, _avatarRenderer.Size, TextureFormat.RGBA32, false);
            _avatarTex.filterMode = FilterMode.Bilinear;
            _avatar3D = new Avatar3DView(256);

            _sim = new SimulatedFaceSource();
            _face = _sim;
            if (useCamera)
            {
                try
                {
                    _udp = new UdpFaceSource(udpPort);
                    _face = _udp;
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("UDP yüz kaynağı açılamadı, simülatöre dönülüyor: " + ex.Message);
                }
            }
        }

        private void ApplyDifficulty()
        {
            // Model skorları olasılıktır (sigmoid), formül skorlarından farklı ölçektedir: eşikler ayrı.
            if (_model != null)
                _detector.Threshold = difficulty == Difficulty.Kolay ? 0.85f : difficulty == Difficulty.Normal ? 0.7f : 0.6f;
            else
                _detector.Threshold = difficulty == Difficulty.Kolay ? 0.6f : difficulty == Difficulty.Normal ? 0.45f : 0.3f;
        }

        private void ApplyCameraSetting()
        {
            if (useCamera && _udp == null)
            {
                try
                {
                    _udp = new UdpFaceSource(udpPort);
                    _face = _udp;
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("UDP yüz kaynağı açılamadı: " + ex.Message);
                    useCamera = false;
                }
            }
            else if (!useCamera && _udp != null)
            {
                _udp.Dispose();
                _udp = null;
                _face = _sim;
            }
        }

        private static string[] SplitNames(string text, string[] fallback)
        {
            var list = new List<string>();
            foreach (var n in (text ?? "").Split(','))
                if (n.Trim().Length > 0) list.Add(n.Trim());
            return list.Count > 0 ? list.ToArray() : fallback;
        }

        private void StartNewGame()
        {
            if (_session != null) _session.Event -= OnGameEvent;
            teamA = SplitNames(_teamAText, new[] { "Oyuncu 1" });
            teamB = SplitNames(_teamBText, new[] { "Oyuncu 2" });
            SaveSettings();

            var players = new List<Player>();
            foreach (var n in teamA) players.Add(new Player(n, 0));
            foreach (var n in teamB) players.Add(new Player(n, 1));

            var deck = new CardDeck(_cards, System.Environment.TickCount);
            _session = new GameSession(players, new GameConfig { RoundSeconds = roundSeconds }, deck);
            _session.Event += OnGameEvent;
            ApplyDifficulty();
            _lastEvent = "";
            _screen = Screen.Game;
            _session.StartGame();
        }

        private void BackToMenu()
        {
            if (_session != null) _session.Event -= OnGameEvent;
            _session = null;
            _calibrating = false;
            _screen = Screen.Menu;
        }

        // ---------------- Kayıt: ayarlar ve kart dosyası ----------------

        private void LoadSettings()
        {
            _teamAText = PlayerPrefs.GetString("teamA", string.Join(", ", teamA));
            _teamBText = PlayerPrefs.GetString("teamB", string.Join(", ", teamB));
            roundSeconds = Mathf.Clamp(PlayerPrefs.GetInt("round", roundSeconds), 20, 180);
            difficulty = (Difficulty)Mathf.Clamp(PlayerPrefs.GetInt("diff", (int)difficulty), 0, 2);
            useCamera = PlayerPrefs.GetInt("cam", useCamera ? 1 : 0) == 1;
            use3dAvatar = PlayerPrefs.GetInt("av3d", use3dAvatar ? 1 : 0) == 1;
        }

        private void SaveSettings()
        {
            PlayerPrefs.SetString("teamA", _teamAText ?? "");
            PlayerPrefs.SetString("teamB", _teamBText ?? "");
            PlayerPrefs.SetInt("round", roundSeconds);
            PlayerPrefs.SetInt("diff", (int)difficulty);
            PlayerPrefs.SetInt("cam", useCamera ? 1 : 0);
            PlayerPrefs.SetInt("av3d", use3dAvatar ? 1 : 0);
            PlayerPrefs.Save();
        }

        private static string CardPath
        {
            get { return System.IO.Path.Combine(Application.persistentDataPath, "kartlar.txt"); }
        }

        private void LoadCards()
        {
            _cardMsg = "";
            try
            {
                if (System.IO.File.Exists(CardPath))
                {
                    var errors = new List<string>();
                    _cards = CardFile.Parse(System.IO.File.ReadAllText(CardPath, System.Text.Encoding.UTF8), errors);
                    if (errors.Count > 0)
                    {
                        _cardMsg = errors.Count + " satır okunamadı: " + errors[0];
                        Debug.LogWarning("kartlar.txt: " + string.Join(" / ", errors.ToArray()));
                    }
                    if (_cards.Count > 0) return;
                    _cardMsg = "Dosyada geçerli kart yok, varsayılan paket yüklendi. " + _cardMsg;
                }
            }
            catch (System.Exception ex)
            {
                _cardMsg = "Kart dosyası okunamadı: " + ex.Message;
            }
            _cards = CardDeck.DefaultTurkish();
            SaveCards();
        }

        private void SaveCards()
        {
            try
            {
                System.IO.File.WriteAllText(CardPath, CardFile.Serialize(_cards), new System.Text.UTF8Encoding(true));
            }
            catch (System.Exception ex)
            {
                _cardMsg = "Kart dosyası yazılamadı: " + ex.Message;
            }
        }

        private void OnDestroy()
        {
            if (_udp != null) _udp.Dispose();
            _udp = null;
            if (_avatar3D != null) _avatar3D.Dispose();
            _avatar3D = null;
            if (_avatarTex != null) Destroy(_avatarTex);
        }


        private void OnGameEvent(GameEvent e)
        {
            switch (e.Kind)
            {
                case GameEventKind.TurnReady:
                    _calib.Reset();
                    _calibrating = false;
                    _guess = "";
                    _lastEvent = "";
                    break;
                case GameEventKind.TurnStarted:
                    _detector.Reset();
                    _movement.Reset();
                    _mouth.Reset();
                    _sawBodyThisTurn = false;
                    break;
                case GameEventKind.TurnEnded:
                    if (_sawBodyThisTurn) _session.ApplyMovementBonus(_movement.TurnAverage);
                    break;
                case GameEventKind.Talking:
                    _beepFlash = 1f;
                    if (_sound != null) _sound.PlayBad();
                    _lastEvent = "Konuştun! (" + e.Delta + ")";
                    break;
                case GameEventKind.Frozen:
                    if (_sound != null) _sound.PlayBad();
                    _lastEvent = "Hareketsiz kaldın! Beden dilini kullan (" + e.Delta + ")";
                    break;
                case GameEventKind.MovementBonus:
                    if (_sound != null) _sound.PlayGood();
                    _lastEvent = "Beden dili bonusu! +" + e.Delta;
                    break;
                case GameEventKind.CardChanged:
                    _detector.SetCard(e.Card);
                    break;
                case GameEventKind.Beep:
                    _beepFlash = 1f;
                    if (_sound != null) _sound.PlayBeep();
                    _lastEvent = "BİİP! " + EmotionInfo.TurkishName(e.Feeling.Value) + " ele verdi (" + e.Delta + ")";
                    break;
                case GameEventKind.CardBurned:
                    _lastEvent += " Kart yandı, bu kelimeden puan yok.";
                    break;
                case GameEventKind.CorrectGuess:
                    if (_sound != null) _sound.PlayGood();
                    _lastEvent = "Doğru! +" + e.Delta;
                    break;
                case GameEventKind.Passed:
                    _lastEvent = "Pas (" + e.Delta + ")";
                    break;
                case GameEventKind.ReverseBonus:
                    if (_sound != null) _sound.PlayGood();
                    _lastEvent = "Ters Yüz bonusu! +" + e.Delta;
                    break;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_face == null) return;

            BlendshapeFrame frame;
            if (_face.TryGetFrame(out frame))
            {
                PoseFrame pose;
                _pose = PoseFrame.TryFromFrame(frame, out pose) ? pose : null;
                _avatarState.Update(Time.timeAsDouble, frame);
                _avatarRenderer.RenderBody(_avatarState, _pose);
                _avatarTex.LoadRawTextureData(_avatarRenderer.Pixels);
                _avatarTex.Apply(false);

                if (_avatar3D != null)
                {
                    _avatar3D.Active = use3dAvatar;
                    if (use3dAvatar)
                    {
                        AvatarPose3D pose3d;
                        if (!AvatarPose3D.TryFrom(_pose, true, out pose3d)) pose3d = null;
                        _avatar3D.Apply(_avatarState, pose3d);
                    }
                }

                if (_calibrating)
                {
                    _calib.AddNeutralFrame(frame);
                    _calibTimer -= dt;
                    if (_calibTimer <= 0f)
                    {
                        _calib.Finish();
                        _calibrating = false;
                    }
                }
                else
                {
                    var calibrated = _calib.Apply(frame);
                    _scores = _model != null ? _model.Score(calibrated) : _scorer.Score(calibrated);
                    if (_session != null && _session.Phase == GamePhase.TurnRunning)
                    {
                        double now = Time.timeAsDouble;
                        _detector.Update(now, _scores);
                        _mouth.Update(now, frame);
                        if (_pose != null)
                        {
                            _movement.Update(now, _pose);
                            _sawBodyThisTurn = true;
                        }
                    }
                }
            }

            if (_session != null) _session.Tick(dt);
            _beepFlash = Mathf.Max(0f, _beepFlash - dt * 2f);
        }

        // ---------------- Arayüz ----------------

        private void OnGUI()
        {
            if (_avatarRenderer == null) return;
            float s = UnityEngine.Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float width = UnityEngine.Screen.width / s;

            var label = new GUIStyle(GUI.skin.label) { fontSize = 22 };
            var big = new GUIStyle(GUI.skin.label) { fontSize = 40, fontStyle = FontStyle.Bold };
            var button = new GUIStyle(GUI.skin.button) { fontSize = 22 };

            if (_screen != Screen.Game || _session == null)
            {
                DrawMenus(width, label, big, button);
                return;
            }

            if (_beepFlash > 0f)
            {
                GUI.color = new Color(1f, 0.2f, 0.2f, _beepFlash * 0.5f);
                GUI.DrawTexture(new Rect(0, 0, width, 720), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }

            GUILayout.BeginArea(new Rect(20, 20, width * 0.6f, 680));
            DrawScoreboard(label);

            switch (_session.Phase)
            {
                case GamePhase.TurnReady: DrawTurnReady(label, big, button); break;
                case GamePhase.TurnRunning: DrawTurnRunning(label, big, button); break;
                case GamePhase.TurnOver: DrawTurnOver(label, big, button); break;
                case GamePhase.GameOver: DrawGameOver(label, big); break;
            }
            GUILayout.EndArea();

            GUILayout.BeginArea(new Rect(width * 0.64f, 20, width * 0.34f, 680));
            DrawSimulator(label);
            GUILayout.EndArea();
        }

        // ---------------- Menüler ----------------

        private void DrawMenus(float width, GUIStyle label, GUIStyle big, GUIStyle button)
        {
            float w = Mathf.Min(560f, width - 40f);
            GUILayout.BeginArea(new Rect((width - w) / 2f, 30, w, 670));
            switch (_screen)
            {
                case Screen.Settings: DrawSettings(label, big, button); break;
                case Screen.Cards: DrawCards(label, big, button); break;
                default: DrawMainMenu(label, big, button); break;
            }
            GUILayout.EndArea();
        }

        private void DrawMainMenu(GUIStyle label, GUIStyle big, GUIStyle button)
        {
            GUILayout.Label("Yüzün Ele Vermesin", big);
            GUILayout.Label("Yüzünle ele verme, bedeninle anlat.", label);
            GUILayout.Space(20);
            GUI.enabled = _cards != null && _cards.Count > 0;
            if (GUILayout.Button("Oyuna başla", button, GUILayout.Height(64))) StartNewGame();
            GUI.enabled = true;
            if (GUILayout.Button("Ayarlar", button, GUILayout.Height(54))) _screen = Screen.Settings;
            if (GUILayout.Button("Kart paketi (" + (_cards != null ? _cards.Count : 0) + " kart)", button, GUILayout.Height(54))) _screen = Screen.Cards;
            if (GUILayout.Button("Çıkış", button, GUILayout.Height(54))) Application.Quit();
            GUILayout.Space(16);
            GUILayout.Label(useCamera ? "Kamera açık (köprü çalışıyor olmalı)" : "Kamera kapalı: yüz simülatörü kullanılacak", label);
            if (_cardMsg.Length > 0) GUILayout.Label(_cardMsg, label);
        }

        private void DrawSettings(GUIStyle label, GUIStyle big, GUIStyle button)
        {
            GUILayout.Label("Ayarlar", big);
            var field = new GUIStyle(GUI.skin.textField) { fontSize = 22 };

            GUILayout.Label("Takım A oyuncuları (virgülle ayır)", label);
            _teamAText = GUILayout.TextField(_teamAText ?? "", 80, field, GUILayout.Height(38));
            GUILayout.Label("Takım B oyuncuları", label);
            _teamBText = GUILayout.TextField(_teamBText ?? "", 80, field, GUILayout.Height(38));

            GUILayout.Label("Tur süresi: " + roundSeconds + " sn", label);
            roundSeconds = Mathf.RoundToInt(GUILayout.HorizontalSlider(roundSeconds, 20, 180) / 5f) * 5;

            GUILayout.Label("Zorluk (ele verme eşiği)", label);
            difficulty = (Difficulty)GUILayout.Toolbar((int)difficulty, new[] { "Kolay", "Normal", "Zor" }, button, GUILayout.Height(44));

            bool cam = GUILayout.Toggle(useCamera, " Kamera (kapalıysa yüz simülatörü)", new GUIStyle(GUI.skin.toggle) { fontSize = 22 });
            if (cam != useCamera) { useCamera = cam; ApplyCameraSetting(); }
            use3dAvatar = GUILayout.Toggle(use3dAvatar, " Avatar 3B (kapalıysa 2B)", new GUIStyle(GUI.skin.toggle) { fontSize = 22 });

            GUILayout.Space(16);
            if (GUILayout.Button("Kaydet ve geri dön", button, GUILayout.Height(56)))
            {
                SaveSettings();
                _screen = Screen.Menu;
            }
        }

        private void DrawCards(GUIStyle label, GUIStyle big, GUIStyle button)
        {
            GUILayout.Label("Kart paketi (" + _cards.Count + " kart)", big);
            var small = new GUIStyle(GUI.skin.label) { fontSize = 18 };
            var smallBtn = new GUIStyle(GUI.skin.button) { fontSize = 18 };

            _cardScroll = GUILayout.BeginScrollView(_cardScroll, GUILayout.Height(300));
            int remove = -1;
            for (int i = 0; i < _cards.Count; i++)
            {
                var c = _cards[i];
                string forb = "";
                foreach (var e in c.Forbidden) forb += EmotionInfo.TurkishName(e) + " ";
                string text = c.Word + "  —  " + forb.Trim();
                if (c.IsReverse) text += "  →  göster: " + EmotionInfo.TurkishName(c.Required.Value);
                GUILayout.BeginHorizontal();
                GUILayout.Label(text, small);
                if (GUILayout.Button("Sil", smallBtn, GUILayout.Width(60))) remove = i;
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            if (remove >= 0 && _cards.Count > 1) { _cards.RemoveAt(remove); SaveCards(); }

            GUILayout.Label("Yeni kart", label);
            var field = new GUIStyle(GUI.skin.textField) { fontSize = 22 };
            _newWord = GUILayout.TextField(_newWord, 40, field, GUILayout.Height(38));
            GUILayout.Label("Yasak duygular:", small);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < EmotionInfo.Count; i++)
                _newForbidden[i] = GUILayout.Toggle(_newForbidden[i], EmotionInfo.TurkishName((Emotion)i), smallBtn, GUILayout.Height(34));
            GUILayout.EndHorizontal();
            GUILayout.Label("Ters Yüz (bonus için göstermesi gereken duygu):", small);
            var names = new string[EmotionInfo.Count + 1];
            names[0] = "Yok";
            for (int i = 0; i < EmotionInfo.Count; i++) names[i + 1] = EmotionInfo.TurkishName((Emotion)i);
            _newRequired = GUILayout.Toolbar(_newRequired + 1, names, smallBtn, GUILayout.Height(34)) - 1;

            if (GUILayout.Button("Kartı ekle", button, GUILayout.Height(46))) AddCard();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Varsayılana dön", smallBtn, GUILayout.Height(36)))
            {
                _cards = CardDeck.DefaultTurkish();
                SaveCards();
                _cardMsg = "Varsayılan paket yüklendi.";
            }
            if (GUILayout.Button("Dosyadan yenile", smallBtn, GUILayout.Height(36))) LoadCards();
            if (GUILayout.Button("Geri", smallBtn, GUILayout.Height(36))) _screen = Screen.Menu;
            GUILayout.EndHorizontal();
            GUILayout.Label(_cardMsg, small);
            GUILayout.Label("Dosya (elle de düzenlenebilir): " + CardPath, small);
        }

        private void AddCard()
        {
            string word = _newWord.Trim();
            var forbidden = new List<Emotion>();
            for (int i = 0; i < EmotionInfo.Count; i++)
                if (_newForbidden[i]) forbidden.Add((Emotion)i);

            if (word.Length == 0) { _cardMsg = "Kelime boş olamaz."; return; }
            if (forbidden.Count == 0) { _cardMsg = "En az bir yasak duygu seç."; return; }
            if (_newRequired >= 0 && forbidden.Contains((Emotion)_newRequired)) { _cardMsg = "İstenen duygu aynı zamanda yasak olamaz."; return; }
            foreach (var c in _cards)
                if (TextNormalizer.Normalize(c.Word) == TextNormalizer.Normalize(word)) { _cardMsg = "Bu kelime zaten var."; return; }

            _cards.Add(new Card(word, forbidden.ToArray(), _newRequired >= 0 ? (Emotion?)(Emotion)_newRequired : null));
            SaveCards();
            _cardMsg = "Eklendi: " + word;
            _newWord = "";
            for (int i = 0; i < _newForbidden.Length; i++) _newForbidden[i] = false;
            _newRequired = -1;
            _cardScroll = new Vector2(0, 100000f);
        }

        private void DrawScoreboard(GUIStyle label)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Takım A: " + _session.TeamScores[0] + "     Takım B: " + _session.TeamScores[1]
                + "     Tur " + _session.TurnNumber + "/" + _session.TotalTurns, label);
            if (GUILayout.Button("Menü", GUILayout.Width(80), GUILayout.Height(30))) BackToMenu();
            GUILayout.EndHorizontal();
        }

        private void DrawTurnReady(GUIStyle label, GUIStyle big, GUIStyle button)
        {
            GUILayout.Label("Sıra: " + _session.Explainer.Name + " (Takım " + (_session.Explainer.Team == 0 ? "A" : "B") + ")", big);
            GUILayout.Label("Önce nötr yüzünle kameraya bak, sonra kalibre et (3 sn).", label);
            if (_calibrating)
            {
                GUILayout.Label("Kalibre ediliyor... " + Mathf.CeilToInt(_calibTimer), label);
            }
            else
            {
                if (GUILayout.Button(_calib.IsReady ? "Tekrar kalibre et" : "Kalibre et", button, GUILayout.Height(50)))
                {
                    _calib.Reset();
                    _calibrating = true;
                    _calibTimer = 3f;
                }
                GUI.enabled = _calib.IsReady;
                if (GUILayout.Button("Turu başlat", button, GUILayout.Height(60))) _session.BeginTurn();
                GUI.enabled = true;
            }
        }

        private void DrawTurnRunning(GUIStyle label, GUIStyle big, GUIStyle button)
        {
            var card = _session.CurrentCard;
            GUILayout.Label("Anlatıcı: " + _session.Explainer.Name + "     Süre: " + Mathf.CeilToInt((float)_session.TimeLeft), label);
            GUILayout.Label(card.Word, big);

            string forbidden = "";
            foreach (var e in card.Forbidden) forbidden += EmotionInfo.TurkishName(e) + "  ";
            GUILayout.Label("Yasak ifade: " + forbidden, label);
            if (card.IsReverse)
                GUILayout.Label("TERS YÜZ! Şunu göster (+bonus): " + EmotionInfo.TurkishName(card.Required.Value), label);
            GUILayout.Label("Kartta BİİP: " + _session.BeepsOnCard + "/" + _session.Config.MaxBeepsPerCard, label);

            GUILayout.Label("Ele Verme Barı", label);
            DrawBar(_detector.Exposure, Color.Lerp(Color.green, Color.red, _detector.Exposure));

            if (_pose != null)
            {
                GUILayout.Label(_movement.IsFrozen ? "Beden dili: HAREKETSİZSİN!" : "Beden dili (ortalama " + Mathf.RoundToInt(_movement.TurnAverage * 100) + "%)", label);
                DrawBar(_movement.Activity, _movement.IsFrozen ? Color.red : new Color(0.3f, 0.6f, 1f));
            }
            else
            {
                GUILayout.Label("Beden dili: vücut görünmüyor (kameradan biraz uzaklaş)", label);
            }
            if (_mouth.IsTalking) GUILayout.Label("Dudakların kıpırdıyor!", label);
            GUILayout.Label(_lastEvent, label);

            GUILayout.BeginHorizontal();
            _guess = GUILayout.TextField(_guess, 30, new GUIStyle(GUI.skin.textField) { fontSize = 22 }, GUILayout.Height(40));
            if (GUILayout.Button("Tahmin et", button, GUILayout.Height(40), GUILayout.Width(150)))
            {
                if (!_session.SubmitGuess(_guess, _mouth.IsClearlyTalking)) _lastEvent = "Yanlış tahmin";
                _guess = "";
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUI.enabled = !_session.IsCorrectLocked;
            if (GUILayout.Button("Doğru (sesli tahmin)", button, GUILayout.Height(50))) _session.MarkCorrect(_mouth.IsClearlyTalking);
            GUI.enabled = true;
            if (GUILayout.Button("Pas", button, GUILayout.Height(50))) _session.Pass();
            GUILayout.EndHorizontal();
        }

        private void DrawTurnOver(GUIStyle label, GUIStyle big, GUIStyle button)
        {
            GUILayout.Label("Süre doldu!", big);
            if (GUILayout.Button("Sonraki tur", button, GUILayout.Height(60))) _session.NextTurn();
        }

        private void DrawGameOver(GUIStyle label, GUIStyle big)
        {
            int a = _session.TeamScores[0];
            int b = _session.TeamScores[1];
            GUILayout.Label(a == b ? "Berabere!" : (a > b ? "Takım A kazandı!" : "Takım B kazandı!"), big);

            Player stone = null, open = null;
            foreach (var p in _session.Players)
            {
                if (stone == null || p.Stats.Beeps < stone.Stats.Beeps) stone = p;
                if (open == null || p.Stats.Beeps > open.Stats.Beeps) open = p;
            }
            GUILayout.Label("En Taş Yüz: " + stone.Name + " (" + stone.Stats.Beeps + " BİİP)", label);
            GUILayout.Label("Açık Kitap: " + open.Name + " (" + open.Stats.Beeps + " BİİP)", label);
            foreach (var p in _session.Players)
                if (p.Stats.ReverseBonuses > 0) GUILayout.Label("Oscar Adayı: " + p.Name + " (" + p.Stats.ReverseBonuses + " Ters Yüz)", label);
        }

        private void DrawSimulator(GUIStyle label)
        {
            bool cam = _udp != null;
            if (cam)
                GUILayout.Label(_udp.IsReceiving ? "Kamera: yüz bulundu" : "Kamera: YÜZ YOK (köprü çalışıyor mu?)", label);
            else
                GUILayout.Label("Yüz simülatörü (kamera yerine)", label);

            GUILayout.Label(_model != null ? "Puanlayıcı: öğrenilmiş model, eşik " + _detector.Threshold.ToString("0.00")
                                           : "Puanlayıcı: elle yazılmış formül, eşik " + _detector.Threshold.ToString("0.00"), label);
            for (int i = 0; i < EmotionInfo.Count; i++)
            {
                var e = (Emotion)i;
                GUILayout.Label(EmotionInfo.TurkishName(e) + "  skor: " + Mathf.RoundToInt(_scores[e] * 100) + "%", label);
                if (cam) DrawBar(_scores[e], Color.cyan);
                else _sim.Levels[i] = GUILayout.HorizontalSlider(_sim.Levels[i], 0f, 1f);
            }

            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Karşı tarafın gördüğü avatar", label);
            if (GUILayout.Button(use3dAvatar ? "3B" : "2B", GUILayout.Width(60), GUILayout.Height(30)))
                use3dAvatar = !use3dAvatar;
            GUILayout.EndHorizontal();
            Rect r = GUILayoutUtility.GetRect(180, 180, GUILayout.Width(180), GUILayout.Height(180));
            Texture shown = (use3dAvatar && _avatar3D != null) ? (Texture)_avatar3D.Texture : _avatarTex;
            GUI.DrawTexture(r, shown, ScaleMode.ScaleToFit);
        }

        private static void DrawBar(float v, Color c)
        {
            Rect r = GUILayoutUtility.GetRect(400, 26);
            GUI.color = Color.gray;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(v), r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
