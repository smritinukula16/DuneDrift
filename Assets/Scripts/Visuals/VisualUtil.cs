using UnityEngine;

namespace DuneDrift.Visuals
{
    /// <summary>Small shared helpers for procedural visuals.</summary>
    public static class VisualUtil
    {
        /// <summary>Vertex colours bypass sRGB conversion; convert authored colours when rendering in Linear.</summary>
        public static Color ToVertex(Color c) =>
            QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;

        /// <summary>Deterministic hash of (seed, n) to [0, 1).</summary>
        public static float Hash01(int seed, int n)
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

        public static float Hash01(int seed, int a, int b) => Hash01(seed, a * 73856093 ^ b * 19349663);

        /// <summary>Half extents of an orthographic camera's view.</summary>
        public static Vector2 HalfExtents(Camera cam) => new Vector2(cam.orthographicSize * cam.aspect, cam.orthographicSize);
    }
}
