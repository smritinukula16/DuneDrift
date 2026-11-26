using System.Collections.Generic;
using UnityEngine;

namespace DuneDrift.World
{
    /// <summary>
    /// Streams endless terrain around a target (the player) by building pooled <see cref="TerrainChunk"/>s
    /// from a <see cref="TerrainProfile"/>. Chunks ahead are built before they are visible; chunks far
    /// behind are recycled. Chunks inherit this GameObject's layer (set it to "Ground").
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class TerrainGenerator : MonoBehaviour
    {
        [Header("Source")]
        [Tooltip("Profile asset. A runtime copy is used in Play mode so the asset is never modified.")]
        [SerializeField] private TerrainProfile profile;
        [Tooltip("Chunks are streamed around this transform's x position.")]
        [SerializeField] private Transform target;

        [Header("Chunking")]
        [SerializeField, Min(5f)] private float chunkWidth = 40f;
        [Tooltip("Surface samples per world unit. Higher = smoother curves, more vertices.")]
        [SerializeField, Range(0.5f, 8f)] private float samplesPerUnit = 2f;
        [SerializeField, Range(1, 8)] private int chunksAhead = 3;
        [SerializeField, Range(0, 4)] private int chunksBehind = 1;

        [Header("Look")]
        [SerializeField] private Material material;
        [SerializeField] private int sortingOrder = 0;
        [SerializeField, Min(1f)] private float depth = 40f;
        [SerializeField, Min(0f)] private float crestThickness = 0.22f;
        [Tooltip("Distance below the surface over which the sand darkens to the bottom colour.")]
        [SerializeField, Min(0.1f)] private float gradientDepth = 16f;
        [Header("Sand Colours (sRGB; lit by the world Global Light 2D)")]
        [SerializeField] private Color crestColor = new Color(1.00f, 0.88f, 0.64f);
        [SerializeField] private Color topColor = new Color(0.98f, 0.70f, 0.42f);
        [SerializeField] private Color midColor = new Color(0.92f, 0.57f, 0.34f);
        [SerializeField] private Color strataColor = new Color(0.82f, 0.47f, 0.31f);
        [SerializeField] private Color deepColor = new Color(0.70f, 0.37f, 0.27f);
        [SerializeField] private Color bottomColor = new Color(0.46f, 0.23f, 0.21f);
        [SerializeField] private Color shadeColor = new Color(0.80f, 0.48f, 0.40f);
        [SerializeField, Range(0f, 1f)] private float shadeStrength = 0.55f;
        [Header("Sediment Strata")]
        [SerializeField, Min(0.5f)] private float strataDepth1 = 2.2f;
        [SerializeField, Min(1f)] private float strataDepth2 = 5.2f;
        [SerializeField, Min(0.02f)] private float strataThickness = 0.32f;
        [SerializeField, Min(0f)] private float strataWave = 0.55f;

        private readonly Dictionary<int, TerrainChunk> activeChunks = new Dictionary<int, TerrainChunk>();
        private readonly Stack<TerrainChunk> pool = new Stack<TerrainChunk>();
        private readonly List<int> releaseBuffer = new List<int>();

        /// <summary>
        /// When set before the scene loads, forces the terrain seed (used by tests; could drive daily
        /// challenges). Cleared automatically after use.
        /// </summary>
        public static int? SeedOverride { get; set; }

        /// <summary>The runtime profile in use (a copy of the assigned asset).</summary>
        public TerrainProfile Profile => profile;
        public IReadOnlyCollection<TerrainChunk> ActiveChunks => activeChunks.Values;

        /// <summary>Raised after a chunk has been built (or rebuilt from the pool) for a new index.</summary>
        public event System.Action<TerrainChunk> ChunkBuilt;
        /// <summary>Raised just before a chunk is returned to the pool.</summary>
        public event System.Action<TerrainChunk> ChunkReleased;
        /// <summary>Total chunk mesh builds since start (each build = one new chunk index, never per frame).</summary>
        public int TotalChunkBuilds { get; private set; }
        public int ActiveChunkCount => activeChunks.Count;
        public float ChunkWidth => chunkWidth;

        private void Awake()
        {
            if (profile == null)
            {
                Debug.LogError("[TerrainGenerator] No TerrainProfile assigned; terrain cannot be generated.", this);
                enabled = false;
                return;
            }
            if (material == null) Debug.LogWarning("[TerrainGenerator] No material assigned; terrain will render magenta.", this);

            // Work on a copy so seeding never dirties the project asset.
            profile = Instantiate(profile);
            profile.PrepareForRun(SeedOverride);
            SeedOverride = null;

            // Build the starting area immediately so physics has ground on the very first frame.
            RefreshChunks();
        }

        private void Update()
        {
            RefreshChunks();
        }

        private void OnDestroy()
        {
            // Destroy the runtime profile copy (never the asset: Awake replaced the reference).
            if (Application.isPlaying && profile != null && !UnityEditorAssetCheck(profile)) Destroy(profile);
        }

        private static bool UnityEditorAssetCheck(Object o)
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.Contains(o);
#else
            return false;
#endif
        }

        /// <summary>Surface height at world x (delegates to the profile).</summary>
        public float GetHeight(float x) => profile != null ? profile.GetHeight(x) : 0f;

        private void RefreshChunks()
        {
            float x = target != null ? target.position.x : transform.position.x;
            int center = Mathf.FloorToInt(x / chunkWidth);
            int first = center - chunksBehind;
            int last = center + chunksAhead;

            releaseBuffer.Clear();
            foreach (var pair in activeChunks)
                if (pair.Key < first || pair.Key > last) releaseBuffer.Add(pair.Key);
            foreach (int index in releaseBuffer) Release(index);

            for (int i = first; i <= last; i++)
                if (!activeChunks.ContainsKey(i)) Spawn(i);
        }

        private void Spawn(int index)
        {
            TerrainChunk chunk = pool.Count > 0 ? pool.Pop() : CreateChunk();
            var style = new TerrainChunk.Style
            {
                Depth = depth,
                CrestThickness = crestThickness,
                GradientDepth = gradientDepth,
                CrestColor = crestColor,
                TopColor = topColor,
                MidColor = midColor,
                StrataColor = strataColor,
                DeepColor = deepColor,
                BottomColor = bottomColor,
                ShadeColor = shadeColor,
                ShadeStrength = shadeStrength,
                StrataDepth1 = strataDepth1,
                StrataDepth2 = Mathf.Max(strataDepth2, strataDepth1 + strataThickness + 0.5f),
                StrataThickness = strataThickness,
                StrataWave = strataWave,
            };
            int segments = Mathf.Max(2, Mathf.CeilToInt(chunkWidth * samplesPerUnit));
            chunk.Build(index, index * chunkWidth, chunkWidth, segments, profile, style);
            activeChunks.Add(index, chunk);
            TotalChunkBuilds++;
            ChunkBuilt?.Invoke(chunk);
        }

        private void Release(int index)
        {
            TerrainChunk chunk = activeChunks[index];
            activeChunks.Remove(index);
            ChunkReleased?.Invoke(chunk);
            chunk.gameObject.SetActive(false);
            pool.Push(chunk);
        }

        private TerrainChunk CreateChunk()
        {
            var go = new GameObject("TerrainChunk", typeof(MeshFilter), typeof(MeshRenderer), typeof(EdgeCollider2D));
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = sortingOrder;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return go.AddComponent<TerrainChunk>();
        }
    }
}
