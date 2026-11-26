using DuneDrift.Core;
using DuneDrift.Gameplay;
using DuneDrift.Player;
using DuneDrift.Visuals;
using UnityEngine;

namespace DuneDrift.Audio
{
    /// <summary>
    /// Plays music, ambience and SFX in response to gameplay events. No other system references audio
    /// directly, except UI buttons calling <see cref="PlayButton"/>.
    /// - Music: one looping source, ducked while paused and on the menu.
    /// - Ambience: sand hiss follows riding speed while grounded; wind follows gusts.
    /// - SFX: a small pool of one-shot sources with slight pitch variation. Consecutive coins climb in pitch.
    /// Respects GameSettings (music / sound on-off).
    /// </summary>
    public sealed class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        [SerializeField] private AudioLibrary library;
        [SerializeField] private GameManager gameManager;
        [SerializeField] private PlayerController player;
        [SerializeField] private CourseDirector course;
        [SerializeField, Range(2, 16)] private int sfxVoices = 8;

        private AudioSource music, sand, wind;
        private AudioSource[] voices;
        private int nextVoice;
        private int coinStreak;
        private float lastCoinTime = -10f;
        private float musicLevel;
        private static readonly int[] CoinSteps = { 0, 2, 4, 7, 9, 12, 14, 16 };   // major pentatonic

        public AudioLibrary Library => library;
        /// <summary>Name of the last SFX clip played (diagnostics/tests).</summary>
        public string LastSfx { get; private set; }
        public int SfxPlayed { get; private set; }

        private void Awake()
        {
            Instance = this;
            music = CreateSource("Music", true);
            sand = CreateSource("SandAmbience", true);
            wind = CreateSource("WindAmbience", true);
            voices = new AudioSource[sfxVoices];
            for (int i = 0; i < voices.Length; i++) voices[i] = CreateSource("Sfx" + i, false);
            if (library != null)
            {
                music.clip = library.music;
                sand.clip = library.sandAmbience;
                wind.clip = library.windAmbience;
            }
            sand.volume = wind.volume = 0f;
        }

        private void Start()
        {
            if (music.clip != null) music.Play();
            if (sand.clip != null) sand.Play();
            if (wind.clip != null) wind.Play();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void OnEnable()
        {
            if (player != null)
            {
                player.Jumped += OnJumped;
                player.Landed += OnLanded;
                player.Crashed += OnCrashed;
            }
            if (course != null) course.CoinCollected += OnCoin;
        }

        private void OnDisable()
        {
            if (player != null)
            {
                player.Jumped -= OnJumped;
                player.Landed -= OnLanded;
                player.Crashed -= OnCrashed;
            }
            if (course != null) course.CoinCollected -= OnCoin;
        }

        private AudioSource CreateSource(string name, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 0f;
            return s;
        }

        private void Update()
        {
            if (library == null) return;
            float dt = Time.unscaledDeltaTime;
            GameState state = gameManager != null ? gameManager.State : GameState.Playing;
            bool sound = GameSettings.SoundOn;

            float musicTarget = GameSettings.MusicOn ? library.musicVolume * (state == GameState.Paused ? 0.35f : state == GameState.Ready ? 0.75f : 1f) : 0f;
            musicLevel = Mathf.MoveTowards(musicLevel, musicTarget, dt * 0.6f);
            music.volume = musicLevel;

            float sandTarget = 0f;
            if (sound && player != null && player.IsRunning && player.IsGrounded && state == GameState.Playing)
            {
                float speed01 = Mathf.Clamp01(player.Speed / Mathf.Max(1f, player.MaxSpeed));
                sandTarget = library.sandVolume * (0.35f + 0.65f * speed01) * (player.IsCrashed ? 1.3f : 1f);
                sand.pitch = 0.8f + 0.45f * speed01;
            }
            sand.volume = Mathf.MoveTowards(sand.volume, sandTarget, dt * 3f);

            float gust = WindController.Active != null ? WindController.Active.Gust : 0f;
            float windTarget = sound && state != GameState.Paused ? library.windVolume * (0.35f + 0.65f * gust) : 0f;
            wind.volume = Mathf.MoveTowards(wind.volume, windTarget, dt * 0.8f);
        }

        // ------------------------------------------------------------------ events

        private void OnJumped() => Play(library != null ? library.jump : null, 0.8f, Random.Range(0.95f, 1.08f));

        private void OnLanded(LandingInfo info)
        {
            if (library == null) return;
            float volume = Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(info.AirTime / 1.2f));
            Play(library.land, volume, Random.Range(0.92f, 1.05f));
            if (info.Flips > 0) Play(library.trick, 0.9f, info.Quality == LandingQuality.Perfect ? 1.06f : 1f);
        }

        private void OnCrashed(CrashReason reason, LandingInfo info) => Play(library != null ? library.crash : null, 1f, 1f);

        private void OnCoin(Vector3 position, int total)
        {
            // Rapid pickups climb a pentatonic scale for a satisfying streak.
            coinStreak = Time.time - lastCoinTime < 0.7f ? Mathf.Min(coinStreak + 1, 7) : 0;
            lastCoinTime = Time.time;
            Play(library != null ? library.coin : null, 0.7f, Mathf.Pow(2f, CoinSteps[coinStreak] / 12f));
        }

        /// <summary>UI click (works while paused: audio uses unscaled time).</summary>
        public void PlayButton() => Play(library != null ? library.button : null, 0.7f, 1f);

        private void Play(AudioClip clip, float volume, float pitch)
        {
            if (clip == null || !GameSettings.SoundOn) return;
            AudioSource v = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;
            v.pitch = pitch;
            v.PlayOneShot(clip, volume * library.sfxVolume);
            LastSfx = clip.name;
            SfxPlayed++;
        }
    }
}
