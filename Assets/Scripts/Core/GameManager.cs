using System;
using DuneDrift.Player;
using DuneDrift.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DuneDrift.Core
{
    /// <summary>
    /// Owns the run lifecycle and tracks distance travelled:
    ///   Ready (main menu over the live desert) → Playing ⇄ Paused
    ///             Playing → Crashed (rider slides to a stop) → GameOver → (restart) Ready
    /// Routes "meta" input (start / pause / resume / restart). Gameplay systems read state from here
    /// instead of talking to each other directly.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class GameManager : MonoBehaviour
    {
        /// <summary>The GameManager of the currently loaded gameplay scene (null when none).</summary>
        public static GameManager Instance { get; private set; }

        [Header("References")]
        [SerializeField] private PlayerController player;
        [SerializeField] private PlayerInputHandler input;
        [SerializeField] private TerrainGenerator terrain;
        [SerializeField] private ScoreSystem score;

        [Header("Run Rules")]
        [Tooltip("Start riding immediately instead of waiting for the first jump/tap.")]
        [SerializeField] private bool autoStart = false;

        [Tooltip("Safety net: the run ends if the player ends up this far below the terrain surface.")]
        [SerializeField, Min(1f)] private float fallOutDepth = 10f;

        [Tooltip("How long the crash slide lasts before the Game Over screen.")]
        [SerializeField, Min(0f)] private float crashToGameOverDelay = 1.6f;

        [Tooltip("Pause automatically when the app is backgrounded (mobile) or loses focus (standalone builds).")]
        [SerializeField] private bool pauseWhenAppInactive = true;

        /// <summary>Raised whenever <see cref="State"/> changes.</summary>
        public event Action<GameState> StateChanged;

        public GameState State { get; private set; } = GameState.Ready;

        /// <summary>Horizontal distance (world units ≈ metres) travelled since the run started.</summary>
        public float Distance { get; private set; }

        /// <summary>Best distance this session (not persisted yet).</summary>
        public static float SessionBestDistance { get; private set; }

        public PlayerController Player => player;
        public PlayerInputHandler InputHandler => input;
        public TerrainGenerator Terrain => terrain;
        public ScoreSystem Score => score;
        public CrashReason LastCrashReason { get; private set; }

        private float startX;
        private float crashTimer;
        private float gameOverTime;

        /// <summary>Set by <see cref="RestartRun"/>: the reloaded scene skips the menu and starts riding.</summary>
        private static bool startRunOnLoad;

        [Tooltip("Ignore 'press anywhere to retry' this long after Game Over appears (avoids accidental skips).")]
        [SerializeField, Min(0f)] private float retryInputDelay = 0.8f;

        /// <summary>Seconds (unscaled) since the Game Over screen appeared.</summary>
        public float TimeSinceGameOver => State == GameState.GameOver ? Time.unscaledTime - gameOverTime : 0f;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[GameManager] A second GameManager was found in the scene and disabled.", this);
                enabled = false;
                return;
            }

            Instance = this;

            if (player == null) Debug.LogError("[GameManager] Player reference is missing.", this);
            if (terrain == null) Debug.LogError("[GameManager] Terrain reference is missing.", this);
            if (input == null && player != null) input = player.GetComponent<PlayerInputHandler>();
            if (score == null) score = GetComponent<ScoreSystem>();
        }

        private void OnEnable()
        {
            if (player != null) player.Crashed += HandlePlayerCrashed;
            if (input == null) return;
            input.JumpPressed += HandlePrimaryPressed;
            input.RestartPressed += RestartRun;
            input.PausePressed += TogglePause;
        }

        private void OnDisable()
        {
            if (player != null) player.Crashed -= HandlePlayerCrashed;
            if (input == null) return;
            input.JumpPressed -= HandlePrimaryPressed;
            input.RestartPressed -= RestartRun;
            input.PausePressed -= TogglePause;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (State == GameState.Paused) Time.timeScale = 1f;   // never leak a frozen timescale
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && pauseWhenAppInactive) Pause();
        }

        private void OnApplicationFocus(bool focused)
        {
            // Not in the Editor: clicking the Inspector while tuning shouldn't pause the game.
            if (!focused && pauseWhenAppInactive && !Application.isEditor) Pause();
        }

        private void Start()
        {
            if (player != null) startX = player.transform.position.x;
            if (autoStart || startRunOnLoad)
            {
                startRunOnLoad = false;
                StartRun();
            }
        }

        private void Update()
        {
            if (player == null) return;

            if (State == GameState.Crashed)
            {
                crashTimer -= Time.deltaTime;
                if (crashTimer <= 0f) EndRun();
                return;
            }

            if (State != GameState.Playing) return;

            Vector2 p = player.transform.position;
            Distance = Mathf.Max(Distance, p.x - startX);

            // Safety net: should never trigger with valid terrain.
            if (terrain != null && p.y < terrain.GetHeight(p.x) - fallOutDepth)
            {
                player.Crash(CrashReason.FellOutOfWorld);
            }
        }

        /// <summary>Begins the run (Ready → Playing). Ignored in any other state.</summary>
        public void StartRun()
        {
            if (State != GameState.Ready) return;
            if (player != null)
            {
                startX = player.transform.position.x;
                player.BeginRun();
            }
            Distance = 0f;
            SetState(GameState.Playing);
        }

        /// <summary>Pauses a run in progress (Playing → Paused). Freezes time.</summary>
        public void Pause()
        {
            if (State != GameState.Playing) return;
            Time.timeScale = 0f;
            if (player != null) player.AcceptsInput = false;
            SetState(GameState.Paused);
        }

        /// <summary>Resumes a paused run (Paused → Playing).</summary>
        public void Resume()
        {
            if (State != GameState.Paused) return;
            Time.timeScale = 1f;
            if (player != null)
            {
                player.AcceptsInput = true;
                player.SuppressInputThisFrame();   // the resume press must not also jump
            }
            SetState(GameState.Playing);
        }

        public void TogglePause()
        {
            if (State == GameState.Playing) Pause();
            else if (State == GameState.Paused) Resume();
        }

        /// <summary>Ends the run (Playing/Crashed → GameOver) and freezes the player.</summary>
        public void EndRun()
        {
            if (State != GameState.Playing && State != GameState.Crashed) return;
            if (player != null) player.StopRun();
            SessionBestDistance = Mathf.Max(SessionBestDistance, Distance);
            gameOverTime = Time.unscaledTime;
            SetState(GameState.GameOver);
        }

        /// <summary>Reloads the scene and immediately starts a fresh run (Retry / Restart).</summary>
        public void RestartRun()
        {
            startRunOnLoad = true;
            ReloadScene();
        }

        /// <summary>Reloads the scene into the main menu.</summary>
        public void ReturnToMenu()
        {
            startRunOnLoad = false;
            ReloadScene();
        }

        private void ReloadScene()
        {
            Time.timeScale = 1f;
            if (State == GameState.Playing) SessionBestDistance = Mathf.Max(SessionBestDistance, Distance);
            Scene active = SceneManager.GetActiveScene();
            SceneManager.LoadScene(active.buildIndex >= 0 ? active.buildIndex : 0);
        }

        // The primary action (jump/tap/click) also starts, resumes and restarts.
        private void HandlePrimaryPressed()
        {
            switch (State)
            {
                case GameState.Ready: StartRun(); break;
                case GameState.Paused: Resume(); break;
                case GameState.GameOver:
                    if (TimeSinceGameOver >= retryInputDelay) RestartRun();
                    break;
            }
        }

        private void HandlePlayerCrashed(CrashReason reason, LandingInfo landing)
        {
            if (State != GameState.Playing) return;
            LastCrashReason = reason;
            crashTimer = crashToGameOverDelay;
            SetState(GameState.Crashed);
        }

        private void SetState(GameState next)
        {
            if (State == next) return;
            State = next;
            StateChanged?.Invoke(next);
        }
    }
}
