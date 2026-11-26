using UnityEngine;

namespace DuneDrift.World
{
    /// <summary>
    /// Procedural, deterministic desert dunes.
    ///
    /// Shape
    /// - The world is split into cells of <see cref="cellWidth"/>. Each cell holds one control point
    ///   (jittered x position, seeded height). Control points alternate crest / trough.
    /// - Neighbouring control points are joined with a cosine ease, whose slope is exactly zero at both
    ///   ends. The curve is therefore C1-continuous (smooth tangent) everywhere, with rounded crests and
    ///   troughs and no sharp random peaks, whatever the seed.
    /// - The leeward (downhill) face can be made steeper than the windward face for a real-dune look.
    ///   The easing stays smooth because the warp keeps zero slope at the segment ends.
    /// - Small ripples and an overall downhill gradient are layered on top.
    ///
    /// Determinism
    /// - Every height is a pure function of (seed, x) via an integer hash. There is no random state, so
    ///   chunks can be built in any order and always meet exactly.
    /// </summary>
    [CreateAssetMenu(fileName = "DuneProfile", menuName = "Dune Drift/Terrain/Dune Profile")]
    public sealed class DuneProfile : TerrainProfile
    {
        [Header("Seed")]
        [Tooltip("Seed used when 'Random Seed Each Run' is off (or by tests).")]
        [SerializeField] private int seed = 12345;
        [Tooltip("Pick a new seed every run. Turn off for a repeatable course.")]
        [SerializeField] private bool randomSeedEachRun = true;

        [Header("Overall Slope")]
        [Tooltip("Average descent per unit travelled.")]
        [SerializeField] private float downhillGradient = 0.16f;
        [SerializeField] private float baseHeight = 0f;
        [Tooltip("Dunes fade in over this distance so every run starts on a calm slope.")]
        [SerializeField, Min(0f)] private float calmStartDistance = 25f;

        [Header("Dunes")]
        [Tooltip("Average distance between a crest and the next trough.")]
        [SerializeField, Min(4f)] private float cellWidth = 24f;
        [Tooltip("How far (fraction of a cell) control points may shift sideways.")]
        [SerializeField, Range(0f, 0.45f)] private float positionJitter = 0.2f;
        [Tooltip("Height of crests / depth of troughs, chosen per dune within this range.")]
        [SerializeField] private Vector2 amplitudeRange = new Vector2(1.0f, 3.0f);
        [Tooltip("1 = symmetric. Higher values make the downhill (lee) face steeper.")]
        [SerializeField, Range(1f, 2f)] private float leeSharpness = 1.35f;
        [Tooltip("Hard cap on any dune face's steepest slope (rise/run), before the downhill gradient.")]
        [SerializeField, Range(0.2f, 1.2f)] private float maxDuneSlope = 0.8f;

        [Header("Regional Variation")]
        [Tooltip("Dunes are grouped into regions (calm rolling stretches vs big dune fields). Cells per region.")]
        [SerializeField, Min(1f)] private float regionLength = 7f;
        [Tooltip("Smallest amplitude multiplier in the calmest regions (1 = no variation).")]
        [SerializeField, Range(0.1f, 1f)] private float calmRegionScale = 0.45f;

        [Header("Ripples")]
        [SerializeField, Min(0f)] private float rippleAmplitude = 0.18f;
        [SerializeField, Min(0.5f)] private float rippleWavelength = 7f;

        public override int Seed => seed;
        public bool RandomSeedEachRun => randomSeedEachRun;

        public override void PrepareForRun(int? seedOverride)
        {
            if (seedOverride.HasValue) seed = seedOverride.Value;
            else if (randomSeedEachRun) seed = Random.Range(1, int.MaxValue);
        }

        public override string Describe() => $"Dunes (seed {seed})";

        public override float GetHeight(float x)
        {
            float h = baseHeight - downhillGradient * x;
            float calm = calmStartDistance <= 0f ? 1f : Mathf.SmoothStep(0f, 1f, x / calmStartDistance);
            if (calm <= 0f) return h;

            float dunes = DuneHeight(x) - DuneHeight(0f);   // zero offset at the spawn point
            float ripples = rippleAmplitude * Mathf.Sin(x * (2f * Mathf.PI / rippleWavelength) + Hash01(seed, -7) * 6.283f);
            return h + (dunes + ripples) * calm;
        }

        // ------------------------------------------------------------------ dunes

        private float DuneHeight(float x)
        {
            int cell = Mathf.FloorToInt(x / cellWidth);
            // The segment containing x is between control points (k, k+1), with k in {cell-1, cell}.
            int k = x < ControlX(cell) ? cell - 1 : cell;
            float x0 = ControlX(k), x1 = ControlX(k + 1);
            float h0 = ControlHeight(k), h1 = ControlHeight(k + 1);

            float t = Mathf.Clamp01((x - x0) / (x1 - x0));
            if (h1 < h0 && leeSharpness > 1f)
            {
                // Lee face: concentrate the drop later in the segment. Pow keeps t(0)=0, t(1)=1 and the
                // cosine ease keeps zero slope at both ends, so continuity is preserved.
                t = Mathf.Pow(t, leeSharpness);
            }
            float ease = (1f - Mathf.Cos(t * Mathf.PI)) * 0.5f;
            return Mathf.Lerp(h0, h1, ease);
        }

        private float ControlX(int k)
        {
            float jitter = (Hash01(seed, k * 2) - 0.5f) * 2f * positionJitter;
            return (k + 0.5f + jitter) * cellWidth;
        }

        private float ControlHeight(int k)
        {
            Vector2 range = EffectiveAmplitudeRange();
            float amp = Mathf.Lerp(range.x, range.y, Hash01(seed, k * 2 + 1)) * RegionScale(k);
            return (k & 1) == 0 ? amp : -amp;   // alternate crest / trough
        }

        /// <summary>
        /// Amplitude range after applying the slope cap. Worst case is a crest→trough drop of 2·amp over the
        /// shortest possible span; a cosine ease peaks at (π/2)·Δh/Δx, and the lee warp steepens it by up to
        /// ~leeSharpness. Shrinking the max amplitude guarantees no seed can produce a wall.
        /// </summary>
        public Vector2 EffectiveAmplitudeRange()
        {
            float minSpan = cellWidth * (1f - 2f * positionJitter);
            float maxAmp = maxDuneSlope * minSpan / (Mathf.PI * leeSharpness);
            float hi = Mathf.Min(Mathf.Max(amplitudeRange.x, amplitudeRange.y), maxAmp);
            float lo = Mathf.Min(amplitudeRange.x, hi);
            return new Vector2(lo, hi);
        }

        /// <summary>Upper bound of |dy/dx| for the whole surface (dunes + ripples + gradient).</summary>
        public float MaxSlopeBound()
        {
            return maxDuneSlope + rippleAmplitude * 2f * Mathf.PI / rippleWavelength + Mathf.Abs(downhillGradient);
        }

        /// <summary>
        /// Smoothly varying amplitude multiplier in [calmRegionScale, 1] (cosine-interpolated value noise over
        /// control indices). Always ≤ 1, so the slope cap still holds; applied per control point, so the
        /// surface stays C1-smooth.
        /// </summary>
        private float RegionScale(int k)
        {
            float u = k / regionLength;
            int i = Mathf.FloorToInt(u);
            float f = u - i;
            float a = Hash01(seed ^ 0x5bd1e995, i), b = Hash01(seed ^ 0x5bd1e995, i + 1);
            float n = Mathf.Lerp(a, b, (1f - Mathf.Cos(f * Mathf.PI)) * 0.5f);
            return Mathf.Lerp(calmRegionScale, 1f, n);
        }

        /// <summary>Deterministic hash of (seed, n) to [0, 1).</summary>
        private static float Hash01(int seed, int n)
        {
            unchecked
            {
                uint h = (uint)seed * 0x9E3779B1u ^ (uint)n * 0x85EBCA77u;
                h ^= h >> 15; h *= 0x2C1B3C6Du;
                h ^= h >> 12; h *= 0x297A2D39u;
                h ^= h >> 15;
                return (h & 0x00FFFFFF) / 16777216f;
            }
        }
    }
}
