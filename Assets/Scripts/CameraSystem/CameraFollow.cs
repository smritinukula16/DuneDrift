using UnityEngine;

namespace DuneDrift.CameraSystem
{
    /// <summary>
    /// Smooth, jitter-free side-scrolling follow for an orthographic camera.
    ///
    /// - Runs in LateUpdate, after the target's interpolated transform has been updated, so a
    ///   Rigidbody2D target set to Interpolate moves smoothly every rendered frame.
    /// - X and Y use separate SmoothDamp times: X follows tightly (speed reads clearly), Y is softer
    ///   so jumps and terrain bumps don't shake the view.
    /// - The target is framed at <see cref="viewportAnchor"/> (default: left of centre), and a hard
    ///   safe-area clamp guarantees the target never leaves the screen even during big jumps.
    /// - Offsets are computed from the live orthographic size and aspect, so framing is identical on
    ///   any resolution or device.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraFollow : MonoBehaviour
    {
        [SerializeField] private Transform target;

        [Tooltip("Where the target should sit on screen (0..1 viewport). x < 0.5 = left of centre.")]
        [SerializeField] private Vector2 viewportAnchor = new Vector2(0.33f, 0.45f);

        [SerializeField, Min(0f)] private float smoothTimeX = 0.06f;
        [SerializeField, Min(0f)] private float smoothTimeY = 0.22f;

        [Tooltip("The target is always kept inside this viewport rectangle.")]
        [SerializeField] private Vector2 safeAreaMin = new Vector2(0.1f, 0.22f);
        [SerializeField] private Vector2 safeAreaMax = new Vector2(0.85f, 0.74f);

        [Header("Dynamic Framing")]
        [Tooltip("Extra orthographic size at high speed (gentle zoom-out conveys speed and shows more ahead).")]
        [SerializeField, Min(0f)] private float speedZoom = 1.1f;
        [Tooltip("Target speed range (units/s) mapped to 0..full zoom.")]
        [SerializeField] private Vector2 zoomSpeedRange = new Vector2(10f, 22f);
        [SerializeField, Min(0.05f)] private float zoomSmoothTime = 1.2f;

        [Header("Impulse (landings / crashes)")]
        [Tooltip("Spring stiffness of the vertical impulse. Vertical only, so the camera never moves backwards.")]
        [SerializeField, Min(1f)] private float impulseStiffness = 140f;
        [SerializeField, Min(0f)] private float impulseDamping = 11f;
        [SerializeField, Min(0f)] private float maxImpulseOffset = 0.35f;

        private Camera cam;
        private Vector2 velocity;
        private float baseOrthoSize;
        private float zoomVelocity;
        private Vector3 lastTargetPosition;
        private float smoothedTargetSpeed;
        private float impulseOffset;
        private float impulseVelocity;
        // Smoothed position WITHOUT the impulse offset. The offset is display-only: feeding it back into the
        // next frame's smoothing would integrate every shake into a permanent drift.
        private Vector2 basePosition;

        public Transform Target
        {
            get => target;
            set { target = value; SnapToTarget(); }
        }

        private void Awake()
        {
            cam = GetComponent<Camera>();
            cam.orthographic = true;
            baseOrthoSize = cam.orthographicSize;
        }

        /// <summary>Kicks the camera down by <paramref name="strength"/> world units (springs back).</summary>
        public void AddImpulse(float strength)
        {
            if (!DuneDrift.Core.GameSettings.CameraShakeOn) return;
            impulseVelocity -= strength * impulseStiffness * 0.12f;
        }

        public float BaseOrthographicSize => baseOrthoSize;

        private void Start()
        {
            SnapToTarget();
        }

        /// <summary>Instantly frames the target (no smoothing). Call after teleporting it.</summary>
        public void SnapToTarget()
        {
            if (target == null || cam == null) return;
            Vector2 desired = DesiredPosition();
            transform.position = new Vector3(desired.x, desired.y, transform.position.z);
            basePosition = desired;
            velocity = Vector2.zero;
            impulseOffset = impulseVelocity = 0f;
            lastTargetPosition = target.position;
        }

        private void LateUpdate()
        {
            if (target == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            UpdateZoom(dt);
            Vector2 desired = DesiredPosition();
            Vector3 p = new Vector3(basePosition.x, basePosition.y, transform.position.z);
            float x = Mathf.SmoothDamp(p.x, desired.x, ref velocity.x, smoothTimeX, Mathf.Infinity, dt);
            float y = Mathf.SmoothDamp(p.y, desired.y, ref velocity.y, smoothTimeY, Mathf.Infinity, dt);

            // Hard guarantee: keep the target inside the safe area.
            Vector2 half = HalfExtents();
            Vector2 t = target.position;
            float minX = t.x - (safeAreaMax.x - 0.5f) * 2f * half.x;
            float maxX = t.x - (safeAreaMin.x - 0.5f) * 2f * half.x;
            float minY = t.y - (safeAreaMax.y - 0.5f) * 2f * half.y;
            float maxY = t.y - (safeAreaMin.y - 0.5f) * 2f * half.y;
            x = Mathf.Clamp(x, minX, maxX);
            y = Mathf.Clamp(y, minY, maxY);

            // Impulse: damped spring on a vertical-only offset (applied after the clamp, tiny by design).
            impulseVelocity += (-impulseStiffness * impulseOffset - impulseDamping * impulseVelocity) * dt;
            impulseOffset = Mathf.Clamp(impulseOffset + impulseVelocity * dt, -maxImpulseOffset, maxImpulseOffset);

            basePosition = new Vector2(x, y);
            transform.position = new Vector3(x, y + impulseOffset, p.z);
        }

        private void UpdateZoom(float dt)
        {
            Vector3 tp = target.position;
            float instant = (tp - lastTargetPosition).magnitude / dt;
            lastTargetPosition = tp;
            smoothedTargetSpeed = Mathf.Lerp(smoothedTargetSpeed, Mathf.Min(instant, 60f), 1f - Mathf.Exp(-3f * dt));
            float speed01 = Mathf.InverseLerp(zoomSpeedRange.x, zoomSpeedRange.y, smoothedTargetSpeed);
            float targetSize = baseOrthoSize + speedZoom * speed01 * speed01 * (3f - 2f * speed01);
            cam.orthographicSize = Mathf.SmoothDamp(cam.orthographicSize, targetSize, ref zoomVelocity, zoomSmoothTime, Mathf.Infinity, dt);
        }

        private Vector2 DesiredPosition()
        {
            Vector2 half = HalfExtents();
            Vector2 t = target.position;
            return new Vector2(
                t.x + (0.5f - viewportAnchor.x) * 2f * half.x,
                t.y + (0.5f - viewportAnchor.y) * 2f * half.y);
        }

        private Vector2 HalfExtents()
        {
            float h = cam.orthographicSize;
            return new Vector2(h * cam.aspect, h);
        }
    }
}
