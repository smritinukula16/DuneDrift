using System;
using System.Collections.Generic;
using UnityEngine;

namespace DuneDrift.Visuals
{
    /// <summary>
    /// Keyframed day/night cycle. Time runs 0→1 and wraps; the palette is a smooth (smoothstep-eased) blend
    /// between neighbouring keyframes, so phases hold briefly and then glide into the next one.
    /// Default keys: Golden Sunset (0), Orange Dusk (0.25), Purple Twilight (0.5), Deep Blue Night (0.75);
    /// night → golden reads as dawn.
    /// </summary>
    [CreateAssetMenu(fileName = "AtmosphereProfile", menuName = "Dune Drift/Atmosphere Profile")]
    public sealed class AtmosphereProfile : ScriptableObject
    {
        [Serializable]
        public struct Key
        {
            public string name;
            [Range(0f, 1f)] public float time;
            public AtmospherePalette palette;
        }

        [SerializeField] private List<Key> keys = new List<Key>();

        public IReadOnlyList<Key> Keys => keys;

        private void OnEnable()
        {
            if (keys == null || keys.Count == 0) keys = CreateDefaultKeys();
        }

        /// <summary>Evaluates the cycle at <paramref name="time"/> (any value; wraps to 0..1). Allocation-free.</summary>
        public void Evaluate(float time, ref AtmospherePalette result)
        {
            if (keys == null || keys.Count == 0) keys = CreateDefaultKeys();
            float t = Mathf.Repeat(time, 1f);
            int count = keys.Count;
            if (count == 1) { result = keys[0].palette; return; }

            // Keys are expected sorted by time. Find the segment [i, i+1) containing t (wrapping).
            int i = count - 1;
            for (int k = 0; k < count; k++)
            {
                if (keys[k].time > t) { i = k - 1; break; }
            }
            if (i < 0) i = count - 1;
            int j = (i + 1) % count;

            float t0 = keys[i].time;
            float t1 = keys[j].time;
            float span = Mathf.Repeat(t1 - t0, 1f);
            if (span <= 0f) span = 1f;
            float local = Mathf.Repeat(t - t0, 1f) / span;
            float eased = local * local * (3f - 2f * local);
            AtmospherePalette.Lerp(keys[i].palette, keys[j].palette, eased, ref result);
        }

        /// <summary>Name of the keyframe whose influence is strongest at <paramref name="time"/>.</summary>
        public string PhaseName(float time)
        {
            if (keys == null || keys.Count == 0) return "";
            float t = Mathf.Repeat(time, 1f);
            string best = keys[0].name;
            float bestDist = float.MaxValue;
            foreach (Key k in keys)
            {
                float d = Mathf.Abs(Mathf.DeltaAngle(t * 360f, k.time * 360f));
                if (d < bestDist) { bestDist = d; best = k.name; }
            }
            return best;
        }

        public static List<Key> CreateDefaultKeys()
        {
            static Color C(float r, float g, float b, float a = 1f) => new Color(r, g, b, a);
            return new List<Key>
            {
                new Key
                {
                    name = "Golden Sunset", time = 0f,
                    palette = new AtmospherePalette
                    {
                        skyTop = C(0.42f, 0.36f, 0.62f), skyUpper = C(0.94f, 0.60f, 0.50f), skyHorizon = C(1.00f, 0.84f, 0.58f),
                        sunColor = C(1.00f, 0.95f, 0.74f), sunGlow = C(1.00f, 0.80f, 0.50f, 0.65f), sunHeight = 0.57f,
                        moonHeight = 1.15f, moonAlpha = 0f, starAlpha = 0f,
                        haze = C(1.00f, 0.80f, 0.62f), farLayer = C(0.90f, 0.62f, 0.58f), midLayer = C(0.74f, 0.46f, 0.47f),
                        nearLayer = C(0.56f, 0.32f, 0.33f), foregroundLayer = C(0.20f, 0.11f, 0.11f),
                        worldLight = C(1.00f, 0.95f, 0.88f), worldLightIntensity = 1f,
                        characterLight = C(1f, 1f, 1f), characterLightIntensity = 1f,
                        motes = C(1.00f, 0.92f, 0.72f, 0.45f),
                    }
                },
                new Key
                {
                    name = "Orange Dusk", time = 0.25f,
                    palette = new AtmospherePalette
                    {
                        skyTop = C(0.33f, 0.24f, 0.46f), skyUpper = C(0.88f, 0.44f, 0.40f), skyHorizon = C(1.00f, 0.63f, 0.36f),
                        sunColor = C(1.00f, 0.80f, 0.52f), sunGlow = C(1.00f, 0.58f, 0.34f, 0.7f), sunHeight = 0.43f,
                        moonHeight = 1.0f, moonAlpha = 0f, starAlpha = 0.06f,
                        haze = C(0.98f, 0.62f, 0.47f), farLayer = C(0.82f, 0.48f, 0.48f), midLayer = C(0.64f, 0.35f, 0.41f),
                        nearLayer = C(0.46f, 0.25f, 0.31f), foregroundLayer = C(0.15f, 0.07f, 0.09f),
                        worldLight = C(1.00f, 0.80f, 0.68f), worldLightIntensity = 0.95f,
                        characterLight = C(1f, 0.93f, 0.88f), characterLightIntensity = 1f,
                        motes = C(1.00f, 0.80f, 0.60f, 0.45f),
                    }
                },
                new Key
                {
                    name = "Purple Twilight", time = 0.5f,
                    palette = new AtmospherePalette
                    {
                        skyTop = C(0.16f, 0.14f, 0.34f), skyUpper = C(0.44f, 0.30f, 0.53f), skyHorizon = C(0.88f, 0.52f, 0.57f),
                        sunColor = C(1.00f, 0.64f, 0.54f), sunGlow = C(0.95f, 0.48f, 0.50f, 0.45f), sunHeight = 0.30f,
                        moonHeight = 0.74f, moonAlpha = 0.55f, starAlpha = 0.5f,
                        haze = C(0.64f, 0.43f, 0.57f), farLayer = C(0.52f, 0.37f, 0.54f), midLayer = C(0.39f, 0.27f, 0.44f),
                        nearLayer = C(0.28f, 0.19f, 0.32f), foregroundLayer = C(0.09f, 0.06f, 0.11f),
                        worldLight = C(0.70f, 0.58f, 0.84f), worldLightIntensity = 0.82f,
                        characterLight = C(0.92f, 0.86f, 0.98f), characterLightIntensity = 1f,
                        motes = C(1.00f, 0.75f, 0.85f, 0.5f),
                    }
                },
                new Key
                {
                    name = "Deep Blue Night", time = 0.75f,
                    palette = new AtmospherePalette
                    {
                        skyTop = C(0.03f, 0.04f, 0.13f), skyUpper = C(0.08f, 0.11f, 0.27f), skyHorizon = C(0.22f, 0.25f, 0.44f),
                        sunColor = C(0.80f, 0.50f, 0.40f), sunGlow = C(0.40f, 0.30f, 0.50f, 0f), sunHeight = -0.35f,
                        moonHeight = 0.80f, moonAlpha = 1f, starAlpha = 1f,
                        haze = C(0.20f, 0.23f, 0.40f), farLayer = C(0.18f, 0.20f, 0.36f), midLayer = C(0.13f, 0.14f, 0.28f),
                        nearLayer = C(0.09f, 0.10f, 0.21f), foregroundLayer = C(0.03f, 0.03f, 0.07f),
                        worldLight = C(0.20f, 0.28f, 0.78f), worldLightIntensity = 0.5f,
                        characterLight = C(0.78f, 0.84f, 1.00f), characterLightIntensity = 1f,
                        motes = C(0.70f, 0.88f, 1.00f, 0.55f),
                    }
                },
            };
        }
    }
}
