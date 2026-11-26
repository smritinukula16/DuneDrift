using System;
using UnityEngine;

namespace DuneDrift.Player
{
    /// <summary>
    /// Physics-driven sandboarder.
    ///
    /// Movement model
    /// - A dynamic Rigidbody2D with a frictionless CircleCollider2D (the "board contact") and frozen rotation.
    /// - While grounded the velocity is re-expressed along the slope tangent each physics step. Gravity's
    ///   along-slope component is kept, so the rider really speeds up downhill and slows down uphill (momentum).
    ///   A gentle "push" only acts below <see cref="targetSpeed"/>, and a mild drag acts above it; neither
    ///   overrides the terrain.
    /// - Jumping is allowed only from the ground (with coyote time and input buffering). There are no air jumps.
    ///   Jumping off a rising ramp adds the ramp's upward speed.
    /// - The board's angle is gameplay state (<see cref="BoardOrientation"/>): it follows the slope on the
    ///   ground and, in the air, rotates while the flip input is held (backflips).
    /// - Touchdowns are judged by <see cref="LandingEvaluator"/>. Bad landings crash the rider, who then
    ///   slides to a stop.
    /// - The rigidbody never rotates; only visuals do (see <see cref="PlayerVisuals"/>). This keeps physics stable.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(GroundSensor))]
    public sealed class PlayerController : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Child transform holding the rider + board sprites. Driven by PlayerVisuals if present.")]
        [SerializeField] private Transform visualRoot;
        [Tooltip("Optional. When set, keyboard/mouse/touch/gamepad input drives this controller.")]
        [SerializeField] private PlayerInputHandler input;

        [Header("Forward Movement")]
        [Tooltip("Speed along the slope given the moment the run starts.")]
        [SerializeField, Min(0f)] private float startSpeed = 7f;
        [Tooltip("Cruising speed. Below it the rider pushes to accelerate; above it a mild drag applies.")]
        [SerializeField, Min(0.1f)] private float targetSpeed = 11f;
        [Tooltip("Hard cap on speed along the slope.")]
        [SerializeField, Min(0.1f)] private float maxSpeed = 20f;
        [Tooltip("Push acceleration when slower than the target speed (units/s²). Keep below gravity on steep uphills so slopes matter.")]
        [SerializeField, Min(0f)] private float groundAcceleration = 5f;
        [Tooltip("Deceleration towards the target speed when faster than it (units/s²).")]
        [SerializeField, Min(0f)] private float overspeedDrag = 1.5f;
        [Tooltip("The rider never slows below this along the slope, so it can always crest the next dune.")]
        [SerializeField, Min(0f)] private float minGroundSpeed = 4f;
        [Tooltip("Minimum horizontal speed while airborne.")]
        [SerializeField, Min(0f)] private float minAirHorizontalSpeed = 4f;
        [Tooltip("Small speed into the slope that keeps the board hugging gentle curves (0 = none).")]
        [SerializeField, Min(0f)] private float groundStickSpeed = 0.75f;

        [Header("Jump")]
        [Tooltip("Upward velocity applied by a jump (jump strength).")]
        [SerializeField, Min(0f)] private float jumpVelocity = 11f;
        [Tooltip("Upper limit on vertical take-off speed when jumping off a rising ramp.")]
        [SerializeField, Min(0f)] private float maxJumpVerticalSpeed = 17f;
        [Tooltip("Grace period after leaving the ground during which a jump is still allowed.")]
        [SerializeField, Min(0f)] private float coyoteTime = 0.1f;
        [Tooltip("A jump pressed this long before touching down still fires on landing.")]
        [SerializeField, Min(0f)] private float jumpBufferTime = 0.12f;
        [Tooltip("Off by default: holding the button is used for backflips. When on, releasing early shortens the jump.")]
        [SerializeField] private bool variableJumpHeight = false;
        [Tooltip("With variable jump height, releasing while rising multiplies upward velocity by this.")]
        [SerializeField, Range(0.1f, 1f)] private float jumpCutMultiplier = 0.55f;
        [Tooltip("Ground contact is ignored this long after a jump so the take-off is not cancelled.")]
        [SerializeField, Min(0f)] private float postJumpGroundIgnore = 0.12f;

        [Header("Gravity")]
        [Tooltip("Extra gravity while falling, for a snappier arc.")]
        [SerializeField, Min(1f)] private float fallGravityMultiplier = 1.4f;
        [SerializeField, Min(1f)] private float maxFallSpeed = 30f;

        [Header("Flips & Landing")]
        [SerializeField] private BoardOrientation.Settings rotation = new BoardOrientation.Settings();
        [SerializeField] private LandingEvaluator.Settings landing = new LandingEvaluator.Settings();
        [Tooltip("Airborne periods shorter than this (bumps, ripples) are not judged as landings.")]
        [SerializeField, Min(0f)] private float minJudgedAirTime = 0.12f;

        [Header("Crash")]
        [Tooltip("Deceleration while sliding after a crash (units/s²).")]
        [SerializeField, Min(0f)] private float crashFriction = 9f;

        // ------------------------------------------------------------------ events

        /// <summary>Raised on the physics step a jump is performed.</summary>
        public event Action Jumped;
        /// <summary>Raised on every judged touchdown that was survived.</summary>
        public event Action<LandingInfo> Landed;
        /// <summary>Raised once when the rider wipes out.</summary>
        public event Action<CrashReason, LandingInfo> Crashed;

        // ------------------------------------------------------------------ state

        public bool IsRunning { get; private set; }
        public bool IsGrounded { get; private set; }
        public bool IsCrashed { get; private set; }
        public Vector2 GroundNormal { get; private set; } = Vector2.up;
        public Vector2 Velocity => body != null ? body.linearVelocity : Vector2.zero;
        public float Speed => Velocity.magnitude;
        public float AirTime { get; private set; }
        public int JumpCount { get; private set; }

        /// <summary>Board angle in degrees (0 = level, positive = nose up / backflip direction).</summary>
        public float BoardAngle => orientation.Angle;
        public float PreviousBoardAngle => orientation.PreviousAngle;
        public float BoardAngularVelocity => orientation.AngularVelocity;
        /// <summary>Rotation accumulated during the current airtime (degrees).</summary>
        public float AirRotation => orientation.AirRotation;
        public bool IsFlipping => orientation.IsFlipping;
        /// <summary>Full rotations completed so far in the current airtime.</summary>
        public int CurrentFlips => Mathf.FloorToInt(Mathf.Max(0f, orientation.AirRotation) / 360f);
        /// <summary>Angle of the ground under the rider (degrees), or 0 when airborne.</summary>
        public float SlopeAngle => SlopeAngleOf(GroundNormal);
        public LandingInfo LastLanding { get; private set; }
        public bool HasLanded { get; private set; }
        public GroundInfo LastGroundProbe { get; private set; }
        public LandingEvaluator.Settings LandingSettings => landing;

        /// <summary>When false, device input is ignored (paused, menus). Script calls still work.</summary>
        public bool AcceptsInput { get; set; } = true;

        /// <summary>Adjustable at runtime (e.g. difficulty ramps).</summary>
        public float TargetSpeed { get => targetSpeed; set => targetSpeed = Mathf.Clamp(value, 0.1f, maxSpeed); }
        public float MaxSpeed { get => maxSpeed; set => maxSpeed = Mathf.Max(0.1f, value); }
        public float JumpVelocity { get => jumpVelocity; set => jumpVelocity = Mathf.Max(0f, value); }

        private Rigidbody2D body;
        private GroundSensor sensor;
        private BoardOrientation orientation;
        private bool hasVisualsComponent;

        private float coyoteTimer;
        private float jumpBufferTimer;
        private float groundIgnoreTimer;
        private bool jumpCutPending;
        private bool canCutJump;
        private int suppressedInputFrame = -1;
        private bool holdNeedsRelease;
        private bool scriptedFlipHeld;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            sensor = GetComponent<GroundSensor>();
            if (input == null) input = GetComponent<PlayerInputHandler>();
            orientation = new BoardOrientation(rotation);
            hasVisualsComponent = GetComponentInChildren<PlayerVisuals>() != null;

            body.freezeRotation = true;
            // Frozen on the slope until the run starts.
            body.constraints = RigidbodyConstraints2D.FreezeAll;
        }

        private void OnEnable()
        {
            if (input == null) return;
            input.JumpPressed += HandleJumpPressed;
            input.JumpReleased += HandleJumpReleased;
        }

        private void OnDisable()
        {
            if (input == null) return;
            input.JumpPressed -= HandleJumpPressed;
            input.JumpReleased -= HandleJumpReleased;
        }

        private void Start()
        {
            SnapToGround();
        }

        // ------------------------------------------------------------------ public API

        /// <summary>Unfreezes the body and launches it down the slope.</summary>
        public void BeginRun()
        {
            if (IsRunning) return;
            IsRunning = true;
            IsCrashed = false;
            SuppressInputThisFrame();
            body.constraints = RigidbodyConstraints2D.FreezeRotation;

            GroundInfo ground = sensor.Probe(body.position);
            IsGrounded = ground.IsGrounded;     // avoids a spurious "Landed" on the first step
            GroundNormal = ground.HasGroundBelow ? ground.Normal : Vector2.up;
            AirTime = 0f;
            body.linearVelocity = SlopeTangent(GroundNormal) * startSpeed;
        }

        /// <summary>Freezes the rider in place (used on game over).</summary>
        public void StopRun()
        {
            IsRunning = false;
            body.linearVelocity = Vector2.zero;
            body.constraints = RigidbodyConstraints2D.FreezeAll;
        }

        /// <summary>Requests a jump. It fires on the next physics step if allowed, or is buffered briefly.</summary>
        public void RequestJump()
        {
            if (!IsRunning || IsCrashed) return;
            jumpBufferTimer = jumpBufferTime;
        }

        /// <summary>Signals the jump control was released (shortens a rising jump if enabled).</summary>
        public void ReleaseJump()
        {
            if (variableJumpHeight && canCutJump) jumpCutPending = true;
        }

        /// <summary>
        /// Scripted flip input (tests, tutorials, replays). Combined with device input via OR.
        /// </summary>
        public void SetFlipHeld(bool held) => scriptedFlipHeld = held;

        /// <summary>
        /// The press currently being processed was consumed by something else (start / resume / restart)
        /// and must not make the rider jump; holding it must not flip until it is released.
        /// </summary>
        public void SuppressInputThisFrame()
        {
            suppressedInputFrame = Time.frameCount;
            holdNeedsRelease = input != null && input.JumpHeld;
        }

        /// <summary>Forces a crash (world fall-out, obstacles, bad landings).</summary>
        public void Crash(CrashReason reason)
        {
            if (!IsRunning || IsCrashed) return;
            IsCrashed = true;
            jumpBufferTimer = 0f;
            if (reason == CrashReason.HitObstacle)
            {
                // Lose most speed and pop up slightly, so the impact reads clearly.
                Vector2 v = body.linearVelocity;
                body.linearVelocity = new Vector2(v.x * 0.35f, Mathf.Max(v.y, 0f) + 3f);
            }
            Crashed?.Invoke(reason, LastLanding);
        }

        // ------------------------------------------------------------------ input

        private bool FlipHeld => scriptedFlipHeld || (AcceptsInput && input != null && input.JumpHeld && !holdNeedsRelease);

        private void HandleJumpPressed()
        {
            if (!AcceptsInput || Time.frameCount == suppressedInputFrame) return;
            RequestJump();
        }

        private void HandleJumpReleased()
        {
            holdNeedsRelease = false;
            ReleaseJump();
        }

        // ------------------------------------------------------------------ simulation

        private void FixedUpdate()
        {
            if (!IsRunning) return;

            float dt = Time.fixedDeltaTime;
            Vector2 v = body.linearVelocity;

            jumpBufferTimer -= dt;
            groundIgnoreTimer -= dt;

            bool wasGrounded = IsGrounded;
            GroundInfo ground = sensor.Probe(body.position);
            LastGroundProbe = ground;
            IsGrounded = ground.IsGrounded && groundIgnoreTimer <= 0f;
            GroundNormal = IsGrounded ? ground.Normal : Vector2.up;

            if (IsCrashed)
            {
                ApplyCrashSlide(ref v, dt);
                body.linearVelocity = v;
                return;
            }

            if (IsGrounded)
            {
                if (!wasGrounded && !Land(ref v))
                {
                    body.linearVelocity = v;   // crashed on touchdown
                    return;
                }
                coyoteTimer = coyoteTime;
                canCutJump = false;
                jumpCutPending = false;
                AirTime = 0f;
                ApplyGroundMovement(ref v, dt);
                orientation.StepGrounded(SlopeAngle, dt);
            }
            else
            {
                if (wasGrounded) orientation.BeginAir();
                coyoteTimer -= dt;
                AirTime += dt;
                ApplyAirMovement(ref v, dt);
                float flightAngle = Mathf.Atan2(v.y, Mathf.Max(v.x, 0.01f)) * Mathf.Rad2Deg;
                // Look at the ground we are about to land on (only while descending and close enough).
                float? landingAngle = null;
                if (v.y < 0f && sensor.ProbeLandingSurface(body.position + new Vector2(v.x * 0.12f, 0f), 6f, out Vector2 landNormal, out _))
                    landingAngle = SlopeAngleOf(landNormal);
                orientation.StepAir(flightAngle, FlipHeld, AirTime, dt, landingAngle);
            }

            TryJump(ref v);
            body.linearVelocity = v;
        }

        private void ApplyGroundMovement(ref Vector2 v, float dt)
        {
            Vector2 tangent = SlopeTangent(GroundNormal);
            // Velocity from the previous step already contains gravity's along-slope pull (momentum).
            float along = Vector2.Dot(v, tangent);

            if (along < targetSpeed) along = Mathf.MoveTowards(along, targetSpeed, groundAcceleration * dt);
            else along = Mathf.MoveTowards(along, targetSpeed, overspeedDrag * dt);
            along = Mathf.Clamp(along, minGroundSpeed, maxSpeed);

            // Pure tangential motion plus a small push into the surface: removes bounce and keeps contact.
            v = tangent * along - GroundNormal * groundStickSpeed;
        }

        private void ApplyAirMovement(ref Vector2 v, float dt)
        {
            if (jumpCutPending)
            {
                if (v.y > 0f) v.y *= jumpCutMultiplier;
                jumpCutPending = false;
                canCutJump = false;
            }

            if (v.y < 0f)
            {
                float extraGravity = Physics2D.gravity.y * body.gravityScale * (fallGravityMultiplier - 1f);
                v.y += extraGravity * dt;
            }

            v.y = Mathf.Max(v.y, -maxFallSpeed);
            v.x = Mathf.Max(v.x, minAirHorizontalSpeed);
        }

        private void ApplyCrashSlide(ref Vector2 v, float dt)
        {
            if (!IsGrounded) return;   // tumble through the air under normal gravity
            Vector2 tangent = SlopeTangent(GroundNormal);
            float along = Mathf.MoveTowards(Vector2.Dot(v, tangent), 0f, crashFriction * dt);
            v = tangent * Mathf.Max(0f, along) - GroundNormal * groundStickSpeed;
        }

        /// <summary>Judges the touchdown. Returns false if the rider crashed.</summary>
        private bool Land(ref Vector2 v)
        {
            Vector2 tangent = SlopeTangent(GroundNormal);
            float air = AirTime;

            if (air >= minJudgedAirTime)
            {
                LandingInfo info = LandingEvaluator.Evaluate(orientation.Angle, orientation.AngularVelocity,
                                                             SlopeAngle, orientation.AirRotation, air, landing);
                LastLanding = info;
                HasLanded = true;

                if (!info.Survived)
                {
                    // Keep momentum along the slope for the crash slide.
                    v = tangent * Mathf.Max(0f, Vector2.Dot(v, tangent));
                    Crash(CrashReason.BadLanding);
                    return false;
                }

                float along = Mathf.Max(Vector2.Dot(v, tangent), minGroundSpeed);
                if (info.Quality == LandingQuality.Sloppy) along = Mathf.Max(minGroundSpeed, along * (1f - landing.sloppySpeedLoss));
                v = tangent * along;
                Landed?.Invoke(info);
                return true;
            }

            // Micro-hop: keep the momentum component that lies along the slope; discard the impact.
            v = tangent * Mathf.Max(Vector2.Dot(v, tangent), minGroundSpeed);
            return true;
        }

        private void TryJump(ref Vector2 v)
        {
            if (jumpBufferTimer <= 0f || coyoteTimer <= 0f) return;

            // Ramps add to the jump; downhill motion doesn't subtract from it.
            v.y = Mathf.Min(Mathf.Max(v.y, 0f) + jumpVelocity, Mathf.Max(jumpVelocity, maxJumpVerticalSpeed));
            v.x = Mathf.Max(v.x, minAirHorizontalSpeed);

            jumpBufferTimer = 0f;
            coyoteTimer = 0f;                         // consumed: no second jump until grounded again
            groundIgnoreTimer = postJumpGroundIgnore;
            if (IsGrounded) orientation.BeginAir();
            IsGrounded = false;
            GroundNormal = Vector2.up;
            canCutJump = true;
            jumpCutPending = false;
            JumpCount++;
            Jumped?.Invoke();
        }

        // ------------------------------------------------------------------ visuals fallback

        private void Update()
        {
            // PlayerVisuals normally renders the board angle; this keeps the prefab usable without it.
            if (hasVisualsComponent || visualRoot == null) return;
            visualRoot.localRotation = Quaternion.Euler(0f, 0f, GetInterpolatedBoardAngle());
        }

        /// <summary>Board angle interpolated between physics steps for smooth rendering.</summary>
        public float GetInterpolatedBoardAngle()
        {
            if (!IsRunning) return orientation.Angle;
            float alpha = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            return Mathf.LerpAngle(orientation.PreviousAngle, orientation.Angle, alpha);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Direction of travel along a surface with the given normal (always heading right).</summary>
        private static Vector2 SlopeTangent(Vector2 normal)
        {
            Vector2 t = new Vector2(normal.y, -normal.x);
            return t.x < 0f ? -t : t;
        }

        private static float SlopeAngleOf(Vector2 normal)
        {
            Vector2 t = SlopeTangent(normal);
            return Mathf.Atan2(t.y, t.x) * Mathf.Rad2Deg;
        }

        /// <summary>Places the collider exactly on the terrain surface below (or above) the spawn point.</summary>
        private void SnapToGround()
        {
            Physics2D.SyncTransforms();
            var circle = GetComponent<CircleCollider2D>();
            float radius = circle.radius * Mathf.Abs(transform.lossyScale.y);
            Vector2 from = (Vector2)transform.position + Vector2.up * 20f;
            RaycastHit2D hit = Physics2D.Raycast(from, Vector2.down, 100f, sensor.GroundMask);
            if (!hit) return;

            // Place along the normal so the circle rests tangent to a sloped surface.
            Vector2 pos = hit.point + hit.normal * radius - circle.offset;
            transform.position = new Vector3(pos.x, pos.y, transform.position.z);
            body.position = pos;
            Physics2D.SyncTransforms();

            GroundNormal = hit.normal;
            orientation.Snap(SlopeAngleOf(hit.normal));
            if (visualRoot != null && !hasVisualsComponent)
                visualRoot.localRotation = Quaternion.Euler(0f, 0f, orientation.Angle);
        }
    }
}
