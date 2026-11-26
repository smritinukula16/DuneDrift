using UnityEngine;

namespace DuneDrift.Player
{
    /// <summary>Result of a ground probe.</summary>
    public struct GroundInfo
    {
        /// <summary>The board is touching (or within tolerance of) walkable ground.</summary>
        public bool IsGrounded;
        /// <summary>Something walkable was found within the probe distance (grounded or not).</summary>
        public bool HasGroundBelow;
        public Vector2 Point;
        public Vector2 Normal;
        /// <summary>Gap between the bottom of the collider and the ground.</summary>
        public float Distance;
    }

    /// <summary>
    /// Detects the ground beneath the player's circular collider by casting a slightly smaller
    /// circle downward against the ground layer. A circle cast (rather than a raycast) gives a
    /// stable normal on curved terrain and never slips between edge segments.
    /// </summary>
    [RequireComponent(typeof(CircleCollider2D))]
    public sealed class GroundSensor : MonoBehaviour
    {
        [Tooltip("Layers considered walkable ground.")]
        [SerializeField] private LayerMask groundMask = 1 << 6;

        [Tooltip("How far below the collider to look for ground (also used to anticipate landings).")]
        [SerializeField, Min(0.05f)] private float probeDistance = 1.5f;

        [Tooltip("Gap (world units) still counted as touching the ground.")]
        [SerializeField, Min(0f)] private float groundedTolerance = 0.06f;

        [Tooltip("Surfaces whose normal.y is below this are walls, not ground (0.4 ≈ 66° slope).")]
        [SerializeField, Range(0f, 1f)] private float minGroundNormalY = 0.4f;

        private CircleCollider2D circle;

        public LayerMask GroundMask => groundMask;

        private void Awake()
        {
            circle = GetComponent<CircleCollider2D>();
        }

        /// <summary>
        /// Long downward ray used while airborne to see the ground the rider will land on.
        /// Returns false if nothing walkable is within <paramref name="maxDistance"/>.
        /// </summary>
        public bool ProbeLandingSurface(Vector2 bodyPosition, float maxDistance, out Vector2 normal, out float distance)
        {
            RaycastHit2D hit = Physics2D.Raycast(bodyPosition, Vector2.down, maxDistance, groundMask);
            normal = hit ? hit.normal : Vector2.up;
            distance = hit ? hit.distance : float.MaxValue;
            return hit && hit.normal.y >= minGroundNormalY;
        }

        /// <summary>Probes for ground from the collider's current physics position.</summary>
        public GroundInfo Probe(Vector2 bodyPosition)
        {
            if (circle == null) circle = GetComponent<CircleCollider2D>();

            float scale = Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y));
            float radius = circle.radius * scale;
            float castRadius = radius * 0.9f;       // inset so the cast never starts overlapping the slope
            float inset = radius - castRadius;      // the cast circle's bottom sits this far above the collider's
            Vector2 origin = bodyPosition + (Vector2)(transform.rotation * (circle.offset * scale));

            RaycastHit2D hit = Physics2D.CircleCast(origin, castRadius, Vector2.down, probeDistance + inset, groundMask);

            var info = new GroundInfo { Normal = Vector2.up };
            if (!hit || hit.normal.y < minGroundNormalY) return info;

            info.HasGroundBelow = true;
            info.Point = hit.point;
            info.Normal = hit.normal;
            info.Distance = Mathf.Max(0f, hit.distance - inset);
            info.IsGrounded = info.Distance <= groundedTolerance;
            return info;
        }
    }
}
