using System;
using DuneDrift.Player;
using UnityEngine;

namespace DuneDrift.Core
{
    /// <summary>One scored event, for HUD pop-ups.</summary>
    public struct TrickAward
    {
        public string Label;
        public int Points;       // after multiplier
        public int Multiplier;   // multiplier applied
        public int Flips;
        public LandingQuality Quality;
    }

    /// <summary>
    /// Scoring rules:
    /// - Distance: <see cref="pointsPerMeter"/> per metre (never multiplied).
    /// - Jump: air time × <see cref="airPointsPerSecond"/> for jumps longer than <see cref="minAirTimeForPoints"/>.
    /// - Backflips: <see cref="flipPoints"/> × n² for n flips in one jump (doubles are worth 4×).
    /// - Landing bonus: Perfect / Good landings add a flat bonus.
    /// - Combo: trick points are multiplied by the current multiplier. Each landed flip raises it by 1
    ///   (max <see cref="maxMultiplier"/>). It resets on a sloppy landing, a crash, or after
    ///   <see cref="comboTimeout"/> seconds on the ground without another flip.
    /// - Coins: <see cref="coinValue"/> each (never multiplied); counted separately for the HUD.
    /// - Best score: saved in PlayerPrefs when a run ends.
    /// </summary>
    public sealed class ScoreSystem : MonoBehaviour
    {
        public const string BestScoreKey = "DuneDrift.BestScore";

        /// <summary>Tests switch this off so they never overwrite the player's saved best.</summary>
        public static bool PersistenceEnabled { get; set; } = true;

        [SerializeField] private GameManager gameManager;
        [SerializeField] private PlayerController player;

        [Header("Points")]
        [SerializeField, Min(0f)] private float pointsPerMeter = 1f;
        [SerializeField, Min(0f)] private float airPointsPerSecond = 40f;
        [SerializeField, Min(0f)] private float minAirTimeForPoints = 0.35f;
        [SerializeField, Min(0)] private int flipPoints = 250;
        [SerializeField, Min(0)] private int perfectLandingBonus = 150;
        [SerializeField, Min(0)] private int goodLandingBonus = 50;

        [SerializeField, Min(0)] private int coinValue = 10;

        [Header("Combo")]
        [SerializeField, Min(1)] private int maxMultiplier = 8;
        [SerializeField, Min(0.1f)] private float comboTimeout = 2.5f;

        public event Action<TrickAward> TrickAwarded;
        public event Action ComboBroken;

        /// <summary>Always derived from GameManager.Distance, so every screen shows the same total.</summary>
        public int DistancePoints => gameManager != null ? Mathf.FloorToInt(gameManager.Distance * pointsPerMeter) : 0;
        public int TrickPoints { get; private set; }
        public int Coins { get; private set; }
        public int CoinPoints => Coins * coinValue;
        public int CoinValue => coinValue;
        public int Score => DistancePoints + TrickPoints + CoinPoints;
        /// <summary>Raised whenever coins change (argument: new total).</summary>
        public event Action<int> CoinsChanged;
        public int Multiplier { get; private set; } = 1;
        public float ComboTimeRemaining { get; private set; }
        public float ComboTimeout => comboTimeout;
        public int BestScore { get; private set; }
        public bool IsNewBest { get; private set; }
        public int TotalFlips { get; private set; }
        public int PerfectLandings { get; private set; }

        private void Awake()
        {
            if (gameManager == null) gameManager = GetComponent<GameManager>();
            if (player == null && gameManager != null) player = gameManager.Player;
            BestScore = PersistenceEnabled ? PlayerPrefs.GetInt(BestScoreKey, 0) : 0;
        }

        private void OnEnable()
        {
            if (player != null)
            {
                player.Landed += OnLanded;
                player.Crashed += OnCrashed;
            }
            if (gameManager != null) gameManager.StateChanged += OnStateChanged;
        }

        private void OnDisable()
        {
            if (player != null)
            {
                player.Landed -= OnLanded;
                player.Crashed -= OnCrashed;
            }
            if (gameManager != null) gameManager.StateChanged -= OnStateChanged;
        }

        private void Update()
        {
            if (gameManager == null || gameManager.State != GameState.Playing) return;

            if (Multiplier > 1 && player != null && player.IsGrounded)
            {
                ComboTimeRemaining -= Time.deltaTime;
                if (ComboTimeRemaining <= 0f) BreakCombo();
            }
        }

        /// <summary>Scores a landing. Public so rules can be unit-tested without physics.</summary>
        public TrickAward ScoreLanding(LandingInfo info)
        {
            int basePoints = 0;
            string label = null;

            bool scoredAir = info.AirTime >= minAirTimeForPoints;
            if (scoredAir)
            {
                basePoints += Mathf.RoundToInt(info.AirTime * airPointsPerSecond);
                label = $"Air {info.AirTime:0.0}s";
            }

            if (info.Flips > 0)
            {
                basePoints += flipPoints * info.Flips * info.Flips;
                label = info.Flips == 1 ? "Backflip" : $"{info.Flips}x Backflip";
                TotalFlips += info.Flips;
            }

            if (scoredAir || info.Flips > 0)
            {
                if (info.Quality == LandingQuality.Perfect)
                {
                    basePoints += perfectLandingBonus;
                    label += " + Perfect landing";
                    PerfectLandings++;
                }
                else if (info.Quality == LandingQuality.Good)
                {
                    basePoints += goodLandingBonus;
                    label += " + Clean landing";
                }
            }

            if (info.Quality == LandingQuality.Sloppy)
            {
                BreakCombo();
                if (label != null) label += " (sloppy)";
            }

            int applied = Multiplier;
            int points = basePoints * applied;
            TrickPoints += points;

            if (info.Flips > 0 && info.Quality != LandingQuality.Sloppy)
            {
                Multiplier = Mathf.Min(maxMultiplier, Multiplier + info.Flips);
                ComboTimeRemaining = comboTimeout;
            }

            var award = new TrickAward
            {
                Label = label,
                Points = points,
                Multiplier = applied,
                Flips = info.Flips,
                Quality = info.Quality,
            };
            if (points > 0) TrickAwarded?.Invoke(award);
            return award;
        }

        private void OnLanded(LandingInfo info) => ScoreLanding(info);

        /// <summary>Adds one collected coin. Callers guarantee each coin is reported once.</summary>
        public void AddCoin()
        {
            Coins++;
            CoinsChanged?.Invoke(Coins);
        }

        private void OnCrashed(CrashReason reason, LandingInfo info) => BreakCombo();

        private void BreakCombo()
        {
            if (Multiplier <= 1) return;
            Multiplier = 1;
            ComboTimeRemaining = 0f;
            ComboBroken?.Invoke();
        }

        private bool runCommitted;

        private void OnStateChanged(GameState state)
        {
            if (state == GameState.GameOver) CommitRun();
        }

        /// <summary>
        /// Finalises the run: updates and saves the best score. Idempotent, so any system (e.g. the Game Over
        /// screen) can call it before reading results without depending on event subscription order.
        /// </summary>
        public void CommitRun()
        {
            if (runCommitted) return;
            runCommitted = true;
            if (Score > BestScore)
            {
                BestScore = Score;
                IsNewBest = true;
                if (PersistenceEnabled)
                {
                    PlayerPrefs.SetInt(BestScoreKey, BestScore);
                    PlayerPrefs.Save();
                }
            }
        }
    }
}
