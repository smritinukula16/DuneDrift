using System;
using DuneDrift.Visuals;
using UnityEngine;

namespace DuneDrift.Player
{
    /// <summary>
    /// Animation layer for the rider. Purely cosmetic: it reads <see cref="PlayerController"/> state and never
    /// feeds back into physics.
    ///
    /// - Rotates the whole visual (board + rider) to the interpolated board angle (slope tilt and flips).
    /// - Pose sprites: Ride / Jump / Tuck (flip) / Land / Crash, picked from gameplay state each frame.
    /// - Squash and stretch on top of the pose: stretch on take-off, squash on landing, slight crouch at speed.
    /// - A cloth cape pinned at the shoulder lifts with speed and flutters with the wind.
    /// - Sloppy landings wobble the rider; crashes swap to the fallen pose (or topple the rider if no pose
    ///   sprite is assigned).
    /// Sits on the "Visual" child whose pivot is the board/ground contact point.
    /// </summary>
    public sealed class PlayerVisuals : MonoBehaviour
    {
        public enum PoseId { Ride, Jump, Tuck, Land, Crash }

        [Serializable]
        public struct Pose
        {
            public Sprite sprite;
            [Tooltip("Cape attachment point in the rider's local space (sprite units, pivot = feet).")]
            public Vector2 capeAnchor;
            public bool hideCape;
        }

        [SerializeField] private PlayerController controller;
        [SerializeField] private Transform rider;
        [SerializeField] private Transform board;

        [Header("Poses (optional; without sprites the rider keeps its current sprite)")]
        [SerializeField] private Pose ride;
        [SerializeField] private Pose jump;
        [SerializeField] private Pose tuck;
        [SerializeField] private Pose land;
        [SerializeField] private Pose crash;
        [Tooltip("How long the landing crouch is held after touchdown.")]
        [SerializeField, Min(0f)] private float landPoseDuration = 0.22f;

        [Header("Cape")]
        [SerializeField] private Transform cape;
        [Tooltip("Cape angle when still (degrees; positive = hanging down).")]
        [SerializeField] private float capeRestAngle = 40f;
        [Tooltip("Cape angle at full speed (streaming behind).")]
        [SerializeField] private float capeSpeedAngle = -4f;
        [SerializeField, Min(0f)] private float capeFlutterDegrees = 7f;
        [SerializeField, Min(0f)] private float capeFlutterFrequency = 9f;

        [Header("Squash & Stretch")]
        [SerializeField] private Vector2 jumpStretch = new Vector2(0.85f, 1.2f);
        [SerializeField] private Vector2 landSquash = new Vector2(1.2f, 0.75f);
        [SerializeField] private Vector2 flipTuck = new Vector2(1.08f, 0.78f);
        [SerializeField, Range(0.8f, 1f)] private float speedCrouch = 0.94f;
        [SerializeField, Min(0.01f)] private float scaleSmoothTime = 0.09f;

        [Header("Reactions")]
        [SerializeField] private float sloppyWobbleDegrees = 16f;
        [SerializeField] private float crashRiderAngle = 95f;
        [SerializeField] private Vector2 crashRiderOffset = new Vector2(-0.35f, -0.12f);

        private SpriteRenderer riderRenderer;
        private Vector3 riderBaseScale = Vector3.one;
        private Vector3 riderBasePosition;
        private Vector2 scale = Vector2.one;
        private Vector2 scaleVelocity;
        private float wobbleTime = 10f;
        private float crashBlend;
        private float crashAngle;
        private float landTimer = 10f;
        private float capeAngle;
        private float capeVelocity;

        public PoseId CurrentPose { get; private set; } = PoseId.Ride;

        private void Awake()
        {
            if (controller == null) controller = GetComponentInParent<PlayerController>();
            if (rider == null) rider = transform.Find("Rider");
            if (board == null) board = transform.Find("Sandboard");
            if (rider != null)
            {
                riderRenderer = rider.GetComponent<SpriteRenderer>();
                riderBaseScale = rider.localScale;
                riderBasePosition = rider.localPosition;
                if (cape == null) cape = rider.Find("Cape");
            }
            capeAngle = capeRestAngle;
        }

        private void OnEnable()
        {
            if (controller == null) return;
            controller.Jumped += OnJumped;
            controller.Landed += OnLanded;
            controller.Crashed += OnCrashed;
        }

        private void OnDisable()
        {
            if (controller == null) return;
            controller.Jumped -= OnJumped;
            controller.Landed -= OnLanded;
            controller.Crashed -= OnCrashed;
        }

        private void OnJumped() => scale = jumpStretch;

        private void OnLanded(LandingInfo info)
        {
            float strength = Mathf.Clamp01(info.AirTime / 1.2f);
            scale = Vector2.Lerp(Vector2.one, landSquash, 0.4f + 0.6f * strength);
            landTimer = 0f;
            if (info.Quality == LandingQuality.Sloppy) wobbleTime = 0f;
        }

        private void OnCrashed(CrashReason reason, LandingInfo info)
        {
            crashBlend = 0f;
            crashAngle = controller.BoardAngle;
        }

        private void LateUpdate()
        {
            if (controller == null) return;
            float dt = Time.deltaTime;
            landTimer += dt;

            // Whole visual: board angle (tilt with terrain, flips). After a crash, ease towards the slope.
            float angle = controller.GetInterpolatedBoardAngle();
            if (controller.IsCrashed)
            {
                crashAngle = Mathf.MoveTowardsAngle(crashAngle, controller.IsGrounded ? controller.SlopeAngle : crashAngle, 360f * dt);
                angle = crashAngle;
            }
            transform.localRotation = Quaternion.Euler(0f, 0f, angle);

            if (rider == null) return;

            PoseId poseId = ChoosePose();
            ref readonly Pose pose = ref GetPose(poseId);
            bool hasPose = pose.sprite != null && riderRenderer != null;
            if (hasPose && riderRenderer.sprite != pose.sprite) riderRenderer.sprite = pose.sprite;
            CurrentPose = poseId;

            // Squash & stretch towards a pose-dependent target. Dedicated pose sprites already show the tuck
            // and crouch, so the extra scaling is gentler when they exist.
            Vector2 target = Vector2.one;
            if (controller.IsFlipping && !hasPose) target = flipTuck;
            else if (controller.IsGrounded && controller.Speed > controller.TargetSpeed) target = new Vector2(1f, speedCrouch);
            scale = Vector2.SmoothDamp(scale, target, ref scaleVelocity, scaleSmoothTime, Mathf.Infinity, dt);

            wobbleTime += dt;
            float wobble = wobbleTime < 0.6f ? Mathf.Sin(wobbleTime * 30f) * sloppyWobbleDegrees * (1f - wobbleTime / 0.6f) : 0f;

            // Crash: without a crash pose sprite, topple the standing sprite instead.
            bool crashed = controller.IsCrashed;
            crashBlend = crashed ? Mathf.MoveTowards(crashBlend, 1f, dt * 4f) : 0f;
            float eased = crashBlend * crashBlend * (3f - 2f * crashBlend);
            float toppleAngle = crashed && !hasPose ? crashRiderAngle * eased : 0f;
            Vector2 offset = crashed && !hasPose ? crashRiderOffset * eased : Vector2.zero;

            rider.localScale = new Vector3(riderBaseScale.x * scale.x, riderBaseScale.y * scale.y, riderBaseScale.z);
            rider.localRotation = Quaternion.Euler(0f, 0f, wobble + toppleAngle);
            rider.localPosition = riderBasePosition + (Vector3)offset;

            UpdateCape(pose, hasPose, dt);
        }

        private PoseId ChoosePose()
        {
            if (controller.IsCrashed) return PoseId.Crash;
            if (controller.IsGrounded || !controller.IsRunning)
                return landTimer < landPoseDuration ? PoseId.Land : PoseId.Ride;
            if (controller.IsFlipping || Mathf.Abs(controller.BoardAngularVelocity) > 150f) return PoseId.Tuck;
            return controller.AirTime > 0.08f ? PoseId.Jump : PoseId.Ride;
        }

        private ref readonly Pose GetPose(PoseId id)
        {
            switch (id)
            {
                case PoseId.Jump: return ref jump;
                case PoseId.Tuck: return ref tuck;
                case PoseId.Land: return ref land;
                case PoseId.Crash: return ref crash;
                default: return ref ride;
            }
        }

        private void UpdateCape(in Pose pose, bool hasPose, float dt)
        {
            if (cape == null) return;
            bool show = !(hasPose && pose.hideCape);
            if (cape.gameObject.activeSelf != show) cape.gameObject.SetActive(show);
            if (!show) return;

            // The anchor is a point on the pose sprite (rider-local units), so it inherits squash & stretch.
            if (hasPose) cape.localPosition = new Vector3(pose.capeAnchor.x, pose.capeAnchor.y, cape.localPosition.z);

            float speed01 = Mathf.Clamp01(controller.Speed / Mathf.Max(1f, controller.MaxSpeed));
            float gust = WindController.Active != null ? WindController.Active.Gust : 0f;
            float target = Mathf.Lerp(capeRestAngle, capeSpeedAngle, Mathf.Sqrt(speed01));
            if (!controller.IsGrounded && controller.IsRunning) target -= 10f;   // streams up a little in the air
            float flutter = Mathf.Sin(Time.time * capeFlutterFrequency * (0.8f + 0.6f * speed01)) * capeFlutterDegrees * (0.4f + 0.6f * speed01 + gust);
            capeAngle = Mathf.SmoothDampAngle(capeAngle, target, ref capeVelocity, 0.12f, Mathf.Infinity, dt);
            cape.localRotation = Quaternion.Euler(0f, 0f, capeAngle + flutter);
        }
    }
}
