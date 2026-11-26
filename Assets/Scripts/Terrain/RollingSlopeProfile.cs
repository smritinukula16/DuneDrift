using System;
using UnityEngine;

namespace DuneDrift.World
{
    /// <summary>
    /// Basic playable terrain: a constant downhill gradient with a few layered sine waves on top,
    /// giving gentle rolling dunes. The waves fade in after the start so the run begins on a calm slope.
    /// Deterministic and cheap; intended as the baseline until the procedural dune profile is built.
    /// </summary>
    [CreateAssetMenu(fileName = "RollingSlopeProfile", menuName = "Dune Drift/Terrain/Rolling Slope Profile")]
    public sealed class RollingSlopeProfile : TerrainProfile
    {
        [Serializable]
        public struct Wave
        {
            [Tooltip("Peak height of the wave (world units).")]
            public float amplitude;
            [Tooltip("Distance between crests (world units).")]
            [Min(0.1f)] public float wavelength;
            [Tooltip("Phase offset in radians.")]
            public float phase;
        }

        [Tooltip("Average descent per unit travelled (0.2 ≈ 11°).")]
        [SerializeField] private float downhillGradient = 0.2f;

        [Tooltip("Height at x = 0.")]
        [SerializeField] private float baseHeight = 0f;

        [Tooltip("Distance over which the waves fade in from the start point.")]
        [SerializeField, Min(0f)] private float waveFadeInDistance = 30f;

        [SerializeField] private Wave[] waves =
        {
            new Wave { amplitude = 5f, wavelength = 90f, phase = 0f },
            new Wave { amplitude = 1.2f, wavelength = 31f, phase = 1.3f },
        };

        public override float GetHeight(float x)
        {
            float h = baseHeight - downhillGradient * x;

            float fade = waveFadeInDistance <= 0f ? 1f : Mathf.SmoothStep(0f, 1f, x / waveFadeInDistance);
            if (fade <= 0f || waves == null) return h;

            float sum = 0f;
            for (int i = 0; i < waves.Length; i++)
            {
                Wave w = waves[i];
                // Each wave is offset so it contributes exactly zero height at x = 0 (the spawn point).
                sum += w.amplitude * (1f - Mathf.Cos(2f * Mathf.PI * x / w.wavelength + w.phase)) * 0.5f
                     - w.amplitude * (1f - Mathf.Cos(w.phase)) * 0.5f;
            }
            return h + sum * fade;
        }
    }
}
