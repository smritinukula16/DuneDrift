using DuneDrift.Player;
using UnityEngine;

namespace DuneDrift.Gameplay
{
    /// <summary>
    /// A collectible coin. The root (with its trigger) never moves after spawning, because moving static
    /// colliders is expensive; only the visual child bobs and spins. Animation is driven centrally by
    /// <see cref="CourseDirector"/> (no per-coin Update). Each coin reports collection exactly once.
    /// </summary>
    [RequireComponent(typeof(CircleCollider2D))]
    public sealed class Coin : MonoBehaviour
    {
        private const float CollectDuration = 0.35f;

        internal CourseDirector Owner;
        private CircleCollider2D trigger;
        private Transform visual;
        private SpriteRenderer coinRenderer;
        private SpriteRenderer glowRenderer;
        private float phase;
        private float collectTime;
        private Color glowBase;

        public bool Collected { get; private set; }

        internal void Init(CourseDirector owner, Transform visualChild, SpriteRenderer coin, SpriteRenderer glow)
        {
            Owner = owner;
            trigger = GetComponent<CircleCollider2D>();
            visual = visualChild;
            coinRenderer = coin;
            glowRenderer = glow;
            glowBase = glow != null ? glow.color : Color.clear;
        }

        internal void Spawn(Vector3 position, float animPhase)
        {
            transform.SetPositionAndRotation(position, Quaternion.identity);
            phase = animPhase;
            Collected = false;
            trigger.enabled = true;
            visual.localPosition = Vector3.zero;
            visual.localScale = Vector3.one;
            coinRenderer.color = Color.white;
            if (glowRenderer != null) glowRenderer.color = glowBase;
            gameObject.SetActive(true);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (Collected || Owner == null) return;
            Rigidbody2D body = other.attachedRigidbody;
            if (body == null || body.GetComponent<PlayerController>() == null) return;
            Collected = true;               // guard first: multiple player colliders may overlap in one step
            trigger.enabled = false;
            collectTime = 0f;
            Owner.OnCoinCollected(this);
        }

        /// <summary>Advances idle/collect animation. Returns false when the collect animation has finished.</summary>
        internal bool Animate(float dt, float time)
        {
            if (!Collected)
            {
                float spin = Mathf.Cos(time * 2.6f + phase);
                visual.localScale = new Vector3(0.78f + 0.22f * Mathf.Abs(spin), 1f, 1f);
                visual.localPosition = new Vector3(0f, Mathf.Sin(time * 2.1f + phase) * 0.07f, 0f);
                return true;
            }

            collectTime += dt;
            float t = Mathf.Clamp01(collectTime / CollectDuration);
            float ease = 1f - (1f - t) * (1f - t);
            visual.localPosition = new Vector3(0f, ease * 0.8f, 0f);
            visual.localScale = Vector3.one * (1f + 0.6f * ease);
            coinRenderer.color = new Color(1f, 1f, 1f, 1f - t);
            if (glowRenderer != null) glowRenderer.color = new Color(glowBase.r, glowBase.g, glowBase.b, glowBase.a * (1f - t));
            return t < 1f;
        }
    }
}
