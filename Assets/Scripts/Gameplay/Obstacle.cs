using DuneDrift.Player;
using UnityEngine;

namespace DuneDrift.Gameplay
{
    public enum ObstacleKind { Rock, Cactus, Bramble }

    /// <summary>
    /// A hazard on the riding line. Its trigger is deliberately smaller than the sprite (forgiving hitbox) and
    /// only the rider's board collider counts (not the body pickup zone), so a clean jump always clears it.
    /// </summary>
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class Obstacle : MonoBehaviour
    {
        internal CourseDirector Owner;

        public ObstacleKind Kind { get; internal set; }
        /// <summary>World-space x range covered by the hitbox (used by fairness checks and tests).</summary>
        public float StartX { get; internal set; }
        public float EndX { get; internal set; }
        public float TopY { get; internal set; }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other.isTrigger) return;   // pickup zone or other triggers never cause crashes
            Rigidbody2D body = other.attachedRigidbody;
            PlayerController player = body != null ? body.GetComponent<PlayerController>() : null;
            if (player == null || !player.IsRunning || player.IsCrashed) return;
            player.Crash(CrashReason.HitObstacle);
            if (Owner != null) Owner.OnObstacleHit(this);
        }
    }
}
