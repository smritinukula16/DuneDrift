using System;
using System.Collections.Generic;
using DuneDrift.Core;
using DuneDrift.Visuals;
using DuneDrift.World;
using UnityEngine;

namespace DuneDrift.Gameplay
{
    /// <summary>
    /// Plans and spawns the course content (coins and obstacles) ahead of the rider.
    ///
    /// Planning runs along world x, independently of chunk instantiation, so coin patterns can see obstacles
    /// planned further ahead. Specs are instantiated when the terrain chunk containing them is built and
    /// recycled with it. Everything is deterministic per terrain seed.
    ///
    /// Fairness rules (verified by an autopilot test across seeds):
    /// - No obstacles before <see cref="firstObstacleDistance"/>. The opening is coins and dunes only.
    /// - Obstacles are short enough to clear with one jump; clusters are narrow enough for one jump.
    /// - Consecutive groups are separated by at least <see cref="minGapSeconds"/> at the estimated speed
    ///   (enough to land, recover and jump again).
    /// - Only on gentle slopes (no steep uphills where speed is low), and the approach must not contain a
    ///   convex crest that could launch the rider into the obstacle without a chance to jump.
    /// - Coin trails never run into obstacles; arcs over obstacles teach the jump.
    /// </summary>
    public sealed class CourseDirector : MonoBehaviour
    {
        [Serializable]
        public struct ObstacleType
        {
            public string name;
            public ObstacleKind kind;
            public Sprite[] sprites;
            [Tooltip("World height of the sprite.")]
            public Vector2 heightRange;
            [Tooltip("Hitbox as a fraction of the sprite's width/height (forgiving: < 1).")]
            public Vector2 hitbox;
            [Range(0f, 0.5f)] public float sink;
            [Range(0f, 1f)] public float slopeAlign;
            public Color tint;
            [Tooltip("Not used before this distance (m).")]
            [Min(0f)] public float unlockDistance;
            [Min(0f)] public float weight;
        }

        private enum SpecKind { Coin, Obstacle }

        private struct Spec
        {
            public SpecKind Kind;
            public float X, Y;
            public int Type, Sprite;
            public float Height;
            public bool Flip;
        }

        /// <summary>Tests force obstacles on/off before the scene loads (cleared after use).</summary>
        public static bool? ObstaclesEnabledOverride { get; set; }

        [SerializeField] private TerrainGenerator terrain;
        [SerializeField] private DifficultyDirector difficulty;
        [SerializeField] private ScoreSystem score;
        [SerializeField] private bool obstaclesEnabled = true;

        [Header("Rendering")]
        [SerializeField] private Sprite coinSprite;
        [SerializeField] private Sprite coinGlowSprite;
        [SerializeField] private Material coinMaterial;
        [SerializeField] private Material obstacleMaterial;
        [SerializeField] private Material sparkleMaterial;
        [SerializeField] private ObstacleType[] obstacleTypes = Array.Empty<ObstacleType>();

        [Header("Fairness")]
        [SerializeField, Min(0f)] private float firstObstacleDistance = 140f;
        [Tooltip("Minimum time between obstacle groups at the estimated riding speed.")]
        [SerializeField, Min(0.5f)] private float minGapSeconds = 1.8f;
        [Tooltip("Typical spacing between obstacle groups at difficulty 0 → 1 (m).")]
        [SerializeField] private Vector2 obstacleSpacing = new Vector2(62f, 27f);
        [Tooltip("Chance of a two-obstacle cluster at difficulty 0 → 1.")]
        [SerializeField] private Vector2 clusterChance = new Vector2(0f, 0.45f);
        [SerializeField, Min(0f)] private float clusterUnlockDistance = 330f;
        [SerializeField, Range(0.1f, 1f)] private float maxObstacleSlope = 0.42f;
        [SerializeField, Range(0f, 1f)] private float maxUphillSlope = 0.24f;
        [Tooltip("Max slope decrease per unit in the approach (convex crests launch the rider).")]
        [SerializeField, Range(0.01f, 0.3f)] private float maxApproachConvexity = 0.055f;

        [Header("Coins")]
        [SerializeField, Min(0f)] private float firstCoinDistance = 16f;
        [Tooltip("Coin centre height above the sand for ground trails.")]
        [SerializeField, Min(0.4f)] private float coinHeight = 0.8f;
        [SerializeField, Min(0.6f)] private float coinSpacing = 1.45f;
        [SerializeField] private Vector2 coinPatternSpacing = new Vector2(24f, 18f);
        [SerializeField] private Vector2 coinArcOverObstacleChance = new Vector2(0.85f, 0.5f);

        public event Action<Vector3, int> CoinCollected;
        public event Action<Obstacle> ObstacleHit;

        public bool ObstaclesEnabled => obstaclesEnabled;
        public int ObstaclesSpawned { get; private set; }
        public int CoinsSpawned { get; private set; }
        public IReadOnlyList<Obstacle> ActiveObstacles => activeObstacles;
        public IReadOnlyList<Coin> ActiveCoins => activeCoins;

        private readonly List<Spec> pending = new List<Spec>(128);
        private readonly List<Spec> plannedObstacles = new List<Spec>(64);   // for coin conflict checks
        private readonly Dictionary<TerrainChunk, List<Component>> content = new Dictionary<TerrainChunk, List<Component>>();
        private readonly Stack<List<Component>> listPool = new Stack<List<Component>>();
        private readonly Stack<Coin> coinPool = new Stack<Coin>();
        private readonly Stack<Obstacle> obstaclePool = new Stack<Obstacle>();
        private readonly List<Coin> activeCoins = new List<Coin>(64);
        private readonly List<Obstacle> activeObstacles = new List<Obstacle>(32);

        private float plannedUntil;
        private float nextObstacleX;
        private float nextCoinX;
        private int groupCounter;
        private int coinPatternCounter;
        private int seed;
        private int collectibleLayer, hazardLayer;
        private ParticleSystem sparkles;
        private ParticleSystem.EmitParams emit;

        private void Awake()
        {
            if (ObstaclesEnabledOverride.HasValue)
            {
                obstaclesEnabled = ObstaclesEnabledOverride.Value;
                ObstaclesEnabledOverride = null;
            }
            collectibleLayer = Mathf.Max(0, LayerMask.NameToLayer("Collectible"));
            hazardLayer = Mathf.Max(0, LayerMask.NameToLayer("Hazard"));
            nextObstacleX = firstObstacleDistance;
            // TerrainGenerator (execution order -50) has already created its seeded runtime profile.
            seed = terrain != null && terrain.Profile != null ? terrain.Profile.Seed * 7 + 101 : 101;
            nextCoinX = firstCoinDistance;
            if (sparkleMaterial != null)
                sparkles = ParticleFactory.Create("CoinSparkles", transform, sparkleMaterial, 60, -0.1f, "Default", 8, 1f, 0.2f);
            emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        }

        private void OnEnable()
        {
            if (terrain == null) return;
            terrain.ChunkBuilt += OnChunkBuilt;
            terrain.ChunkReleased += OnChunkReleased;
        }

        private void Start()
        {
            // The generator builds its first chunks in Awake, before we subscribed.
            var initial = new List<TerrainChunk>(terrain.ActiveChunks);
            initial.Sort((a, b) => a.Index.CompareTo(b.Index));
            foreach (TerrainChunk chunk in initial)
                if (!content.ContainsKey(chunk)) OnChunkBuilt(chunk);
        }

        private void OnDisable()
        {
            if (terrain == null) return;
            terrain.ChunkBuilt -= OnChunkBuilt;
            terrain.ChunkReleased -= OnChunkReleased;
        }

        private void Update()
        {
            float dt = Time.deltaTime, time = Time.time;
            for (int i = activeCoins.Count - 1; i >= 0; i--)
            {
                Coin c = activeCoins[i];
                if (!c.Animate(dt, time))
                {
                    c.gameObject.SetActive(false);
                    activeCoins.RemoveAt(i);
                }
            }
        }

        // ================================================================== events from content

        internal void OnCoinCollected(Coin coin)
        {
            if (score != null) score.AddCoin();
            Vector3 p = coin.transform.position;
            if (sparkles != null)
            {
                for (int i = 0; i < 10; i++)
                {
                    float a = i * 0.628f + VisualUtil.Hash01(i, Time.frameCount) * 0.5f;
                    emit.position = p;
                    emit.velocity = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * (1.5f + VisualUtil.Hash01(Time.frameCount, i) * 1.5f);
                    emit.startSize = 0.06f + 0.05f * VisualUtil.Hash01(i, 3);
                    emit.startLifetime = 0.45f;
                    emit.startColor = i % 2 == 0 ? new Color(1f, 0.86f, 0.4f) : Color.white;
                    sparkles.Emit(emit, 1);
                }
            }
            CoinCollected?.Invoke(p, score != null ? score.Coins : 0);
        }

        internal void OnObstacleHit(Obstacle obstacle) => ObstacleHit?.Invoke(obstacle);

        // ================================================================== streaming

        private void OnChunkBuilt(TerrainChunk chunk)
        {
            if (content.ContainsKey(chunk)) OnChunkReleased(chunk);
            PlanUntil(chunk.EndX + 45f);

            List<Component> list = listPool.Count > 0 ? listPool.Pop() : new List<Component>(16);
            while (pending.Count > 0 && pending[0].X < chunk.EndX)
            {
                Spec s = pending[0];
                pending.RemoveAt(0);
                if (s.X < chunk.StartX) continue;   // belongs to a chunk already passed
                list.Add(s.Kind == SpecKind.Coin ? SpawnCoin(s) : (Component)SpawnObstacle(s));
            }
            content[chunk] = list;
        }

        private void OnChunkReleased(TerrainChunk chunk)
        {
            if (!content.TryGetValue(chunk, out List<Component> list)) return;
            foreach (Component c in list)
            {
                c.gameObject.SetActive(false);
                if (c is Coin coin) { activeCoins.Remove(coin); coinPool.Push(coin); }
                else if (c is Obstacle ob) { activeObstacles.Remove(ob); obstaclePool.Push(ob); }
            }
            list.Clear();
            listPool.Push(list);
            content.Remove(chunk);
        }

        // ================================================================== planning

        private float Rand(int a, int b) => VisualUtil.Hash01(seed, a * 131 + b);
        private TerrainProfile Profile => terrain.Profile;
        private float EstimatedSpeed(float x) => (difficulty != null ? difficulty.TargetSpeedAt(x) : 11f) + 3f;
        private float DifficultyAt(float x) => difficulty != null ? difficulty.DifficultyAt(x) : 0f;

        private void PlanUntil(float limit)
        {
            while (plannedUntil < limit)
            {
                float segEnd = plannedUntil + 10f;
                // Obstacles are planned further ahead so coin trails can avoid them.
                while (obstaclesEnabled && nextObstacleX < segEnd + 30f) PlanObstacleGroup();
                while (nextCoinX < segEnd) PlanCoinPattern();
                plannedUntil = segEnd;
            }
        }

        private void PlanObstacleGroup()
        {
            int g = groupCounter++;
            float x0 = nextObstacleX;
            float d = DifficultyAt(x0);
            float speed = EstimatedSpeed(x0);

            // Compose: one obstacle, or a narrow cluster of two.
            int typeA = PickType(x0, Rand(g, 1));
            if (typeA < 0) { nextObstacleX = x0 + 10f; return; }
            bool cluster = x0 >= clusterUnlockDistance && Rand(g, 2) < Mathf.Lerp(clusterChance.x, clusterChance.y, d)
                           && obstacleTypes[typeA].kind != ObstacleKind.Bramble;
            int typeB = cluster ? PickType(x0, Rand(g, 3)) : -1;
            if (typeB >= 0 && obstacleTypes[typeB].kind == ObstacleKind.Bramble) typeB = -1;

            Spec a = MakeObstacleSpec(typeA, g, 10, out float widthA);
            Spec b = default;
            float widthB = 0f, gapAB = 0f;
            if (typeB >= 0)
            {
                b = MakeObstacleSpec(typeB, g, 20, out widthB);
                gapAB = Mathf.Lerp(1.0f, 1.8f, Rand(g, 4));
            }
            float groupWidth = widthA + (typeB >= 0 ? gapAB + widthB : 0f);

            // Search forward for a fair spot.
            float spot = -1f;
            for (int k = 0; k < 10; k++)
            {
                float cand = x0 + k * 3f;
                if (IsFairSpot(cand, groupWidth, speed)) { spot = cand; break; }
            }
            if (spot < 0f)
            {
                nextObstacleX = x0 + 30f;
                return;
            }

            a.X = spot + widthA * 0.5f;
            AddSpec(a);
            plannedObstacles.Add(a);
            float top = Profile.GetHeight(a.X) + a.Height;
            if (typeB >= 0)
            {
                b.X = spot + widthA + gapAB + widthB * 0.5f;
                AddSpec(b);
                plannedObstacles.Add(b);
                top = Mathf.Max(top, Profile.GetHeight(b.X) + b.Height);
            }

            if (Rand(g, 5) < Mathf.Lerp(coinArcOverObstacleChance.x, coinArcOverObstacleChance.y, d))
                PlanArc(spot + groupWidth * 0.5f, top, speed, g);

            float spacing = Mathf.Lerp(obstacleSpacing.x, obstacleSpacing.y, d) * Mathf.Lerp(0.8f, 1.3f, Rand(g, 6));
            nextObstacleX = spot + groupWidth + Mathf.Max(speed * minGapSeconds, spacing);
        }

        private int PickType(float x, float r)
        {
            float total = 0f;
            for (int i = 0; i < obstacleTypes.Length; i++)
                if (x >= obstacleTypes[i].unlockDistance && obstacleTypes[i].sprites != null && obstacleTypes[i].sprites.Length > 0)
                    total += obstacleTypes[i].weight;
            if (total <= 0f) return -1;
            float pick = r * total;
            for (int i = 0; i < obstacleTypes.Length; i++)
            {
                if (x < obstacleTypes[i].unlockDistance || obstacleTypes[i].sprites == null || obstacleTypes[i].sprites.Length == 0) continue;
                pick -= obstacleTypes[i].weight;
                if (pick <= 0f) return i;
            }
            return -1;
        }

        private Spec MakeObstacleSpec(int type, int g, int salt, out float hitWidth)
        {
            ObstacleType t = obstacleTypes[type];
            int sprite = Mathf.Min(t.sprites.Length - 1, (int)(Rand(g, salt) * t.sprites.Length));
            float height = Mathf.Lerp(t.heightRange.x, t.heightRange.y, Rand(g, salt + 1));
            Sprite s = t.sprites[sprite];
            float scale = height / Mathf.Max(0.01f, s.bounds.size.y);
            hitWidth = s.bounds.size.x * scale * t.hitbox.x;
            return new Spec { Kind = SpecKind.Obstacle, Type = type, Sprite = sprite, Height = height, Flip = Rand(g, salt + 2) > 0.5f };
        }

        /// <summary>The fairness rules for an obstacle group covering [x, x + width].</summary>
        public bool IsFairSpot(float x, float width, float speed)
        {
            TerrainProfile p = Profile;
            for (float s = x - 1.5f; s <= x + width + 1.5f; s += 0.5f)
            {
                float slope = p.GetSlope(s);
                if (Mathf.Abs(slope) > maxObstacleSlope || slope > maxUphillSlope) return false;
            }
            // Approach: ~1 s of riding before the obstacle must stay on the ground (no launching crests).
            // Convexity is measured over a 6 m baseline so the small sand ripples (λ ≈ 7 m) average out
            // while real dune crests are still detected.
            float approach = speed * 1.0f;
            for (float s = x - approach; s <= x; s += 1f)
            {
                float convexity = (p.GetSlope(s - 3f) - p.GetSlope(s + 3f)) / 6f;
                if (convexity > maxApproachConvexity) return false;
            }
            // Landing zone after the obstacle must not be a wall.
            for (float s = x + width; s <= x + width + speed * 0.6f; s += 1f)
                if (p.GetSlope(s) > maxUphillSlope + 0.15f) return false;
            return true;
        }

        private void PlanCoinPattern()
        {
            int c = coinPatternCounter++;
            float x0 = nextCoinX;
            float d = DifficultyAt(x0);
            int count = 5 + (int)(Rand(c, 50) * 4f);
            float length = (count - 1) * coinSpacing;

            // Shift past any obstacle the trail would run into (arcs over obstacles are planned separately).
            for (int i = 0; i < plannedObstacles.Count; i++)
            {
                float ox = plannedObstacles[i].X;
                if (ox > x0 - 4f && ox < x0 + length + 4f) x0 = ox + 6f;
            }

            bool highArc = x0 > 60f && Rand(c, 51) < Mathf.Lerp(0.15f, 0.4f, d);
            if (highArc)
            {
                // A jump-height arc over open ground: rewards jumping (and flipping) for coins.
                float speed = EstimatedSpeed(x0);
                PlanArc(x0 + length * 0.5f, Profile.GetHeight(x0 + length * 0.5f) + 0.2f, speed, 1000 + c);
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    float x = x0 + i * coinSpacing;
                    AddCoin(x, Profile.GetHeight(x) + coinHeight);
                }
            }

            nextCoinX = x0 + length + Mathf.Lerp(coinPatternSpacing.x, coinPatternSpacing.y, d) * Mathf.Lerp(0.8f, 1.3f, Rand(c, 52));
        }

        /// <summary>A five-coin arc centred on <paramref name="centerX"/> whose peak sits above <paramref name="topY"/>.</summary>
        private void PlanArc(float centerX, float topY, float speed, int salt)
        {
            float span = Mathf.Lerp(3.2f, 4.2f, Mathf.InverseLerp(11f, 18f, speed));
            float peak = topY + 1.15f;
            for (int i = 0; i < 5; i++)
            {
                float u = (i - 2) / 2f;
                float x = centerX + u * span;
                float ground = Profile.GetHeight(x) + coinHeight;
                float y = Mathf.Lerp(Mathf.Max(ground, peak - 1.4f), peak, 1f - u * u);
                AddCoin(x, Mathf.Max(y, ground));
            }
        }

        private void AddCoin(float x, float y)
        {
            // Never inside or touching the sand.
            y = Mathf.Max(y, Profile.GetHeight(x) + 0.6f);
            AddSpec(new Spec { Kind = SpecKind.Coin, X = x, Y = y });
        }

        private void AddSpec(Spec s)
        {
            int i = pending.Count;
            while (i > 0 && pending[i - 1].X > s.X) i--;
            pending.Insert(i, s);
        }

        // ================================================================== spawning

        private Coin SpawnCoin(Spec s)
        {
            Coin coin = coinPool.Count > 0 ? coinPool.Pop() : CreateCoin();
            coin.Spawn(new Vector3(s.X, s.Y, 0f), s.X * 0.37f);
            activeCoins.Add(coin);
            CoinsSpawned++;
            return coin;
        }

        private Coin CreateCoin()
        {
            var go = new GameObject("Coin") { layer = collectibleLayer };
            go.transform.SetParent(transform, false);
            var col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.32f;

            var visual = new GameObject("Visual").transform;
            visual.SetParent(go.transform, false);
            SpriteRenderer glow = null;
            if (coinGlowSprite != null)
            {
                var glowGo = new GameObject("Glow");
                glowGo.transform.SetParent(visual, false);
                glow = glowGo.AddComponent<SpriteRenderer>();
                glow.sprite = coinGlowSprite;
                glow.sharedMaterial = coinMaterial;
                glow.color = new Color(1f, 0.85f, 0.45f, 0.35f);
                glow.sortingOrder = 3;
                float g = 1.1f / Mathf.Max(0.01f, coinGlowSprite.bounds.size.x);
                glowGo.transform.localScale = new Vector3(g, g, 1f);
            }
            var face = new GameObject("Face");
            face.transform.SetParent(visual, false);
            var r = face.AddComponent<SpriteRenderer>();
            r.sprite = coinSprite;
            r.sharedMaterial = coinMaterial;
            r.sortingOrder = 4;
            float k = 0.5f / Mathf.Max(0.01f, coinSprite.bounds.size.x);
            face.transform.localScale = new Vector3(k, k, 1f);

            var coin = go.AddComponent<Coin>();
            coin.Init(this, visual, r, glow);
            return coin;
        }

        private Obstacle SpawnObstacle(Spec s)
        {
            Obstacle ob = obstaclePool.Count > 0 ? obstaclePool.Pop() : CreateObstacle();
            ObstacleType t = obstacleTypes[s.Type];
            Sprite sprite = t.sprites[s.Sprite];
            var r = ob.GetComponent<SpriteRenderer>();
            r.sprite = sprite;
            r.color = t.tint;

            float scale = s.Height / Mathf.Max(0.01f, sprite.bounds.size.y);
            float slope = Profile.GetSlope(s.X);
            float y = Profile.GetHeight(s.X) - s.Height * t.sink;
            ob.transform.SetPositionAndRotation(new Vector3(s.X, y, 0f), Quaternion.Euler(0f, 0f, Mathf.Atan(slope) * Mathf.Rad2Deg * t.slopeAlign));
            ob.transform.localScale = new Vector3(s.Flip ? -scale : scale, scale, 1f);

            // Forgiving hitbox in sprite-local units, resting on the sprite's base (pivot = bottom centre).
            var box = ob.GetComponent<BoxCollider2D>();
            Vector2 size = sprite.bounds.size;
            box.size = new Vector2(size.x * t.hitbox.x, size.y * t.hitbox.y);
            // Base of the hitbox = ground level, which sits sink × height above the sprite's (buried) base.
            box.offset = new Vector2(0f, size.y * t.sink + size.y * t.hitbox.y * 0.5f);

            float halfW = size.x * scale * t.hitbox.x * 0.5f;
            ob.Kind = t.kind;
            ob.StartX = s.X - halfW;
            ob.EndX = s.X + halfW;
            ob.TopY = y + s.Height;
            ob.gameObject.SetActive(true);
            activeObstacles.Add(ob);
            ObstaclesSpawned++;
            return ob;
        }

        private Obstacle CreateObstacle()
        {
            var go = new GameObject("Obstacle") { layer = hazardLayer };
            go.transform.SetParent(transform, false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sharedMaterial = obstacleMaterial;
            r.sortingOrder = 3;   // in front of the terrain surface, behind the rider
            var box = go.AddComponent<BoxCollider2D>();
            box.isTrigger = true;
            var ob = go.AddComponent<Obstacle>();
            ob.Owner = this;
            return ob;
        }
    }
}
