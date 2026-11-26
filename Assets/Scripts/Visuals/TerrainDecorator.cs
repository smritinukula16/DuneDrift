using System;
using System.Collections.Generic;
using DuneDrift.World;
using UnityEngine;

namespace DuneDrift.Visuals
{
    /// <summary>
    /// Scatters purely decorative props (rocks, cacti, shrubs, small ruins) on terrain chunks as they are built.
    ///
    /// - Visual only: plain SpriteRenderers, no colliders, so they can't affect physics or block the rider.
    /// - Drawn just behind the terrain mesh, so the part of each prop below the surface is hidden and props
    ///   appear planted in the sand. They are also drawn behind the rider.
    /// - Deterministic per (terrain seed, chunk index); pooled, placed once per chunk build (never per frame).
    /// - The run's start area is kept clear for a clean opening composition.
    /// </summary>
    public sealed class TerrainDecorator : MonoBehaviour
    {
        [Serializable]
        public struct Kind
        {
            public string name;
            public Sprite[] sprites;
            [Tooltip("Average number per 100 world units.")]
            [Min(0f)] public float perHundredUnits;
            public Vector2 heightRange;
            [Tooltip("Fraction of the prop's height sunk below the surface.")]
            [Range(0f, 0.5f)] public float sink;
            [Tooltip("0 = always upright (plants), 1 = fully follows the slope (rocks).")]
            [Range(0f, 1f)] public float slopeAlign;
            [Tooltip("Not placed where the slope (rise/run) is steeper than this.")]
            [Min(0f)] public float maxSlope;
            [Tooltip("sRGB tint applied to the white prop silhouette (then lit by the world light).")]
            public Color tint;
        }

        [SerializeField] private TerrainGenerator generator;
        [SerializeField] private Kind[] kinds = Array.Empty<Kind>();
        [SerializeField] private Material material;
        [SerializeField] private string sortingLayer = "Default";
        [Tooltip("Must be below the terrain mesh order so the buried base is hidden.")]
        [SerializeField] private int sortingOrder = -5;
        [SerializeField, Min(0f)] private float clearStartDistance = 22f;
        [SerializeField, Min(0f)] private float minSpacing = 1.6f;

        private readonly Dictionary<TerrainChunk, List<SpriteRenderer>> placed = new Dictionary<TerrainChunk, List<SpriteRenderer>>();
        private readonly Stack<SpriteRenderer> pool = new Stack<SpriteRenderer>();
        private readonly Stack<List<SpriteRenderer>> listPool = new Stack<List<SpriteRenderer>>();
        private readonly List<float> usedXs = new List<float>(32);

        public int ActivePropCount { get; private set; }

        private void Awake()
        {
            if (generator == null) generator = GetComponent<TerrainGenerator>();
        }

        private void OnEnable()
        {
            if (generator == null) return;
            generator.ChunkBuilt += Decorate;
            generator.ChunkReleased += Clear;
            // Chunks built before we subscribed (the generator builds in Awake).
            foreach (TerrainChunk chunk in generator.ActiveChunks)
                if (!placed.ContainsKey(chunk)) Decorate(chunk);
        }

        private void OnDisable()
        {
            if (generator == null) return;
            generator.ChunkBuilt -= Decorate;
            generator.ChunkReleased -= Clear;
        }

        /// <summary>All props currently placed (tests use this to verify they carry no colliders).</summary>
        public IEnumerable<SpriteRenderer> ActiveProps()
        {
            foreach (var list in placed.Values)
                foreach (var r in list) yield return r;
        }

        private void Decorate(TerrainChunk chunk)
        {
            Clear(chunk);
            TerrainProfile profile = generator.Profile;
            if (profile == null) return;

            List<SpriteRenderer> list = listPool.Count > 0 ? listPool.Pop() : new List<SpriteRenderer>(16);
            usedXs.Clear();
            int seed = profile.Seed * 31 + 977;
            float width = chunk.EndX - chunk.StartX;

            for (int k = 0; k < kinds.Length; k++)
            {
                Kind kind = kinds[k];
                if (kind.sprites == null || kind.sprites.Length == 0 || kind.perHundredUnits <= 0f) continue;
                float expected = kind.perHundredUnits * width / 100f;
                int slots = Mathf.Max(1, Mathf.CeilToInt(expected * 2f));
                float chance = expected / slots, slotWidth = width / slots;

                for (int s = 0; s < slots; s++)
                {
                    int key = (chunk.Index * 16 + k) * 64 + s;
                    if (VisualUtil.Hash01(seed, key, 1) > chance) continue;
                    float x = chunk.StartX + (s + 0.1f + 0.8f * VisualUtil.Hash01(seed, key, 2)) * slotWidth;
                    if (x < clearStartDistance) continue;
                    float slope = profile.GetSlope(x);
                    if (Mathf.Abs(slope) > kind.maxSlope) continue;
                    if (TooClose(x)) continue;

                    Sprite sprite = kind.sprites[Mathf.Min(kind.sprites.Length - 1, (int)(VisualUtil.Hash01(seed, key, 3) * kind.sprites.Length))];
                    if (sprite == null) continue;
                    float height = Mathf.Lerp(kind.heightRange.x, kind.heightRange.y, VisualUtil.Hash01(seed, key, 4));
                    float scale = height / Mathf.Max(0.01f, sprite.bounds.size.y);
                    bool flip = VisualUtil.Hash01(seed, key, 5) > 0.5f;
                    float angle = Mathf.Atan(slope) * Mathf.Rad2Deg * kind.slopeAlign;

                    SpriteRenderer r = pool.Count > 0 ? pool.Pop() : CreateRenderer();
                    r.sprite = sprite;
                    r.color = kind.tint;
                    Transform t = r.transform;
                    t.SetPositionAndRotation(new Vector3(x, profile.GetHeight(x) - height * kind.sink, 0f), Quaternion.Euler(0f, 0f, angle));
                    t.localScale = new Vector3(flip ? -scale : scale, scale, 1f);
                    r.gameObject.SetActive(true);
                    list.Add(r);
                    usedXs.Add(x);
                }
            }

            placed[chunk] = list;
            ActivePropCount += list.Count;
        }

        private bool TooClose(float x)
        {
            for (int i = 0; i < usedXs.Count; i++)
                if (Mathf.Abs(usedXs[i] - x) < minSpacing) return true;
            return false;
        }

        private void Clear(TerrainChunk chunk)
        {
            if (!placed.TryGetValue(chunk, out List<SpriteRenderer> list)) return;
            for (int i = 0; i < list.Count; i++)
            {
                list[i].gameObject.SetActive(false);
                pool.Push(list[i]);
            }
            ActivePropCount -= list.Count;
            list.Clear();
            listPool.Push(list);
            placed.Remove(chunk);
        }

        private SpriteRenderer CreateRenderer()
        {
            var go = new GameObject("Decoration");
            go.transform.SetParent(transform, false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sharedMaterial = material;
            r.sortingLayerName = sortingLayer;
            r.sortingOrder = sortingOrder;
            return r;
        }
    }
}
