using UnityEngine;

namespace DuneDrift.Visuals
{
    /// <summary>
    /// Sun (disc + large soft glow), moon and a twinkling star field, all attached to the camera so they sit
    /// at "infinite" distance. Heights and colours come from the atmosphere palette. The star field is one
    /// mesh of small quads; twinkling rewrites a cached Color32 buffer (no per-frame allocations).
    /// </summary>
    public sealed class CelestialBodies : MonoBehaviour
    {
        [SerializeField] private Camera targetCamera;
        [SerializeField] private SpriteRenderer sun;
        [SerializeField] private SpriteRenderer sunGlow;
        [SerializeField] private SpriteRenderer moon;
        [SerializeField] private MeshFilter stars;

        [Header("Placement (viewport)")]
        [SerializeField, Range(0f, 1f)] private float sunX = 0.64f;
        [SerializeField, Range(0f, 1f)] private float moonX = 0.2f;
        [Tooltip("Sun diameter as a fraction of screen height.")]
        [SerializeField, Range(0.02f, 0.5f)] private float sunSize = 0.15f;
        [SerializeField, Range(0.1f, 3f)] private float glowSize = 1.5f;
        [SerializeField, Range(0.02f, 0.3f)] private float moonSize = 0.09f;

        [Header("Stars")]
        [SerializeField, Range(0, 400)] private int starCount = 160;
        [SerializeField] private int starSeed = 9001;
        [Tooltip("Stars only appear above this viewport height.")]
        [SerializeField, Range(0f, 1f)] private float starMinHeight = 0.35f;

        private Mesh starMesh;
        private MeshRenderer starRenderer;
        private Color32[] starColors;
        private float[] starPhase;
        private float[] starBrightness;
        private float builtSize = -1f, builtAspect = -1f;

        private void Awake()
        {
            if (targetCamera == null) targetCamera = GetComponentInParent<Camera>();
        }

        private void OnDestroy()
        {
            if (starMesh != null) Destroy(starMesh);
        }

        private void LateUpdate() => Apply(Time.time);

        internal void Apply(float time)
        {
            AtmosphereController atmo = AtmosphereController.Active;
            if (atmo == null || targetCamera == null) return;
            ref readonly AtmospherePalette p = ref atmo.Current;
            Vector2 half = VisualUtil.HalfExtents(targetCamera);
            if (!Mathf.Approximately(builtSize, targetCamera.orthographicSize) || !Mathf.Approximately(builtAspect, targetCamera.aspect))
                BuildStars(half);

            float screenH = half.y * 2f;
            if (sun != null)
            {
                Vector3 pos = ViewportToLocal(sunX, p.sunHeight, half);
                PlaceSprite(sun, pos, screenH * sunSize, p.sunColor);
                if (sunGlow != null) PlaceSprite(sunGlow, pos, screenH * glowSize, p.sunGlow);
            }
            if (moon != null)
            {
                PlaceSprite(moon, ViewportToLocal(moonX, p.moonHeight, half), screenH * moonSize, new Color(0.96f, 0.93f, 1f, p.moonAlpha));
            }
            if (starMesh != null) TwinkleStars(p.starAlpha, time);
        }

        private Vector3 ViewportToLocal(float vx, float vy, Vector2 half) =>
            new Vector3((vx - 0.5f) * 2f * half.x, (vy - 0.5f) * 2f * half.y, 0f);

        private static void PlaceSprite(SpriteRenderer r, Vector3 localPos, float worldSize, Color color)
        {
            Transform t = r.transform;
            t.localPosition = new Vector3(localPos.x, localPos.y, t.localPosition.z);
            float spriteSize = r.sprite != null ? r.sprite.bounds.size.y : 1f;
            float s = worldSize / Mathf.Max(spriteSize, 0.0001f);
            t.localScale = new Vector3(s, s, 1f);
            r.color = color;
            r.enabled = color.a > 0.003f;
        }

        private void BuildStars(Vector2 half)
        {
            builtSize = targetCamera.orthographicSize;
            builtAspect = targetCamera.aspect;
            if (stars == null || starCount <= 0) return;

            if (starMesh == null)
            {
                starMesh = new Mesh { name = "Stars" };
                starMesh.MarkDynamic();
                stars.sharedMesh = starMesh;
            }

            var verts = new Vector3[starCount * 4];
            var tris = new int[starCount * 6];
            starColors = new Color32[starCount * 4];
            starPhase = new float[starCount];
            starBrightness = new float[starCount];
            for (int i = 0; i < starCount; i++)
            {
                float x = (VisualUtil.Hash01(starSeed, i, 0) - 0.5f) * 2.1f * half.x;
                float vy = Mathf.Lerp(starMinHeight, 1.02f, Mathf.Sqrt(VisualUtil.Hash01(starSeed, i, 1)));
                float y = (vy - 0.5f) * 2f * half.y;
                float big = VisualUtil.Hash01(starSeed, i, 2);
                float s = Mathf.Lerp(0.012f, 0.045f, big * big * big) * half.y / 7f;
                starPhase[i] = VisualUtil.Hash01(starSeed, i, 3) * 6.283f;
                // Fainter low in the sky (horizon glow washes them out).
                starBrightness[i] = Mathf.Lerp(0.35f, 1f, big) * Mathf.InverseLerp(starMinHeight, starMinHeight + 0.2f, vy);
                int v = i * 4;
                verts[v] = new Vector3(x - s, y - s);
                verts[v + 1] = new Vector3(x - s, y + s);
                verts[v + 2] = new Vector3(x + s, y + s);
                verts[v + 3] = new Vector3(x + s, y - s);
                int t = i * 6;
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }
            starMesh.Clear();
            starMesh.vertices = verts;
            starMesh.colors32 = starColors;
            starMesh.triangles = tris;
            starMesh.RecalculateBounds();
        }

        private void TwinkleStars(float alpha, float time)
        {
            if (starRenderer == null) starRenderer = stars.GetComponent<MeshRenderer>();
            starRenderer.enabled = alpha > 0.01f;
            if (!starRenderer.enabled) return;
            for (int i = 0; i < starPhase.Length; i++)
            {
                float tw = 0.75f + 0.25f * Mathf.Sin(time * (1.3f + (i % 7) * 0.37f) + starPhase[i]);
                byte a = (byte)(Mathf.Clamp01(alpha * starBrightness[i] * tw) * 255f);
                var c = new Color32(255, 250, 240, a);
                int v = i * 4;
                starColors[v] = starColors[v + 1] = starColors[v + 2] = starColors[v + 3] = c;
            }
            starMesh.SetColors(starColors);
        }
    }
}
