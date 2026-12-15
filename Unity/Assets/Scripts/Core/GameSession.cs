using System;
using System.Collections.Generic;

namespace TabuYuz.Core
{
    public sealed class GameConfig
    {
        public int RoundSeconds = 60;
        public int CorrectPoints = 10;
        public int BeepPenalty = 3;
        public int PassPenalty = 2;
        public int MaxBeepsPerCard = 3;
        public int ReverseBonus = 5;
        public int TurnsPerPlayer = 1;
        /// <summary>Dudaklarla sessizce kelimeyi söyleme cezası.</summary>
        public int TalkPenalty = 3;
        /// <summary>Konuşma kartı yaktıktan sonra "Doğru" bu süre kabul edilmez: takım yanan kelimeyi söylerken yeni karta puan yazılmasın.</summary>
        public double CorrectLockSeconds = 2.0;
        /// <summary>Uzun süre hareketsiz kalma (beden dilini kullanmama) cezası.</summary>
        public int FreezePenalty = 1;
        /// <summary>Tur boyunca ortalama hareket bu eşiğin üstündeyse verilen bonus.</summary>
        public int MovementBonus = 3;
        public float MovementBonusThreshold = 0.35f;
    }

    public sealed class PlayerStats
    {
        public int Correct;
        public int Beeps;
        public int Passes;
        public int ReverseBonuses;
        public int Talks;
        public int Freezes;
        public int MovementBonuses;
    }

    public sealed class Player
    {
        public string Name;
        public int Team;
        public PlayerStats Stats = new PlayerStats();

        public Player(string name, int team)
        {
            Name = name;
            Team = team;
        }
    }

    public enum GamePhase { NotStarted, TurnReady, TurnRunning, TurnOver, GameOver }

    public enum GameEventKind
    {
        GameStarted, TurnReady, TurnStarted, CardChanged, CorrectGuess,
        Beep, CardBurned, ReverseBonus, Passed, TimeUp, TurnEnded, GameOver,
        Talking, Frozen, MovementBonus
    }

    public sealed class GameEvent
    {
        public GameEventKind Kind;
        public Player Player;
        public Card Card;
        public Emotion? Feeling;
        public int Delta;

        public GameEvent(GameEventKind kind)
        {
            Kind = kind;
        }
    }

    /// <summary>
    /// Oyunun tüm kuralları. Unity'ye, kameraya ve ağa bağımlı DEĞİL.
    /// Dışarıdan komut alır (MarkCorrect, ApplyBeep, Tick...), sonuçları Event ile bildirir.
    /// Online'da bu sınıf sunucu/host tarafında çalışır; istemciler aynı komutları ağ üzerinden yollar.
    /// </summary>
    public sealed class GameSession
    {
        public GameConfig Config { get; private set; }
        public IList<Player> Players { get; private set; }
        public int[] TeamScores { get; private set; }

        public GamePhase Phase { get; private set; }
        public Player Explainer { get; private set; }
        public Card CurrentCard { get; private set; }
        public double TimeLeft { get; private set; }
        public int BeepsOnCard { get; private set; }
        public int TurnNumber { get { return _turnIndex + 1; } }
        public int TotalTurns { get { return _order.Count; } }

        public event Action<GameEvent> Event;

        private readonly CardDeck _deck;
        private readonly List<Player> _order = new List<Player>();
        private int _turnIndex;
        private bool _reverseDone;
        private double _correctLock;
        private bool _movementBonusDone;

        public GameSession(IList<Player> players, GameConfig config, CardDeck deck)
        {
            Players = players;
            Config = config;
            _deck = deck;
            TeamScores = new int[2];
        }

        public void StartGame()
        {
            if (Phase != GamePhase.NotStarted) return;
            BuildOrder();
            _turnIndex = 0;
            Emit(new GameEvent(GameEventKind.GameStarted));
            EnterTurnReady();
        }

        public void BeginTurn()
        {
            if (Phase != GamePhase.TurnReady) return;
            TimeLeft = Config.RoundSeconds;
            Phase = GamePhase.TurnRunning;
            _movementBonusDone = false;
            _correctLock = 0;
            Emit(new GameEvent(GameEventKind.TurnStarted) { Player = Explainer });
            DrawCard();
        }

        public void Tick(double dt)
        {
            if (Phase != GamePhase.TurnRunning) return;
            TimeLeft -= dt;
            _correctLock = Math.Max(0, _correctLock - dt);
            if (TimeLeft <= 0)
            {
                TimeLeft = 0;
                Phase = GamePhase.TurnOver;
                Emit(new GameEvent(GameEventKind.TimeUp) { Player = Explainer });
                Emit(new GameEvent(GameEventKind.TurnEnded) { Player = Explainer });
            }
        }

        /// <summary>Konuşma yüzünden yanan karttan hemen sonra true: "Doğru" henüz kabul edilmez.</summary>
        public bool IsCorrectLocked { get { return _correctLock > 0; } }

        /// <param name="explainerTalking">Tahmin anında anlatıcının dudakları konuşuyor mu? Öyleyse puan yok, kart yanar.</param>
        public void MarkCorrect(bool explainerTalking = false)
        {
            if (Phase != GamePhase.TurnRunning || IsCorrectLocked) return;
            if (explainerTalking)
            {
                ApplyTalkPenalty();
                return;
            }
            Explainer.Stats.Correct++;
            AddScore(Config.CorrectPoints);
            Emit(new GameEvent(GameEventKind.CorrectGuess) { Player = Explainer, Card = CurrentCard, Delta = Config.CorrectPoints });
            DrawCard();
        }

        public bool SubmitGuess(string guess, bool explainerTalking = false)
        {
            if (Phase != GamePhase.TurnRunning) return false;
            if (!TextNormalizer.Matches(guess, CurrentCard.Word)) return false;
            MarkCorrect(explainerTalking);
            return true;
        }

        public void Pass()
        {
            if (Phase != GamePhase.TurnRunning) return;
            Explainer.Stats.Passes++;
            AddScore(-Config.PassPenalty);
            Emit(new GameEvent(GameEventKind.Passed) { Player = Explainer, Card = CurrentCard, Delta = -Config.PassPenalty });
            DrawCard();
        }

        public void ApplyBeep(Emotion emotion)
        {
            if (Phase != GamePhase.TurnRunning) return;
            Explainer.Stats.Beeps++;
            BeepsOnCard++;
            AddScore(-Config.BeepPenalty);
            Emit(new GameEvent(GameEventKind.Beep) { Player = Explainer, Card = CurrentCard, Feeling = emotion, Delta = -Config.BeepPenalty });
            if (BeepsOnCard >= Config.MaxBeepsPerCard)
            {
                Emit(new GameEvent(GameEventKind.CardBurned) { Player = Explainer, Card = CurrentCard });
                DrawCard();
            }
        }

        public void ApplyReverseBonus()
        {
            if (Phase != GamePhase.TurnRunning) return;
            if (CurrentCard == null || !CurrentCard.IsReverse || _reverseDone) return;
            _reverseDone = true;
            Explainer.Stats.ReverseBonuses++;
            AddScore(Config.ReverseBonus);
            Emit(new GameEvent(GameEventKind.ReverseBonus) { Player = Explainer, Card = CurrentCard, Delta = Config.ReverseBonus });
        }

        /// <summary>Anlatıcı konuştu: ceza yazılır ve kart yanar, yani söylenen kelimeden puan alınamaz.</summary>
        public void ApplyTalkPenalty()
        {
            if (Phase != GamePhase.TurnRunning) return;
            Explainer.Stats.Talks++;
            AddScore(-Config.TalkPenalty);
            Emit(new GameEvent(GameEventKind.Talking) { Player = Explainer, Card = CurrentCard, Delta = -Config.TalkPenalty });
            Emit(new GameEvent(GameEventKind.CardBurned) { Player = Explainer, Card = CurrentCard });
            DrawCard();
            _correctLock = Config.CorrectLockSeconds;
        }

        public void ApplyFreezePenalty()
        {
            if (Phase != GamePhase.TurnRunning) return;
            Explainer.Stats.Freezes++;
            AddScore(-Config.FreezePenalty);
            Emit(new GameEvent(GameEventKind.Frozen) { Player = Explainer, Delta = -Config.FreezePenalty });
        }

        /// <summary>
        /// Tur sonunda (veya tur sırasında) bir kez çağrılır: ortalama hareket eşiği geçtiyse bonus.
        /// Tur bitiş anında da (TurnOver) kabul edilir, çünkü ortalama ancak tur bitince kesinleşir.
        /// </summary>
        public bool ApplyMovementBonus(float averageActivity)
        {
            if (Phase != GamePhase.TurnRunning && Phase != GamePhase.TurnOver) return false;
            if (_movementBonusDone || Explainer == null) return false;
            _movementBonusDone = true;
            if (averageActivity < Config.MovementBonusThreshold) return false;
            Explainer.Stats.MovementBonuses++;
            AddScore(Config.MovementBonus);
            Emit(new GameEvent(GameEventKind.MovementBonus) { Player = Explainer, Delta = Config.MovementBonus });
            return true;
        }

        public void NextTurn()
        {
            if (Phase != GamePhase.TurnOver) return;
            _turnIndex++;
            if (_turnIndex >= _order.Count)
            {
                Phase = GamePhase.GameOver;
                Explainer = null;
                Emit(new GameEvent(GameEventKind.GameOver));
                return;
            }
            EnterTurnReady();
        }

        private void EnterTurnReady()
        {
            Explainer = _order[_turnIndex];
            Phase = GamePhase.TurnReady;
            CurrentCard = null;
            Emit(new GameEvent(GameEventKind.TurnReady) { Player = Explainer });
        }

        private void DrawCard()
        {
            CurrentCard = _deck.Next();
            BeepsOnCard = 0;
            _reverseDone = false;
            Emit(new GameEvent(GameEventKind.CardChanged) { Player = Explainer, Card = CurrentCard });
        }

        private void AddScore(int delta)
        {
            TeamScores[Explainer.Team] += delta;
        }

        private void BuildOrder()
        {
            _order.Clear();
            var teams = new List<Player>[] { new List<Player>(), new List<Player>() };
            foreach (var p in Players) teams[p.Team].Add(p);
            int maxSize = Math.Max(teams[0].Count, teams[1].Count);
            for (int round = 0; round < Config.TurnsPerPlayer; round++)
                for (int i = 0; i < maxSize; i++)
                    for (int t = 0; t < 2; t++)
                        if (i < teams[t].Count) _order.Add(teams[t][i]);
        }

        private void Emit(GameEvent e)
        {
            var h = Event;
            if (h != null) h(e);
        }
    }
}
