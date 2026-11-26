using UnityEngine;

namespace DuneDrift.Visuals
{
    /// <summary>
    /// Slowly varying wind with occasional gusts (smooth Perlin noise). Purely cosmetic: read by particles,
    /// the rider's cape and wind streaks. Never touches physics.
    /// </summary>
    public sealed class WindController : MonoBehaviour
    {
        public static WindController Active { get; private set; }

        [Tooltip("Base wind speed (world units/s, positive = blowing right).")]
        [SerializeField] private float baseWind = 0.6f;
        [Tooltip("Extra wind during the strongest gusts.")]
        [SerializeField, Min(0f)] private float gustStrength = 2.4f;
        [Tooltip("How quickly gusts come and go.")]
        [SerializeField, Min(0.001f)] private float gustFrequency = 0.08f;
        [SerializeField] private int seed = 17;

        /// <summary>Current wind velocity (x only for now).</summary>
        public Vector2 Wind { get; private set; }
        /// <summary>0..1 gust intensity.</summary>
        public float Gust { get; private set; }

        private void Awake() => Active = this;
        private void OnDestroy() { if (Active == this) Active = null; }

        private void Update()
        {
            float n = Mathf.PerlinNoise(Time.time * gustFrequency, seed * 0.123f);
            Gust = Mathf.Clamp01(Mathf.InverseLerp(0.45f, 0.85f, n));
            Gust *= Gust;
            Wind = new Vector2(baseWind + gustStrength * Gust, 0f);
        }
    }
}
