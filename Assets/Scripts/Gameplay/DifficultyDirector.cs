using DuneDrift.Core;
using DuneDrift.Player;
using UnityEngine;

namespace DuneDrift.Gameplay
{
    /// <summary>
    /// Difficulty as a smooth function of distance from the start (deterministic, so content planned ahead
    /// of the player and the player's speed always agree). Drives forward speed directly and is queried by
    /// <see cref="CourseDirector"/> for obstacle density and combinations.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public sealed class DifficultyDirector : MonoBehaviour
    {
        [SerializeField] private GameManager gameManager;
        [SerializeField] private PlayerController player;

        [Tooltip("Difficulty is 0 before this distance (m) and ramps smoothly to 1 at rampEnd.")]
        [SerializeField, Min(0f)] private float rampStart = 120f;
        [SerializeField, Min(1f)] private float rampEnd = 1300f;
        [Tooltip("Cruising speed at difficulty 0 → 1.")]
        [SerializeField] private Vector2 targetSpeedRange = new Vector2(11f, 15.5f);
        [Tooltip("Speed cap at difficulty 0 → 1.")]
        [SerializeField] private Vector2 maxSpeedRange = new Vector2(20f, 24f);

        public float Current { get; private set; }

        public float DifficultyAt(float distance)
        {
            float t = Mathf.InverseLerp(rampStart, rampEnd, distance);
            return t * t * (3f - 2f * t);
        }

        public float TargetSpeedAt(float distance) => Mathf.Lerp(targetSpeedRange.x, targetSpeedRange.y, DifficultyAt(distance));
        public float MaxSpeedAt(float distance) => Mathf.Lerp(maxSpeedRange.x, maxSpeedRange.y, DifficultyAt(distance));

        private void Update()
        {
            if (gameManager == null || player == null || gameManager.State != GameState.Playing) return;
            float d = gameManager.Distance;
            Current = DifficultyAt(d);
            player.MaxSpeed = MaxSpeedAt(d);
            player.TargetSpeed = TargetSpeedAt(d);
        }
    }
}
