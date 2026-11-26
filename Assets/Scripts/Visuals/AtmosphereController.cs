using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DuneDrift.Visuals
{
    /// <summary>
    /// Runs the day/night cycle and publishes the current <see cref="AtmospherePalette"/>.
    ///
    /// Consumers (sky, celestial bodies, parallax layers, particles) read <see cref="Current"/> each frame.
    /// The gameplay plane is coloured through Unity 2D lighting: two Global Light 2Ds (world and character
    /// sorting layers) are driven here, so hundreds of lit renderers change colour at no per-renderer cost.
    /// Background layers are unlit and tinted directly (atmospheric perspective needs per-layer colours).
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class AtmosphereController : MonoBehaviour
    {
        public static AtmosphereController Active { get; private set; }

        [SerializeField] private AtmosphereProfile profile;
        [SerializeField] private Light2D worldLight;
        [SerializeField] private Light2D characterLight;

        [Header("Cycle")]
        [Tooltip("Seconds for a full sunset → night → dawn cycle (scaled time, so pausing freezes it).")]
        [SerializeField, Min(5f)] private float cycleDuration = 240f;
        [Tooltip("Where in the cycle a run starts (0 = Golden Sunset, 0.25 Dusk, 0.5 Twilight, 0.75 Night).")]
        [SerializeField, Range(0f, 1f)] private float startTime = 0f;
        [SerializeField] private bool advanceOverTime = true;

        private AtmospherePalette current;
        private float time;

        /// <summary>The palette for this frame (blended).</summary>
        public ref readonly AtmospherePalette Current => ref current;
        public float CycleTime => time;
        public string PhaseName => profile != null ? profile.PhaseName(time) : "";
        public AtmosphereProfile Profile => profile;

        /// <summary>0 in full daylight, 1 at deepest night (derived from star visibility).</summary>
        public float NightFactor => current.starAlpha;

        private void Awake()
        {
            Active = this;
            time = startTime;
            if (profile == null) profile = ScriptableObject.CreateInstance<AtmosphereProfile>();
            Tick(0f);
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
        }

        private void Update() => Tick(advanceOverTime ? Time.deltaTime : 0f);

        /// <summary>Jumps to a point in the cycle (0..1). Used by tests, captures and future menus.</summary>
        public void SetCycleTime(float t)
        {
            time = Mathf.Repeat(t, 1f);
            Tick(0f);
        }

        public bool AdvanceOverTime { get => advanceOverTime; set => advanceOverTime = value; }

        /// <summary>Advances and applies the cycle. Allocation-free.</summary>
        internal void Tick(float dt)
        {
            time = Mathf.Repeat(time + dt / cycleDuration, 1f);
            profile.Evaluate(time, ref current);

            if (worldLight != null)
            {
                worldLight.color = current.worldLight;
                worldLight.intensity = current.worldLightIntensity;
            }
            if (characterLight != null)
            {
                characterLight.color = current.characterLight;
                characterLight.intensity = current.characterLightIntensity;
            }
        }
    }
}
