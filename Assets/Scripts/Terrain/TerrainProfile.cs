using UnityEngine;

namespace DuneDrift.World
{
    /// <summary>
    /// Describes the terrain surface as a height function y = f(x).
    ///
    /// This is the extension point for terrain variety: the generator only ever asks a profile for
    /// heights, so procedural curved dunes (noise, splines, biome blending, chasms...) can be added
    /// later as new <see cref="TerrainProfile"/> subclasses without touching chunk streaming,
    /// meshing, collision or the player.
    ///
    /// Implementations must be deterministic: the same x must always return the same height, because
    /// adjacent chunks are built independently and must meet exactly.
    /// </summary>
    public abstract class TerrainProfile : ScriptableObject
    {
        /// <summary>
        /// Called once on a runtime copy before terrain is generated. Seeded profiles pick their seed here.
        /// <paramref name="seedOverride"/> forces a specific seed (tests, replays, daily challenges).
        /// </summary>
        public virtual void PrepareForRun(int? seedOverride) { }

        /// <summary>Seed in use (0 for unseeded profiles). Cosmetic systems derive their own variation from it.</summary>
        public virtual int Seed => 0;

        /// <summary>Short human-readable description for debug displays.</summary>
        public virtual string Describe() => name;

        /// <summary>World-space surface height at world-space x.</summary>
        public abstract float GetHeight(float x);

        /// <summary>Surface slope dy/dx at x (central difference by default; override if analytic).</summary>
        public virtual float GetSlope(float x, float h = 0.05f)
        {
            return (GetHeight(x + h) - GetHeight(x - h)) / (2f * h);
        }

        /// <summary>Upward surface normal at x.</summary>
        public Vector2 GetNormal(float x)
        {
            float s = GetSlope(x);
            return new Vector2(-s, 1f).normalized;
        }
    }
}
