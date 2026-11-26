using UnityEngine;

namespace DuneDrift.Visuals
{
    /// <summary>
    /// Atmosphere particles around the camera: slow floating motes (sand dust by day, cool glints at night)
    /// and faint wind streaks that appear with gusts. Script-emitted, capped, allocation-free.
    /// </summary>
    public sealed class AmbientEffects : MonoBehaviour
    {
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Material glowMaterial;

        [Header("Motes")]
        [SerializeField, Range(0, 200)] private int maxMotes = 45;
        [SerializeField, Min(0f)] private float motesPerSecond = 6f;

        [Header("Wind streaks")]
        [SerializeField, Range(0, 100)] private int maxStreaks = 14;
        [SerializeField, Min(0f)] private float streaksPerSecondAtFullGust = 7f;

        [SerializeField] private string sortingLayer = "Default";
        [SerializeField] private int sortingOrder = 40;

        private ParticleSystem motes;
        private ParticleSystem streaks;
        private float moteAccumulator;
        private float streakAccumulator;
        private ParticleSystem.EmitParams emit;
        private uint randomState = 0x9E3779B9u;

        public ParticleSystem Motes => motes;
        public ParticleSystem Streaks => streaks;

        private void Awake()
        {
            if (targetCamera == null) targetCamera = GetComponent<Camera>();
            motes = ParticleFactory.Create("AmbientMotes", transform, glowMaterial, maxMotes, -0.005f, sortingLayer, sortingOrder, 0.6f, 1f);
            streaks = ParticleFactory.Create("WindStreaks", transform, glowMaterial, maxStreaks, 0f, sortingLayer, sortingOrder + 1, 1f, 1f, stretched: true);
            emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        }

        private void LateUpdate() => Tick(Time.deltaTime);

        internal void Tick(float dt)
        {
            if (targetCamera == null || dt <= 0f) return;
            AtmosphereController atmo = AtmosphereController.Active;
            Color moteColor = atmo != null ? atmo.Current.motes : new Color(1f, 0.9f, 0.7f, 0.4f);
            Vector2 wind = WindController.Active != null ? WindController.Active.Wind : new Vector2(0.6f, 0f);
            float gust = WindController.Active != null ? WindController.Active.Gust : 0f;

            Vector3 c = targetCamera.transform.position;
            Vector2 half = VisualUtil.HalfExtents(targetCamera);

            moteAccumulator += motesPerSecond * dt;
            while (moteAccumulator >= 1f)
            {
                moteAccumulator -= 1f;
                // Spawn across and ahead of the view so motes drift through the frame.
                emit.position = new Vector3(c.x + Range(-1.1f, 1.6f) * half.x, c.y + Range(-0.9f, 1f) * half.y, 0f);
                emit.velocity = new Vector3(wind.x * Range(0.3f, 0.8f) - Range(0f, 0.4f), Range(-0.08f, 0.22f), 0f);
                emit.startSize = Range(0.03f, 0.085f);
                emit.startLifetime = Range(5f, 9f);
                emit.startColor = moteColor;
                motes.Emit(emit, 1);
            }

            streakAccumulator += streaksPerSecondAtFullGust * gust * dt;
            while (streakAccumulator >= 1f)
            {
                streakAccumulator -= 1f;
                emit.position = new Vector3(c.x + Range(-1.2f, 0.6f) * half.x, c.y + Range(-0.7f, 0.8f) * half.y, 0f);
                emit.velocity = new Vector3(Range(20f, 28f) + wind.x * 2f, Range(-0.3f, 0.3f), 0f);
                emit.startSize = Range(0.02f, 0.035f);
                emit.startLifetime = Range(0.5f, 0.9f);
                Color s = moteColor;
                s.a *= 0.45f;
                emit.startColor = s;
                streaks.Emit(emit, 1);
            }
        }

        // Tiny xorshift RNG: avoids UnityEngine.Random state contention and is allocation-free.
        private float Range(float min, float max)
        {
            randomState ^= randomState << 13;
            randomState ^= randomState >> 17;
            randomState ^= randomState << 5;
            return min + (max - min) * ((randomState & 0xFFFFFF) / 16777216f);
        }
    }
}
