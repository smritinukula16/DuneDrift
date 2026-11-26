using DuneDrift.CameraSystem;
using DuneDrift.Visuals;
using UnityEngine;

namespace DuneDrift.Player
{
    /// <summary>
    /// Gameplay-driven effects for the rider: sand spray that scales with speed, landing dust, a golden burst
    /// on landed tricks, a crash dust cloud and camera impulses. Purely cosmetic and capped; particles are
    /// script-emitted with a reused EmitParams, so nothing allocates per frame.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerEffects : MonoBehaviour
    {
        [SerializeField] private Material sandMaterial;
        [SerializeField] private Material glowMaterial;
        [SerializeField] private CameraFollow cameraFollow;

        [Header("Sand spray")]
        [SerializeField, Range(10, 300)] private int maxSandParticles = 120;
        [SerializeField, Min(0f)] private float sprayPerSecondAtMaxSpeed = 55f;
        [SerializeField] private Color sprayColor = new Color(1.00f, 0.82f, 0.58f, 0.9f);
        [SerializeField] private Color dustColor = new Color(0.96f, 0.76f, 0.56f, 0.3f);

        [Header("Trick burst")]
        [SerializeField, Range(5, 150)] private int maxSparkles = 60;
        [SerializeField] private Color sparkleColor = new Color(1.00f, 0.86f, 0.48f, 1f);

        [Header("Camera")]
        [SerializeField, Min(0f)] private float landingShake = 0.06f;
        [SerializeField, Min(0f)] private float crashShake = 0.32f;

        private PlayerController controller;
        private CircleCollider2D circle;
        private ParticleSystem sand;
        private ParticleSystem sparkles;
        private ParticleSystem.EmitParams emit;
        private float sprayAccumulator;
        private uint randomState = 0x2545F491u;

        public ParticleSystem Sand => sand;
        public ParticleSystem Sparkles => sparkles;

        private void Awake()
        {
            controller = GetComponent<PlayerController>();
            circle = GetComponent<CircleCollider2D>();
            if (cameraFollow == null && Camera.main != null) cameraFollow = Camera.main.GetComponent<CameraFollow>();

            // Effects live outside the player hierarchy so they never rotate/scale with the rider.
            Transform holder = new GameObject("PlayerEffects").transform;
            sand = ParticleFactory.Create("SandSpray", holder, sandMaterial, maxSandParticles, 0.55f, "Default", 6, 0.7f, 1.5f);
            sparkles = ParticleFactory.Create("TrickSparkles", holder, glowMaterial, maxSparkles, 0.2f, "Player", 30, 1f, 0.2f);
            emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        }

        private void OnDestroy()
        {
            if (sand != null) Destroy(sand.transform.parent.gameObject);
        }

        private void OnEnable()
        {
            controller.Landed += OnLanded;
            controller.Crashed += OnCrashed;
        }

        private void OnDisable()
        {
            controller.Landed -= OnLanded;
            controller.Crashed -= OnCrashed;
        }

        private void Update() => Tick(Time.deltaTime);

        internal void Tick(float dt)
        {
            if (sand == null || dt <= 0f) return;
            bool spraying = controller.IsRunning && controller.IsGrounded;
            if (!spraying) { sprayAccumulator = 0f; return; }

            float speed01 = Mathf.Clamp01(controller.Speed / Mathf.Max(1f, controller.MaxSpeed));
            float rate = sprayPerSecondAtMaxSpeed * speed01 * speed01 * (controller.IsCrashed ? 1.6f : 1f);
            sprayAccumulator += rate * dt;
            if (sprayAccumulator < 1f) return;

            Vector2 n = controller.GroundNormal;
            Vector2 t = new Vector2(n.y, -n.x);
            Vector2 contact = ContactPoint(n);
            Vector2 wind = WindController.Active != null ? WindController.Active.Wind : Vector2.zero;

            while (sprayAccumulator >= 1f)
            {
                sprayAccumulator -= 1f;
                emit.position = contact - t * Range(0.2f, 0.55f) + n * Range(0f, 0.05f);
                emit.velocity = -t * Range(0.8f, 2.6f) * (0.4f + speed01) + n * Range(0.8f, 3f) * speed01 + wind * 0.4f;
                emit.startSize = Range(0.04f, 0.11f);
                emit.startLifetime = Range(0.35f, 0.75f);
                emit.startColor = sprayColor;
                sand.Emit(emit, 1);
            }
        }

        private void OnLanded(LandingInfo info)
        {
            if (info.AirTime < 0.25f) return;
            Vector2 n = controller.GroundNormal;
            Vector2 t = new Vector2(n.y, -n.x);
            Vector2 contact = ContactPoint(n);
            int count = Mathf.Clamp(Mathf.RoundToInt(6f + info.AirTime * 16f), 6, 36);
            BurstDust(contact, t, n, count, 1f);

            if (info.Flips > 0)
            {
                int sparkleCount = Mathf.Min(maxSparkles, 14 * info.Flips + (info.Quality == LandingQuality.Perfect ? 10 : 0));
                Vector3 center = (Vector3)contact + (Vector3)(n * 0.6f);
                for (int i = 0; i < sparkleCount; i++)
                {
                    float a = Range(0f, Mathf.PI * 2f);
                    Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Abs(Mathf.Sin(a)) * 1.2f + 0.2f);
                    emit.position = center;
                    emit.velocity = dir * Range(1.4f, 3.6f) + controller.Velocity * 0.35f;
                    emit.startSize = Range(0.05f, 0.12f);
                    emit.startLifetime = Range(0.5f, 0.9f);
                    emit.startColor = i % 3 == 0 ? Color.white : sparkleColor;
                    sparkles.Emit(emit, 1);
                }
            }

            if (cameraFollow != null)
                cameraFollow.AddImpulse(landingShake * Mathf.Clamp(info.AirTime, 0.3f, 2f));
        }

        private void OnCrashed(CrashReason reason, LandingInfo info)
        {
            Vector2 n = controller.GroundNormal;
            Vector2 t = new Vector2(n.y, -n.x);
            BurstDust(ContactPoint(n), t, n, 40, 1.5f);
            if (cameraFollow != null) cameraFollow.AddImpulse(crashShake);
        }

        private void BurstDust(Vector2 contact, Vector2 t, Vector2 n, int count, float strength)
        {
            for (int i = 0; i < count; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                emit.position = contact + t * Range(-0.4f, 0.4f);
                emit.velocity = (t * side * Range(0.5f, 2.6f) + n * Range(0.3f, 1.6f)) * strength + controller.Velocity * 0.2f;
                emit.startSize = Range(0.22f, 0.5f) * strength;
                emit.startLifetime = Range(0.6f, 1.15f);
                emit.startColor = dustColor;
                sand.Emit(emit, 1);
            }
        }

        private Vector2 ContactPoint(Vector2 normal)
        {
            float r = circle != null ? circle.radius * Mathf.Abs(transform.lossyScale.y) : 0.3f;
            return (Vector2)transform.position - normal * r;
        }

        private float Range(float min, float max)
        {
            randomState ^= randomState << 13;
            randomState ^= randomState >> 17;
            randomState ^= randomState << 5;
            return min + (max - min) * ((randomState & 0xFFFFFF) / 16777216f);
        }
    }
}
