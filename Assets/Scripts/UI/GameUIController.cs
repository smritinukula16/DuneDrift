using System.Collections.Generic;
using DuneDrift.Core;
using DuneDrift.Gameplay;
using DuneDrift.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DuneDrift.UI
{
    /// <summary>
    /// All game UI: main menu (over the live desert), HUD, pause, game over and settings, plus floating coin
    /// feedback, trick pop-ups and first-run hints. Screens follow <see cref="GameManager.State"/>.
    ///
    /// The layout is generated once by <see cref="BuildLayout"/> (called from the Editor scene builder) and
    /// saved into the scene, so it can be inspected and tweaked in the Editor.
    /// Gameplay input ignores presses over raycastable UI (buttons, cards) via the input handler's PointerBlocker.
    /// HUD text only rebuilds when a value changes.
    /// </summary>
    public sealed class GameUIController : MonoBehaviour
    {
        [Header("Systems")]
        [SerializeField] private GameManager gameManager;
        [SerializeField] private ScoreSystem score;
        [SerializeField] private CourseDirector course;
        [SerializeField] private PlayerController player;
        [SerializeField] private PlayerInputHandler input;
        [SerializeField] private Canvas canvas;

        [Header("Screens")]
        [SerializeField] private CanvasGroup menuScreen;
        [SerializeField] private CanvasGroup hudScreen;
        [SerializeField] private CanvasGroup pauseScreen;
        [SerializeField] private CanvasGroup gameOverScreen;
        [SerializeField] private CanvasGroup settingsScreen;

        [Header("Menu")]
        [SerializeField] private Button playButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Text menuBestText;

        [Header("HUD")]
        [SerializeField] private Text scoreText;
        [SerializeField] private Text distanceText;
        [SerializeField] private Text coinText;
        [SerializeField] private RectTransform comboRoot;
        [SerializeField] private Text comboText;
        [SerializeField] private Image comboTimer;
        [SerializeField] private Button pauseButton;
        [SerializeField] private Text popupText;
        [SerializeField] private Text hintText;
        [SerializeField] private RectTransform floatingRoot;
        [SerializeField] private Text[] floatingTexts;

        [Header("Pause")]
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button restartButton;
        [SerializeField] private Button pauseMenuButton;

        [Header("Game Over")]
        [SerializeField] private Text gameOverReason;
        [SerializeField] private Text gameOverScore;
        [SerializeField] private Text gameOverDistance;
        [SerializeField] private Text gameOverCoins;
        [SerializeField] private Text gameOverBest;
        [SerializeField] private RectTransform newBestBadge;
        [SerializeField] private Button retryButton;
        [SerializeField] private Button gameOverMenuButton;

        [Header("Settings")]
        [SerializeField] private Button musicToggle;
        [SerializeField] private Button soundToggle;
        [SerializeField] private Button shakeToggle;
        [SerializeField] private Button settingsBackButton;

        [Header("Timing")]
        [SerializeField, Min(0.05f)] private float fadeTime = 0.25f;
        [SerializeField, Min(0f)] private float gameOverDelay = 0.15f;
        [SerializeField, Min(0.2f)] private float popupDuration = 1.6f;

        private readonly List<RaycastResult> raycastResults = new List<RaycastResult>(8);
        private PointerEventData pointerData;
        private float[] floatingAge;
        private Vector2[] floatingStart;
        private int nextFloating;
        private int lastFloating = -1;
        private int floatingValue;
        private float popupAge = 100f;
        private int lastScore = -1, lastDistance = -1, lastCoins = -1, lastMultiplier = -1;
        private bool settingsOpen;
        private float hintTimer;
        private float runTime;
        private bool sawObstacleHint;

        public bool SettingsOpen => settingsOpen;
        public CanvasGroup MenuScreen => menuScreen;
        public CanvasGroup HudScreen => hudScreen;
        public CanvasGroup PauseScreen => pauseScreen;
        public CanvasGroup GameOverScreen => gameOverScreen;
        public CanvasGroup SettingsScreen => settingsScreen;
        public Button PlayButton => playButton;
        public Button RetryButton => retryButton;
        public Button ResumeButton => resumeButton;
        public Button RestartButton => restartButton;
        public Button PauseMenuButton => pauseMenuButton;
        public Button GameOverMenuButton => gameOverMenuButton;
        public Button PauseButton => pauseButton;
        public Button SettingsButton => settingsButton;
        public Text ScoreText => scoreText;
        public Text CoinText => coinText;
        public Text GameOverScoreText => gameOverScore;
        public Text GameOverBestText => gameOverBest;
        public RectTransform NewBestBadge => newBestBadge;

        // ================================================================== lifecycle

        private void Awake()
        {
            playButton.onClick.AddListener(() => gameManager.StartRun());
            settingsButton.onClick.AddListener(() => SetSettingsOpen(true));
            settingsBackButton.onClick.AddListener(() => SetSettingsOpen(false));
            pauseButton.onClick.AddListener(() => gameManager.Pause());
            resumeButton.onClick.AddListener(() => gameManager.Resume());
            restartButton.onClick.AddListener(() => gameManager.RestartRun());
            pauseMenuButton.onClick.AddListener(() => gameManager.ReturnToMenu());
            retryButton.onClick.AddListener(() => gameManager.RestartRun());
            gameOverMenuButton.onClick.AddListener(() => gameManager.ReturnToMenu());
            musicToggle.onClick.AddListener(() => { GameSettings.MusicOn = !GameSettings.MusicOn; RefreshSettings(); });
            soundToggle.onClick.AddListener(() => { GameSettings.SoundOn = !GameSettings.SoundOn; RefreshSettings(); });
            shakeToggle.onClick.AddListener(() => { GameSettings.CameraShakeOn = !GameSettings.CameraShakeOn; RefreshSettings(); });

            floatingAge = new float[floatingTexts.Length];
            floatingStart = new Vector2[floatingTexts.Length];
            for (int i = 0; i < floatingTexts.Length; i++)
            {
                floatingAge[i] = 100f;
                floatingTexts[i].gameObject.SetActive(false);
            }
            popupText.gameObject.SetActive(false);
            hintText.gameObject.SetActive(false);
            comboRoot.gameObject.SetActive(false);

            foreach (CanvasGroup g in new[] { menuScreen, hudScreen, pauseScreen, gameOverScreen, settingsScreen })
                SetVisible(g, false, instant: true);
            RefreshSettings();
            if (canvas != null && canvas.worldCamera == null) canvas.worldCamera = Camera.main;
        }

        private void OnEnable()
        {
            if (gameManager != null) gameManager.StateChanged += OnStateChanged;
            if (score != null)
            {
                score.TrickAwarded += OnTrick;
                score.ComboBroken += OnComboBroken;
            }
            if (course != null) course.CoinCollected += OnCoinCollected;
            if (player != null) player.Landed += OnLanded;
        }

        private void OnDisable()
        {
            if (gameManager != null) gameManager.StateChanged -= OnStateChanged;
            if (score != null)
            {
                score.TrickAwarded -= OnTrick;
                score.ComboBroken -= OnComboBroken;
            }
            if (course != null) course.CoinCollected -= OnCoinCollected;
            if (player != null) player.Landed -= OnLanded;
            if (input != null && input.PointerBlocker == (System.Func<Vector2, bool>)IsPointerOverUI) input.PointerBlocker = null;
        }

        private void Start()
        {
            if (input != null) input.PointerBlocker = IsPointerOverUI;
            OnStateChanged(gameManager.State);
            if (score != null) menuBestText.text = score.BestScore > 0 ? $"BEST  {score.BestScore:N0}" : "";
        }

        // ================================================================== state → screens

        private void OnStateChanged(GameState state)
        {
            if (state != GameState.Ready && settingsOpen) SetSettingsOpen(false);
            SetVisible(menuScreen, state == GameState.Ready && !settingsOpen);
            SetVisible(hudScreen, state == GameState.Playing || state == GameState.Paused || state == GameState.Crashed);
            SetVisible(pauseScreen, state == GameState.Paused);
            pauseButton.gameObject.SetActive(state == GameState.Playing);
            if (state == GameState.GameOver)
            {
                PopulateGameOver();
                SetVisible(gameOverScreen, true);
            }
            else SetVisible(gameOverScreen, false);
            if (state == GameState.Playing && runTime == 0f) hintTimer = 0f;
        }

        private void SetSettingsOpen(bool open)
        {
            settingsOpen = open;
            RefreshSettings();
            SetVisible(settingsScreen, open);
            SetVisible(menuScreen, !open && gameManager.State == GameState.Ready);
        }

        private void RefreshSettings()
        {
            SetToggle(musicToggle, GameSettings.MusicOn);
            SetToggle(soundToggle, GameSettings.SoundOn);
            SetToggle(shakeToggle, GameSettings.CameraShakeOn);
        }

        private static void SetToggle(Button b, bool on)
        {
            if (b == null) return;
            b.targetGraphic.color = on ? UIStyle.WarmOrange : UIStyle.WithAlpha(UIStyle.DeepBrown, 0.55f);
            Text t = b.GetComponentInChildren<Text>();
            if (t != null) t.text = on ? "ON" : "OFF";
        }

        private void PopulateGameOver()
        {
            if (score != null) score.CommitRun();   // results must be final before we show them
            gameOverReason.text = gameManager.LastCrashReason switch
            {
                CrashReason.HitObstacle => "Wiped out on an obstacle",
                CrashReason.FellOutOfWorld => "Lost in the dunes",
                _ => "Rough landing",
            };
            int s = score != null ? score.Score : 0;
            gameOverScore.text = s.ToString("N0");
            gameOverDistance.text = $"{gameManager.Distance:0} m";
            gameOverCoins.text = score != null ? score.Coins.ToString() : "0";
            gameOverBest.text = score != null ? score.BestScore.ToString("N0") : "0";
            newBestBadge.gameObject.SetActive(score != null && score.IsNewBest);
        }

        // Fade helpers -------------------------------------------------------------

        private readonly Dictionary<CanvasGroup, bool> targets = new Dictionary<CanvasGroup, bool>(8);

        private void SetVisible(CanvasGroup g, bool visible, bool instant = false)
        {
            if (g == null) return;
            targets[g] = visible;
            g.interactable = visible;
            g.blocksRaycasts = visible;
            if (visible) g.gameObject.SetActive(true);
            if (instant)
            {
                g.alpha = visible ? 1f : 0f;
                if (!visible) g.gameObject.SetActive(false);
            }
        }

        private void UpdateFades(float dt)
        {
            foreach (KeyValuePair<CanvasGroup, bool> pair in targets)
            {
                CanvasGroup g = pair.Key;
                float goal = pair.Value ? 1f : 0f;
                if (Mathf.Approximately(g.alpha, goal))
                {
                    if (!pair.Value && g.gameObject.activeSelf) g.gameObject.SetActive(false);
                    continue;
                }
                float speed = dt / fadeTime;
                if (g == gameOverScreen && pair.Value && gameManager.TimeSinceGameOver < gameOverDelay) speed = 0f;
                g.alpha = Mathf.MoveTowards(g.alpha, goal, speed);
            }
        }

        // ================================================================== per frame

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            UpdateFades(dt);
            if (gameManager.State == GameState.Playing) runTime += Time.deltaTime;
            UpdateHud();
            UpdateFloating(dt);
            UpdatePopup(dt);
            UpdateHints(dt);
        }

        private void UpdateHud()
        {
            if (score == null) return;
            int s = score.Score;
            if (s != lastScore) { lastScore = s; scoreText.text = s.ToString("N0"); }
            int d = Mathf.FloorToInt(gameManager.Distance);
            if (d != lastDistance) { lastDistance = d; distanceText.text = d + " m"; }
            int c = score.Coins;
            if (c != lastCoins) { lastCoins = c; coinText.text = c.ToString(); }

            int m = score.Multiplier;
            if (m != lastMultiplier)
            {
                lastMultiplier = m;
                comboRoot.gameObject.SetActive(m > 1);
                comboText.text = "x" + m;
            }
            if (m > 1) comboTimer.fillAmount = Mathf.Clamp01(score.ComboTimeRemaining / Mathf.Max(0.01f, score.ComboTimeout));
        }

        // Floating "+10" over collected coins ---------------------------------------

        private void OnCoinCollected(Vector3 worldPos, int total)
        {
            if (floatingTexts.Length == 0 || canvas == null) return;
            Camera cam = canvas.worldCamera != null ? canvas.worldCamera : Camera.main;
            Vector2 screen = cam.WorldToScreenPoint(worldPos);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(floatingRoot, screen, canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : cam, out Vector2 local))
                return;
            // Rapid pickups merge into one rising counter (+10, +20, +30…) instead of overlapping labels.
            int value = score != null ? score.CoinValue : 10;
            int i;
            if (lastFloating >= 0 && floatingAge[lastFloating] < 0.35f)
            {
                i = lastFloating;
                floatingValue += value;
            }
            else
            {
                i = nextFloating;
                nextFloating = (nextFloating + 1) % floatingTexts.Length;
                floatingValue = value;
            }
            lastFloating = i;
            floatingAge[i] = 0f;
            floatingStart[i] = local + new Vector2(0f, 40f);
            Text t = floatingTexts[i];
            t.text = "+" + floatingValue;
            t.gameObject.SetActive(true);
        }

        private void UpdateFloating(float dt)
        {
            for (int i = 0; i < floatingTexts.Length; i++)
            {
                if (floatingAge[i] >= 0.7f) continue;
                floatingAge[i] += dt;
                float t = Mathf.Clamp01(floatingAge[i] / 0.7f);
                Text text = floatingTexts[i];
                text.rectTransform.anchoredPosition = floatingStart[i] + new Vector2(0f, 90f * (1f - (1f - t) * (1f - t)));
                text.color = UIStyle.WithAlpha(UIStyle.SandBeige, 1f - t * t);
                if (t >= 1f) text.gameObject.SetActive(false);
            }
        }

        // Trick pop-ups ------------------------------------------------------------

        private void OnTrick(TrickAward award)
        {
            popupText.text = award.Multiplier > 1 ? $"{award.Label}\n+{award.Points}  x{award.Multiplier}" : $"{award.Label}\n+{award.Points}";
            popupAge = 0f;
            popupText.gameObject.SetActive(true);
        }

        private void OnComboBroken()
        {
            if (gameManager.State != GameState.Playing) return;
            popupText.text = "Combo lost";
            popupAge = 0f;
            popupText.gameObject.SetActive(true);
        }

        private void UpdatePopup(float dt)
        {
            if (popupAge >= popupDuration) return;
            popupAge += dt;
            float t = popupAge / popupDuration;
            float scale = popupAge < 0.15f ? Mathf.Lerp(0.8f, 1f, popupAge / 0.15f) : 1f;
            popupText.rectTransform.localScale = new Vector3(scale, scale, 1f);
            popupText.color = UIStyle.WithAlpha(UIStyle.White, Mathf.Clamp01(3f * (1f - t)));
            if (popupAge >= popupDuration) popupText.gameObject.SetActive(false);
        }

        // First-run hints ------------------------------------------------------------

        private void OnLanded(LandingInfo info)
        {
            if (info.Flips > 0 && !GameSettings.TutorialDone)
            {
                GameSettings.TutorialDone = true;
                ShowHint("Clean landings keep your combo going", 2.5f);
            }
        }

        private void ShowHint(string text, float seconds)
        {
            if (hintText.text != text) hintText.text = text;
            hintText.gameObject.SetActive(true);
            hintTimer = seconds;
        }

        private void UpdateHints(float dt)
        {
            if (gameManager.State != GameState.Playing)
            {
                hintText.gameObject.SetActive(false);
                return;
            }
            if (!GameSettings.TutorialDone && player != null)
            {
                if (player.JumpCount == 0 && runTime > 0.6f && runTime < 9f) ShowHint("Tap or press Space to jump", 0.2f);
                else if (player.JumpCount > 0 && !player.IsGrounded && player.AirTime > 0.1f) ShowHint("Hold to backflip  ·  release before landing", 0.6f);
                else if (!sawObstacleHint && course != null && ObstacleAhead(22f))
                {
                    sawObstacleHint = true;
                    ShowHint("Jump over rocks and cacti", 2f);
                }
            }
            if (hintTimer > 0f)
            {
                hintTimer -= dt;
                if (hintTimer <= 0f) hintText.gameObject.SetActive(false);
            }
        }

        private bool ObstacleAhead(float range)
        {
            float x = player.transform.position.x;
            IReadOnlyList<Obstacle> obs = course.ActiveObstacles;
            for (int i = 0; i < obs.Count; i++)
                if (obs[i].StartX > x && obs[i].StartX < x + range) return true;
            return false;
        }

        // ================================================================== input blocking

        /// <summary>True if a pointer press at <paramref name="screenPos"/> lands on raycastable UI.</summary>
        public bool IsPointerOverUI(Vector2 screenPos)
        {
            EventSystem es = EventSystem.current;
            if (es == null) return false;
            pointerData ??= new PointerEventData(es);
            pointerData.position = screenPos;
            raycastResults.Clear();
            es.RaycastAll(pointerData, raycastResults);
            return raycastResults.Count > 0;
        }

        // ================================================================== layout (Editor-time)

        /// <summary>
        /// Creates the full UI hierarchy under this object's canvas and assigns all references.
        /// Called by the scene builder; the result is saved into the scene.
        /// </summary>
        public void BuildLayout(GameManager gm, ScoreSystem scoreSystem, CourseDirector courseDirector, PlayerController rider,
                                PlayerInputHandler inputHandler, Canvas targetCanvas, Font titleFont, Font font, Sprite rounded, Sprite circle,
                                Sprite coinIcon, Sprite pauseIcon, Sprite vignette)
        {
            gameManager = gm; score = scoreSystem; course = courseDirector; player = rider; input = inputHandler; canvas = targetCanvas;
            Color beige = UIStyle.SandBeige, orange = UIStyle.WarmOrange, brown = UIStyle.DeepBrown, purple = UIStyle.MutedPurple, white = UIStyle.White;
            Vector2 C = new Vector2(0.5f, 0.5f), TL = new Vector2(0f, 1f), TR = new Vector2(1f, 1f), TC = new Vector2(0.5f, 1f), BC = new Vector2(0.5f, 0f), ML = new Vector2(0f, 0.5f), BL = new Vector2(0f, 0f);
            float pad = UIStyle.ScreenPadding;

            RectTransform safe = UIFactory.Stretch("SafeArea", canvas.transform);
            safe.gameObject.AddComponent<SafeAreaFitter>();

            // ---------------- MENU (over the live desert) ----------------
            menuScreen = MakeScreen("MainMenu", safe);
            RectTransform vig = UIFactory.Stretch("Vignette", menuScreen.transform);
            vig.anchorMax = new Vector2(0.62f, 1f);
            UIFactory.Image(vig, vignette, UIStyle.WithAlpha(brown, 0.62f));
            UIFactory.Label("Title", menuScreen.transform, titleFont, UIFactory.Track("DUNE DRIFT", 1), UIStyle.TitleSize, white, TextAnchor.MiddleLeft,
                            ML, ML, new Vector2(140f, 190f), new Vector2(1100f, 160f), FontStyle.Normal, shadow: true);
            UIFactory.Label("Subtitle", menuScreen.transform, titleFont, UIFactory.Track("an endless desert ride", 0), 40, white, TextAnchor.MiddleLeft,
                            ML, ML, new Vector2(146f, 92f), new Vector2(900f, 60f), FontStyle.Normal, shadow: true);
            RectTransform rule = UIFactory.Rect("Rule", menuScreen.transform, ML, ML, new Vector2(146f, 44f), new Vector2(120f, 4f));
            UIFactory.Image(rule, null, orange);
            playButton = UIFactory.Button("PlayButton", menuScreen.transform, font, UIFactory.Track("PLAY", 1), rounded, orange, white,
                                          ML, ML, new Vector2(140f, -70f), new Vector2(400f, 112f), 46);
            settingsButton = UIFactory.Button("SettingsButton", menuScreen.transform, font, UIFactory.Track("SETTINGS", 0), rounded, UIStyle.WithAlpha(beige, 0.92f), brown,
                                              ML, ML, new Vector2(140f, -205f), new Vector2(400f, 92f), 34);
            menuBestText = UIFactory.Label("Best", menuScreen.transform, font, "", 32, beige, TextAnchor.MiddleLeft,
                                           ML, ML, new Vector2(146f, -320f), new Vector2(600f, 50f), FontStyle.Normal, shadow: true);
            UIFactory.Label("Hint", menuScreen.transform, font, "Tap anywhere or press Space to ride   ·   Hold in the air to backflip", UIStyle.SmallSize,
                            UIStyle.WithAlpha(white, 0.85f), TextAnchor.MiddleCenter, BC, BC, new Vector2(0f, pad + 10f), new Vector2(1400f, 50f), FontStyle.Normal, shadow: true);

            // ---------------- HUD ----------------
            hudScreen = MakeScreen("HUD", safe);
            hudScreen.blocksRaycasts = false;
            scoreText = UIFactory.Label("Score", hudScreen.transform, font, "0", 58, white, TextAnchor.UpperLeft,
                                        TL, TL, new Vector2(pad + 8f, -pad + 6f), new Vector2(600f, 80f), FontStyle.Normal, shadow: true);
            distanceText = UIFactory.Label("Distance", hudScreen.transform, font, "0 m", 30, beige, TextAnchor.UpperLeft,
                                           TL, TL, new Vector2(pad + 10f, -pad - 74f), new Vector2(400f, 50f), FontStyle.Normal, shadow: true);

            pauseButton = UIFactory.Button("PauseButton", hudScreen.transform, font, null, circle, UIStyle.WithAlpha(brown, 0.55f), white,
                                           TR, TR, new Vector2(-pad, -pad + 8f), new Vector2(100f, 100f));
            RectTransform pIcon = UIFactory.Rect("Icon", pauseButton.transform, C, C, Vector2.zero, new Vector2(44f, 44f));
            UIFactory.Image(pIcon, pauseIcon, white);

            RectTransform coinRoot = UIFactory.Rect("Coins", hudScreen.transform, TR, TR, new Vector2(-pad - 130f, -pad + 4f), new Vector2(260f, 90f));
            RectTransform cIcon = UIFactory.Rect("CoinIcon", coinRoot, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0f), new Vector2(58f, 58f));
            UIFactory.Image(cIcon, coinIcon, white);
            coinText = UIFactory.Label("CoinCount", coinRoot, font, "0", 46, white, TextAnchor.MiddleRight,
                                       new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-74f, -2f), new Vector2(180f, 70f), FontStyle.Normal, shadow: true);

            comboRoot = UIFactory.Rect("Combo", hudScreen.transform, TC, TC, new Vector2(0f, -pad + 6f), new Vector2(170f, 74f));
            UIFactory.Image(comboRoot, rounded, orange);
            RectTransform comboLabel = UIFactory.Stretch("Label", comboRoot);
            comboText = UIFactory.Label(comboLabel, font, "x2", 42, white, TextAnchor.MiddleCenter, FontStyle.Normal);
            RectTransform timerRt = UIFactory.Rect("Timer", comboRoot, BC, new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(150f, 8f));
            comboTimer = UIFactory.Image(timerRt, rounded, UIStyle.WithAlpha(white, 0.85f));
            comboTimer.type = UnityEngine.UI.Image.Type.Filled;
            comboTimer.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;

            popupText = UIFactory.Label("TrickPopup", hudScreen.transform, font, "", 44, white, TextAnchor.MiddleCenter,
                                        C, C, new Vector2(0f, 250f), new Vector2(1200f, 140f), FontStyle.Normal, shadow: true);
            hintText = UIFactory.Label("Hint", hudScreen.transform, font, "", 32, white, TextAnchor.MiddleCenter,
                                       BC, BC, new Vector2(0f, pad + 30f), new Vector2(1300f, 60f), FontStyle.Normal, shadow: true);
            floatingRoot = UIFactory.Stretch("FloatingText", hudScreen.transform);
            floatingTexts = new Text[10];
            for (int i = 0; i < floatingTexts.Length; i++)
                floatingTexts[i] = UIFactory.Label("Float" + i, floatingRoot, font, "+10", 36, beige, TextAnchor.MiddleCenter,
                                                   C, C, Vector2.zero, new Vector2(160f, 50f), FontStyle.Normal, shadow: true);

            // ---------------- PAUSE ----------------
            pauseScreen = MakeScreen("PauseMenu", safe);
            Dim(pauseScreen.transform, brown, 0.55f);
            RectTransform pauseCard = Card(pauseScreen.transform, rounded, new Vector2(620f, 600f));
            UIFactory.Label("Title", pauseCard, titleFont, UIFactory.Track("PAUSED", 1), UIStyle.HeadingSize, brown, TextAnchor.MiddleCenter,
                            TC, TC, new Vector2(0f, -60f), new Vector2(560f, 90f), FontStyle.Normal);
            resumeButton = UIFactory.Button("Resume", pauseCard, font, "Resume", rounded, orange, white, TC, TC, new Vector2(0f, -190f), new Vector2(460f, 100f));
            restartButton = UIFactory.Button("Restart", pauseCard, font, "Restart", rounded, purple, white, TC, TC, new Vector2(0f, -310f), new Vector2(460f, 96f), 36);
            pauseMenuButton = UIFactory.Button("MainMenu", pauseCard, font, "Main Menu", rounded, UIStyle.WithAlpha(brown, 0.9f), beige, TC, TC, new Vector2(0f, -426f), new Vector2(460f, 96f), 36);

            // ---------------- GAME OVER ----------------
            gameOverScreen = MakeScreen("GameOver", safe);
            Dim(gameOverScreen.transform, brown, 0.5f);
            RectTransform goCard = Card(gameOverScreen.transform, rounded, new Vector2(820f, 850f));
            UIFactory.Label("Title", goCard, titleFont, UIFactory.Track("RUN OVER", 1), UIStyle.HeadingSize, brown, TextAnchor.MiddleCenter,
                            TC, TC, new Vector2(0f, -62f), new Vector2(760f, 80f), FontStyle.Normal);
            gameOverReason = UIFactory.Label("Reason", goCard, font, "", 28, purple, TextAnchor.MiddleCenter, TC, TC, new Vector2(0f, -132f), new Vector2(760f, 44f));
            gameOverScore = UIFactory.Label("Score", goCard, font, "0", 100, orange, TextAnchor.MiddleCenter, TC, TC, new Vector2(0f, -205f), new Vector2(760f, 120f), FontStyle.Normal);
            newBestBadge = UIFactory.Rect("NewBest", goCard, TC, C, new Vector2(0f, -345f), new Vector2(210f, 48f));
            UIFactory.Image(newBestBadge, rounded, purple);
            UIFactory.Label(UIFactory.Stretch("Label", newBestBadge), font, "NEW BEST", 24, white, TextAnchor.MiddleCenter, FontStyle.Normal);
            gameOverDistance = StatRow(goCard, font, "Distance", -412f, brown, purple, rounded, beige);
            gameOverCoins = StatRow(goCard, font, "Coins", -478f, brown, purple, rounded, beige);
            gameOverBest = StatRow(goCard, font, "Best score", -544f, brown, purple, rounded, beige);
            retryButton = UIFactory.Button("Retry", goCard, font, "Retry", rounded, orange, white, BC, BC, new Vector2(-180f, 56f), new Vector2(330f, 104f), 44);
            gameOverMenuButton = UIFactory.Button("MainMenu", goCard, font, "Main Menu", rounded, purple, white, BC, BC, new Vector2(180f, 56f), new Vector2(330f, 104f), 36);
            UIFactory.Label("Hint", gameOverScreen.transform, font, "Space or tap to retry", UIStyle.SmallSize, UIStyle.WithAlpha(beige, 0.9f), TextAnchor.MiddleCenter,
                            BC, BC, new Vector2(0f, pad - 10f), new Vector2(800f, 44f), FontStyle.Normal, shadow: true);

            // ---------------- SETTINGS ----------------
            settingsScreen = MakeScreen("Settings", safe);
            Dim(settingsScreen.transform, brown, 0.45f);
            RectTransform setCard = Card(settingsScreen.transform, rounded, new Vector2(700f, 620f));
            UIFactory.Label("Title", setCard, titleFont, UIFactory.Track("SETTINGS", 1), UIStyle.HeadingSize, brown, TextAnchor.MiddleCenter,
                            TC, TC, new Vector2(0f, -62f), new Vector2(640f, 80f), FontStyle.Normal);
            musicToggle = ToggleRow(setCard, font, rounded, "Music", -170f);
            soundToggle = ToggleRow(setCard, font, rounded, "Sound effects", -270f);
            shakeToggle = ToggleRow(setCard, font, rounded, "Camera shake", -370f);
            settingsBackButton = UIFactory.Button("Back", setCard, font, "Back", rounded, orange, white, BC, BC, new Vector2(0f, 56f), new Vector2(360f, 100f));
        }

        private static CanvasGroup MakeScreen(string name, Transform parent)
        {
            RectTransform rt = UIFactory.Stretch(name, parent);
            return rt.gameObject.AddComponent<CanvasGroup>();
        }

        private static void Dim(Transform parent, Color color, float alpha)
        {
            RectTransform rt = UIFactory.Stretch("Dim", parent);
            UIFactory.Image(rt, null, UIStyle.WithAlpha(color, alpha));   // not raycastable: taps outside cards reach gameplay
        }

        private static RectTransform Card(Transform parent, Sprite rounded, Vector2 size)
        {
            RectTransform rt = UIFactory.Rect("Card", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size);
            UIFactory.Image(rt, rounded, UIStyle.WithAlpha(UIStyle.SandBeige, 0.97f), raycast: true);
            return rt;
        }

        private static Text StatRow(RectTransform card, Font font, string label, float y, Color valueColor, Color labelColor, Sprite rounded, Color beige)
        {
            Vector2 tc = new Vector2(0.5f, 1f);
            RectTransform row = UIFactory.Rect(label + "Row", card, tc, tc, new Vector2(0f, y), new Vector2(600f, 58f));
            UIFactory.Image(row, rounded, UIStyle.WithAlpha(UIStyle.White, 0.45f));
            UIFactory.Label("Label", row, font, label, 32, labelColor, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(28f, 0f), new Vector2(320f, 50f));
            return UIFactory.Label("Value", row, font, "0", 34, valueColor, TextAnchor.MiddleRight, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-28f, 0f), new Vector2(300f, 50f), FontStyle.Bold);
        }

        private static Button ToggleRow(RectTransform card, Font font, Sprite rounded, string label, float y)
        {
            Vector2 tc = new Vector2(0.5f, 1f);
            RectTransform row = UIFactory.Rect(label + "Row", card, tc, tc, new Vector2(0f, y), new Vector2(560f, 80f));
            UIFactory.Label("Label", row, font, label, 36, UIStyle.DeepBrown, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(360f, 60f));
            return UIFactory.Button("Toggle", row, font, "ON", rounded, UIStyle.WarmOrange, UIStyle.White,
                                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(150f, 70f), 32);
        }
    }
}
