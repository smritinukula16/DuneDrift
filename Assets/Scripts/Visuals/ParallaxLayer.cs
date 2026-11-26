using System;
using System.Collections.Generic;
using UnityEngine;

namespace DuneDrift.Visuals
{
    /// <summary>
    /// One infinite parallax layer: procedural silhouette tiles (seeded, pooled, meshed once on spawn) plus
    /// optional props (ruins, rocks, cacti) and a haze band for atmospheric depth.
    ///
    /// Scrolling: the layer root sits at camera.x × (1 − scrollFactor), so content appears to move at
    /// scrollFactor × world speed (0 = infinitely far, 1 = with the world, &gt; 1 = foreground).
    /// Vertically the layer stays anchored to the camera, offset only by the camera's deviation from a
    /// trend line × verticalFactor. The trend follows the camera's smoothed descent *velocity* (so a steady
    /// downhill run produces zero drift) and the deviation is clamped. Jumps and dunes give vertical parallax
    /// while the horizon never drifts away on endless runs.
    ///
    /// Colour: tile meshes and haze are tinted through one shared MaterialPropertyBlock (_Color) from the
    /// atmosphere palette; prop sprites via SpriteRenderer.color. No per-frame allocations.
    /// </summary>
    [DefaultExecutionOrder(200)]   // after CameraFollow (LateUpdate order 0)
    public sealed class ParallaxLayer : MonoBehaviour
    {
        public enum SilhouetteStyle { RoundedRidges, FacetedMesas, LowDunes, None }

        [Serializable]
        public struct PropSettings
        {
            public Sprite[] sprites;
            [Tooltip("Expected props per tile.")]
            [Range(0f, 6f)] public float perTile;
            [Tooltip("World height range of a placed prop.")]
            public Vector2 heightRange;
            [Tooltip("How far props sink below the ridge line (hides their base).")]
            public float sink;
            [Tooltip("Props are only placed where the ridge is at least this high (0 = anywhere).")]
            [Range(0f, 1f)] public float minRidgeFraction;
        }

        [SerializeField] private Camera targetCamera;
        [SerializeField] private DepthLayer depth = DepthLayer.Far;
        [SerializeField] private SilhouetteStyle style = SilhouetteStyle.RoundedRidges;
        [SerializeField] private int seed = 1;

        [Header("Parallax")]
        [Tooltip("Apparent speed relative to the world: 0 = fixed sky, 1 = moves with terrain, >1 = foreground.")]
        [SerializeField, Range(0f, 2.5f)] private float scrollFactor = 0.1f;
        [Tooltip("How much this layer reacts to the camera's vertical motion.")]
        [SerializeField, Range(0f, 2f)] private float verticalFactor = 0.1f;
        [SerializeField, Min(0.1f)] private float verticalSmoothTime = 1.5f;
        [Tooltip("Largest vertical deviation (world units) that is turned into parallax offset.")]
        [SerializeField, Min(0f)] private float maxVerticalDeviation = 1.6f;

        [Header("Silhouette")]
        [Tooltip("Height of the layer's base line relative to the camera centre (world units at ortho size 7).")]
        [SerializeField] private float baseline = -1f;
        [SerializeField, Min(0f)] private float ridgeHeight = 4f;
        [Tooltip("Typical distance between peaks (world units in layer space).")]
        [SerializeField, Min(1f)] private float featureWidth = 14f;
        [SerializeField, Min(4f)] private float tileWidth = 30f;
        [SerializeField, Min(5f)] private float depthBelow = 60f;

        [Header("Props")]
        [SerializeField] private PropSettings props;

        [Header("Haze")]
        [SerializeField] private bool haze = true;
        [Tooltip("Haze band rises this far above the baseline (fades to transparent at the top).")]
        [SerializeField, Min(0f)] private float hazeHeight = 3f;
        [SerializeField, Range(0f, 1f)] private float hazeAlpha = 0.5f;
        [Tooltip("Haze thickens towards this alpha further below the baseline (misty valleys).")]
        [SerializeField, Range(0f, 1f)] private float hazeDeepAlpha = 0.8f;
        [SerializeField, Min(0.5f)] private float hazeDeepDistance = 7f;

        [Header("Rendering")]
        [SerializeField] private Material meshMaterial;
        [SerializeField] private Material spriteMaterial;
        [SerializeField] private string sortingLayer = "Background";
        [SerializeField] private int sortingOrder = -900;

        private sealed class Tile
        {
            public int Index;
            public GameObject Go;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public readonly List<SpriteRenderer> Props = new List<SpriteRenderer>(4);
        }

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static MaterialPropertyBlock mpb;

        private readonly Dictionary<int, Tile> active = new Dictionary<int, Tile>();
        private readonly Stack<Tile> tilePool = new Stack<Tile>();
        private readonly Stack<SpriteRenderer> propPool = new Stack<SpriteRenderer>();
        private readonly List<int> releaseBuffer = new List<int>(8);
        private readonly List<Vector3> verts = new List<Vector3>(256);
        private readonly List<int> tris = new List<int>(512);
        private readonly List<float> sampleXs = new List<float>(128);

        private MeshRenderer hazeRenderer;
        private float trendY;
        private float trendVelocity;
        private float lastCamY;
        private bool initialised;

        public float ScrollFactor => scrollFactor;
        public DepthLayer Depth => depth;
        public int ActiveTileCount => active.Count;
        public int TotalTileBuilds { get; private set; }

        private void Awake()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            if (mpb == null) mpb = new MaterialPropertyBlock();
            if (haze) CreateHaze();
        }

        private void LateUpdate() => UpdateLayer();

        /// <summary>Positions the layer for the current camera, streams tiles and applies colours.</summary>
        internal void UpdateLayer()
        {
            if (targetCamera == null) return;
            Vector3 cam = targetCamera.transform.position;
            if (!initialised)
            {
                trendY = lastCamY = cam.y;
                initialised = true;
            }
            float dt = Time.deltaTime;
            if (dt > 0f)
            {
                // Trend = camera height with its steady drift removed: integrate the smoothed vertical velocity,
                // then ease towards the camera. Constant descent → zero deviation; jumps/dunes → brief deviation.
                float vy = (cam.y - lastCamY) / dt;
                trendVelocity = Mathf.Lerp(trendVelocity, vy, 1f - Mathf.Exp(-dt / verticalSmoothTime));
                trendY += trendVelocity * dt;
                trendY = Mathf.Lerp(trendY, cam.y, 1f - Mathf.Exp(-dt / (verticalSmoothTime * 2f)));
            }
            lastCamY = cam.y;
            float deviation = Mathf.Clamp(cam.y - trendY, -maxVerticalDeviation, maxVerticalDeviation);

            float zoom = targetCamera.orthographicSize / 7f;
            float rootX = cam.x * (1f - scrollFactor);
            float rootY = cam.y + baseline * zoom - deviation * verticalFactor;
            transform.position = new Vector3(rootX, rootY, transform.position.z);

            StreamTiles(cam.x - rootX, VisualUtil.HalfExtents(targetCamera).x * 1.25f);
            ApplyColours();

            if (hazeRenderer != null)
                hazeRenderer.transform.position = new Vector3(cam.x, rootY, transform.position.z);
        }

        // ------------------------------------------------------------------ streaming

        private void StreamTiles(float localCenterX, float halfWidth)
        {
            int first = Mathf.FloorToInt((localCenterX - halfWidth) / tileWidth);
            int last = Mathf.FloorToInt((localCenterX + halfWidth) / tileWidth);

            releaseBuffer.Clear();
            foreach (KeyValuePair<int, Tile> pair in active)
                if (pair.Key < first || pair.Key > last) releaseBuffer.Add(pair.Key);
            for (int i = 0; i < releaseBuffer.Count; i++) Release(releaseBuffer[i]);

            for (int i = first; i <= last; i++)
                if (!active.ContainsKey(i)) Spawn(i);
        }

        private void Spawn(int index)
        {
            Tile tile = tilePool.Count > 0 ? tilePool.Pop() : CreateTile();
            tile.Index = index;
            tile.Go.SetActive(true);
            float x0 = index * tileWidth;
            tile.Go.transform.localPosition = new Vector3(x0, 0f, 0f);
            if (style != SilhouetteStyle.None) BuildSilhouette(tile.Mesh, x0);
            PlaceProps(tile, x0);
            active.Add(index, tile);
            TotalTileBuilds++;
        }

        private void Release(int index)
        {
            Tile tile = active[index];
            active.Remove(index);
            for (int i = 0; i < tile.Props.Count; i++)
            {
                tile.Props[i].gameObject.SetActive(false);
                propPool.Push(tile.Props[i]);
            }
            tile.Props.Clear();
            tile.Go.SetActive(false);
            tilePool.Push(tile);
        }

        private Tile CreateTile()
        {
            var go = new GameObject("Tile");
            go.transform.SetParent(transform, false);
            var tile = new Tile { Go = go };
            if (style != SilhouetteStyle.None)
            {
                tile.Mesh = new Mesh { name = "ParallaxTile" };
                go.AddComponent<MeshFilter>().sharedMesh = tile.Mesh;
                tile.Renderer = go.AddComponent<MeshRenderer>();
                tile.Renderer.sharedMaterial = meshMaterial;
                tile.Renderer.sortingLayerName = sortingLayer;
                tile.Renderer.sortingOrder = sortingOrder;
                tile.Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                tile.Renderer.receiveShadows = false;
            }
            return tile;
        }

        private void OnDestroy()
        {
            foreach (Tile t in active.Values) if (t.Mesh != null) Destroy(t.Mesh);
            foreach (Tile t in tilePool) if (t.Mesh != null) Destroy(t.Mesh);
        }

        // ------------------------------------------------------------------ silhouettes

        /// <summary>Ridge height above the baseline at layer-local x (deterministic, continuous).</summary>
        public float RidgeHeight(float x)
        {
            switch (style)
            {
                case SilhouetteStyle.RoundedRidges:
                {
                    float a = SmoothNoise(x / featureWidth, 0);
                    float b = SmoothNoise(x / (featureWidth * 0.37f), 1);
                    return ridgeHeight * (0.25f + 0.6f * a + 0.15f * b);
                }
                case SilhouetteStyle.LowDunes:
                {
                    float a = SmoothNoise(x / featureWidth, 0);
                    return ridgeHeight * (0.2f + 0.8f * a);
                }
                case SilhouetteStyle.FacetedMesas:
                    return MesaHeight(x);
                default:
                    return 0f;
            }
        }

        // Cosine-interpolated value noise (C1 smooth), output 0..1.
        private float SmoothNoise(float u, int octave)
        {
            int i = Mathf.FloorToInt(u);
            float f = u - i;
            float a = VisualUtil.Hash01(seed + octave * 7919, i);
            float b = VisualUtil.Hash01(seed + octave * 7919, i + 1);
            float e = (1f - Mathf.Cos(f * Mathf.PI)) * 0.5f;
            return Mathf.Lerp(a, b, e);
        }

        // Alternating plateaus (flat tops) and straight slopes: minimalist faceted mesas and buttes.
        // Cell m spans [m·w, (m+1)·w): plateau in its middle part, slopes to the neighbours' plateaus.
        private float MesaHeight(float x)
        {
            float w = featureWidth;
            int m = Mathf.FloorToInt(x / w);
            float local = x - m * w;
            float hm = PlateauHeight(m);
            float plateauStart = PlateauEdge(m, 0) * w, plateauEnd = PlateauEdge(m, 1) * w;
            if (local < plateauStart)
            {
                float hPrev = PlateauHeight(m - 1);
                float prevEnd = PlateauEdge(m - 1, 1) * w - w;   // in this cell's coordinates (negative)
                return Mathf.Lerp(hPrev, hm, Mathf.InverseLerp(prevEnd, plateauStart, local));
            }
            if (local > plateauEnd)
            {
                float hNext = PlateauHeight(m + 1);
                float nextStart = w + PlateauEdge(m + 1, 0) * w;
                return Mathf.Lerp(hm, hNext, Mathf.InverseLerp(plateauEnd, nextStart, local));
            }
            return hm;
        }

        private float PlateauHeight(int m)
        {
            float h = VisualUtil.Hash01(seed, m, 11);
            // Quantise into a few tiers for a clean, graphic look; every third cell may be a low gap.
            float tier = Mathf.Round(h * 4f) / 4f;
            return ridgeHeight * Mathf.Lerp(0.15f, 1f, tier);
        }

        private float PlateauEdge(int m, int side)
        {
            float h = VisualUtil.Hash01(seed, m, 21 + side);
            return side == 0 ? Mathf.Lerp(0.15f, 0.35f, h) : Mathf.Lerp(0.55f, 0.85f, h);
        }

        private void BuildSilhouette(Mesh mesh, float x0)
        {
            sampleXs.Clear();
            if (style == SilhouetteStyle.FacetedMesas)
            {
                // Exact corner vertices keep the facets crisp.
                sampleXs.Add(0f);
                int mFirst = Mathf.FloorToInt(x0 / featureWidth) - 1, mLast = Mathf.FloorToInt((x0 + tileWidth) / featureWidth) + 1;
                for (int m = mFirst; m <= mLast; m++)
                {
                    float a = m * featureWidth + PlateauEdge(m, 0) * featureWidth - x0;
                    float b = m * featureWidth + PlateauEdge(m, 1) * featureWidth - x0;
                    if (a > 0f && a < tileWidth) sampleXs.Add(a);
                    if (b > 0f && b < tileWidth) sampleXs.Add(b);
                }
                sampleXs.Add(tileWidth);
            }
            else
            {
                int n = Mathf.CeilToInt(tileWidth / 0.75f);
                for (int i = 0; i <= n; i++) sampleXs.Add(tileWidth * i / n);
            }

            verts.Clear();
            tris.Clear();
            for (int i = 0; i < sampleXs.Count; i++)
            {
                float lx = sampleXs[i];
                float h = RidgeHeight(x0 + lx);
                verts.Add(new Vector3(lx, h, 0f));
                verts.Add(new Vector3(lx, -depthBelow, 0f));
                if (i == 0) continue;
                int a = (i - 1) * 2, b = i * 2;
                tris.Add(a); tris.Add(b); tris.Add(a + 1);
                tris.Add(b); tris.Add(b + 1); tris.Add(a + 1);
            }
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            // Vertex colours are white; the palette tint comes from _Color via the property block.
            mesh.RecalculateBounds();
        }

        // ------------------------------------------------------------------ props

        private void PlaceProps(Tile tile, float x0)
        {
            if (props.sprites == null || props.sprites.Length == 0 || props.perTile <= 0f) return;

            // Deterministic count per tile (whole part + fractional chance), so composition never depends on
            // a lucky roll. Each prop gets its own slot and sits on the highest crest found in that slot.
            int key = tile.Index * 31;
            int count = Mathf.FloorToInt(props.perTile);
            if (VisualUtil.Hash01(seed, key, 40) < props.perTile - count) count++;
            if (count == 0) return;
            float slotWidth = tileWidth / count;

            for (int s = 0; s < count; s++)
            {
                float lx = (s + 0.5f) * slotWidth;
                float ridge = RidgeHeight(x0 + lx);
                if (style != SilhouetteStyle.None)
                {
                    // Search the slot (excluding margins) for the best crest.
                    for (int k = 0; k < 7; k++)
                    {
                        float cx = (s + 0.15f + 0.7f * (k + VisualUtil.Hash01(seed, key + s, 42 + k)) / 7f) * slotWidth;
                        float h = RidgeHeight(x0 + cx);
                        if (h > ridge) { ridge = h; lx = cx; }
                    }
                    if (ridge < ridgeHeight * props.minRidgeFraction) continue;
                }
                else
                {
                    lx = (s + 0.15f + 0.7f * VisualUtil.Hash01(seed, key + s, 42)) * slotWidth;
                }

                Sprite sprite = props.sprites[Mathf.Min(props.sprites.Length - 1, (int)(VisualUtil.Hash01(seed, key + s, 53) * props.sprites.Length))];
                if (sprite == null) continue;
                SpriteRenderer r = propPool.Count > 0 ? propPool.Pop() : CreateProp();
                r.transform.SetParent(tile.Go.transform, false);
                r.sprite = sprite;
                float height = Mathf.Lerp(props.heightRange.x, props.heightRange.y, VisualUtil.Hash01(seed, key + s, 54));
                float scale = height / Mathf.Max(0.01f, sprite.bounds.size.y);
                bool flip = VisualUtil.Hash01(seed, key + s, 55) > 0.5f;
                r.transform.localScale = new Vector3(flip ? -scale : scale, scale, 1f);
                r.transform.localPosition = new Vector3(lx, ridge - props.sink, 0f);
                r.gameObject.SetActive(true);
                tile.Props.Add(r);
            }
        }

        private SpriteRenderer CreateProp()
        {
            var go = new GameObject("Prop");
            var r = go.AddComponent<SpriteRenderer>();
            r.sharedMaterial = spriteMaterial;
            r.sortingLayerName = sortingLayer;
            // Behind the silhouette mesh so a prop's base disappears into the ridge.
            r.sortingOrder = style == SilhouetteStyle.None ? sortingOrder : sortingOrder - 1;
            return r;
        }

        // ------------------------------------------------------------------ colour

        private void ApplyColours()
        {
            AtmosphereController atmo = AtmosphereController.Active;
            if (atmo == null) return;
            ref readonly AtmospherePalette p = ref atmo.Current;
            Color layerColor = p.LayerColor(depth);

            mpb.SetColor(ColorId, layerColor);
            foreach (KeyValuePair<int, Tile> pair in active)
            {
                Tile t = pair.Value;
                if (t.Renderer != null) t.Renderer.SetPropertyBlock(mpb);
                for (int i = 0; i < t.Props.Count; i++) t.Props[i].color = layerColor;
            }

            if (hazeRenderer != null)
            {
                mpb.SetColor(ColorId, p.haze);
                hazeRenderer.SetPropertyBlock(mpb);
            }
        }

        private void CreateHaze()
        {
            var go = new GameObject("Haze");
            go.transform.SetParent(transform, false);
            var mesh = new Mesh { name = "HazeBand" };
            // Vertical gradient: transparent at the top → hazeAlpha at the baseline → hazeDeepAlpha in the valleys.
            float w = 200f;
            var v = new[]
            {
                new Vector3(-w, hazeHeight), new Vector3(w, hazeHeight),
                new Vector3(-w, 0f), new Vector3(w, 0f),
                new Vector3(-w, -hazeDeepDistance), new Vector3(w, -hazeDeepDistance),
                new Vector3(-w, -depthBelow), new Vector3(w, -depthBelow),
            };
            float a1 = hazeAlpha, a2 = Mathf.Max(hazeAlpha, hazeDeepAlpha);
            var c = new[]
            {
                new Color(1, 1, 1, 0f), new Color(1, 1, 1, 0f),
                new Color(1, 1, 1, a1), new Color(1, 1, 1, a1),
                new Color(1, 1, 1, a2), new Color(1, 1, 1, a2),
                new Color(1, 1, 1, a2), new Color(1, 1, 1, a2),
            };
            mesh.vertices = v;
            mesh.colors = c;
            mesh.triangles = new[] { 0, 1, 2, 1, 3, 2, 2, 3, 4, 3, 5, 4, 4, 5, 6, 5, 7, 6 };
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            hazeRenderer = go.AddComponent<MeshRenderer>();
            hazeRenderer.sharedMaterial = meshMaterial;
            hazeRenderer.sortingLayerName = sortingLayer;
            hazeRenderer.sortingOrder = sortingOrder + 1;
        }
    }
}
