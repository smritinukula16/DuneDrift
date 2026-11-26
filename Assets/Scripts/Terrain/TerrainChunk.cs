using System.Collections.Generic;
using DuneDrift.Visuals;
using UnityEngine;

namespace DuneDrift.World
{
    /// <summary>
    /// One horizontal slice of terrain: a filled mesh for rendering plus an EdgeCollider2D along the
    /// surface for physics. Chunks are pooled and rebuilt in place by <see cref="TerrainGenerator"/>.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(EdgeCollider2D))]
    public sealed class TerrainChunk : MonoBehaviour
    {
        /// <summary>Visual settings shared by all chunks of a generator.</summary>
        public struct Style
        {
            public float Depth;          // how far the fill extends below the surface
            public float CrestThickness; // height of the bright band along the surface
            public float GradientDepth;  // distance below the surface at which BottomColor is reached
            public Color CrestColor;     // sunlit crest highlight
            public Color TopColor;       // upper sand
            public Color MidColor;       // body of the dune
            public Color StrataColor;    // thin darker sediment lines
            public Color DeepColor;      // lower sand
            public Color BottomColor;    // deepest fill
            public Color ShadeColor;     // faces turned away from the sun
            public float ShadeStrength;  // 0..1
            public float StrataDepth1, StrataDepth2, StrataThickness;
            public float StrataWave;     // amplitude of the strata's undulation (world units)
        }

        public int Index { get; private set; }
        public float StartX { get; private set; }
        public float EndX { get; private set; }

        private Mesh mesh;
        private EdgeCollider2D edge;

        /// <summary>The surface collider (exposed for debug drawing and tests).</summary>
        public EdgeCollider2D Edge => edge;
        private readonly List<Vector2> edgePoints = new List<Vector2>();
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Color> colors = new List<Color>();
        private readonly List<int> triangles = new List<int>();
        private readonly List<float> columnX = new List<float>();
        private readonly List<float> columnTop = new List<float>();
        private readonly List<float> columnShade = new List<float>();
        private readonly List<float> columnLit = new List<float>();

        /// <summary>Number of times this chunk has been (re)built. Used to verify meshes aren't rebuilt needlessly.</summary>
        public int BuildCount { get; private set; }

        private void Awake()
        {
            edge = GetComponent<EdgeCollider2D>();
            mesh = new Mesh { name = "TerrainChunkMesh" };
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        private void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }

        private static float StrataOffset(float worldX, float amplitude) =>
            amplitude == 0f ? 0f : amplitude * (Mathf.Sin(worldX * 0.043f) * 0.65f + Mathf.Sin(worldX * 0.117f + 1.7f) * 0.35f);

        /// <summary>
        /// Adds one surface-following band between depths [d0, d1] (each optionally undulating), coloured
        /// c0 → c1 top to bottom, shaded by the per-column slope factors scaled by <paramref name="shadeWeight"/>.
        /// </summary>
        private void AddBand(int segments, in Style style, float wave0, float d0, float d1, Color c0, Color c1,
                             float shadeWeight, float startX, float wave1)
        {
            int baseIndex = vertices.Count;
            for (int i = 0; i <= segments; i++)
            {
                float x = columnX[i], h = columnTop[i], wx = startX + x;
                float y0 = h - d0 - StrataOffset(wx, wave0);
                float y1 = h - d1 - StrataOffset(wx, wave1);
                if (y1 > y0) y1 = y0;
                vertices.Add(new Vector3(x, y0, 0f));
                vertices.Add(new Vector3(x, y1, 0f));

                float shade = columnShade[i] * shadeWeight, lit = columnLit[i] * shadeWeight;
                colors.Add(VisualUtil.ToVertex(Shade(c0, style, shade, lit)));
                colors.Add(VisualUtil.ToVertex(Shade(c1, style, shade, lit * 0.5f)));

                if (i == 0) continue;
                int a = baseIndex + (i - 1) * 2, b = baseIndex + i * 2;
                triangles.Add(a); triangles.Add(b); triangles.Add(a + 1);
                triangles.Add(b); triangles.Add(b + 1); triangles.Add(a + 1);
            }
        }

        private static Color Shade(Color c, in Style style, float shade, float lit)
        {
            c = Color.Lerp(c, style.ShadeColor, shade);
            return Color.Lerp(c, style.CrestColor, lit * 0.22f);
        }

        /// <summary>Rebuilds this chunk to cover [startX, startX + width].</summary>
        public void Build(int index, float startX, float width, int segments, TerrainProfile profile, in Style style)
        {
            Index = index;
            StartX = startX;
            EndX = startX + width;
            gameObject.name = $"TerrainChunk_{index}";
            transform.localPosition = new Vector3(startX, 0f, 0f);

            float step = width / segments;
            edgePoints.Clear();
            vertices.Clear();
            colors.Clear();
            triangles.Clear();

            // Bands are independent quad strips that follow the surface, so colour changes between bands are
            // crisp (graphic sediment lines) while each band can still have its own soft gradient.
            float wave1 = style.StrataWave, depth1 = style.StrataDepth1, depth2 = style.StrataDepth2, thick = style.StrataThickness;
            float gradDepth = Mathf.Clamp(style.GradientDepth, depth2 + thick + 0.5f, style.Depth - 0.5f);

            columnTop.Clear(); columnX.Clear(); columnShade.Clear(); columnLit.Clear();
            for (int i = 0; i <= segments; i++)
            {
                // i == segments evaluates exactly at the next chunk's start, so seams match.
                float localX = i == segments ? width : i * step;
                float worldX = startX + localX;
                float h = profile.GetHeight(worldX);
                edgePoints.Add(new Vector2(localX, h));
                columnX.Add(localX);
                columnTop.Add(h);

                // Sun sits to the right: faces dropping to the right are lit, faces rising to the right are shaded.
                float slope = profile.GetSlope(worldX);
                columnShade.Add(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.45f, slope)) * style.ShadeStrength);
                columnLit.Add(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.55f, -slope)));
            }

            // Strata undulate gently (deterministic in world x) so they look deposited, not offset copies.
            AddBand(segments, style, 0f, 0f, style.CrestThickness, style.CrestColor, style.TopColor, 1f, startX, 0f);
            AddBand(segments, style, 0f, style.CrestThickness, depth1, style.TopColor, style.MidColor, 0.7f, startX, wave1);
            AddBand(segments, style, wave1, depth1, depth1 + thick, style.StrataColor, style.StrataColor, 0.35f, startX, wave1);
            AddBand(segments, style, wave1, depth1 + thick, depth2, style.MidColor, style.DeepColor, 0.25f, startX, wave1 * 1.6f);
            AddBand(segments, style, wave1 * 1.6f, depth2, depth2 + thick, style.StrataColor, style.StrataColor, 0.15f, startX, wave1 * 1.6f);
            AddBand(segments, style, wave1 * 1.6f, depth2 + thick, gradDepth, style.DeepColor, style.BottomColor, 0f, startX, 0f);
            AddBand(segments, style, 0f, gradDepth, style.Depth, style.BottomColor, style.BottomColor, 0f, startX, 0f);

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();

            edge.SetPoints(edgePoints);
            BuildCount++;
            // Adjacent points remove "ghost" collisions where this chunk meets its neighbours.
            edge.useAdjacentStartPoint = true;
            edge.adjacentStartPoint = new Vector2(-step, profile.GetHeight(startX - step));
            edge.useAdjacentEndPoint = true;
            edge.adjacentEndPoint = new Vector2(width + step, profile.GetHeight(startX + width + step));

            gameObject.SetActive(true);
        }
    }
}
