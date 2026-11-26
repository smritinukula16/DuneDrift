using System;
using UnityEngine;

namespace DuneDrift.Player
{
    /// <summary>
    /// Simulates the board's world rotation as gameplay state (not just visuals).
    ///
    /// The Rigidbody2D itself never rotates, which keeps contacts and the ground probe stable. This angle is
    /// what landings are judged against, and what <see cref="PlayerVisuals"/> renders.
    ///
    /// - Grounded: eases quickly onto the slope angle.
    /// - Airborne + flip input: angular velocity builds up (bounded acceleration and top speed, so it is never
    ///   an instant spin) in the backflip direction (counter-clockwise while riding right).
    /// - Airborne, no input: angular velocity damps out, so releasing stops adding rotation. Once nearly
    ///   still and roughly upright, the board slowly levels towards the flight direction to help clean landings.
    /// </summary>
    public sealed class BoardOrientation
    {
        [Serializable]
        public sealed class Settings
        {
            [Tooltip("Top rotation speed while holding (degrees/second).")]
            [Min(30f)] public float maxFlipSpeed = 560f;
            [Tooltip("How quickly rotation speed builds while holding (degrees/second²).")]
            [Min(30f)] public float flipAcceleration = 2600f;
            [Tooltip("How quickly rotation speed dies after release (1/second). Higher = stops sooner.")]
            [Min(0f)] public float releaseDamping = 14f;
            [Tooltip("Flip input is ignored this long after leaving the ground, so a held jump doesn't flip instantly.")]
            [Min(0f)] public float minAirTimeBeforeFlip = 0.08f;
            [Tooltip("Smoothing when following the slope on the ground (seconds).")]
            [Min(0.001f)] public float groundAlignSmoothTime = 0.06f;
            [Tooltip("Gentle auto-levelling towards the flight direction when not flipping (degrees/second).")]
            [Min(0f)] public float airLevelingSpeed = 90f;
            [Tooltip("Auto-levelling only helps when the board is within this many degrees of the flight attitude.")]
            [Range(0f, 180f)] public float airLevelingRange = 70f;
            [Tooltip("Flight attitude is clamped to ±this many degrees.")]
            [Range(0f, 80f)] public float maxAirTilt = 30f;
        }

        private readonly Settings settings;
        private float groundAlignVelocity;

        /// <summary>Board angle in degrees, normalised to (-180, 180]. 0 = level, positive = nose up.</summary>
        public float Angle { get; private set; }
        /// <summary>Board angle at the previous physics step (for render interpolation).</summary>
        public float PreviousAngle { get; private set; }
        /// <summary>Degrees/second. Positive = backflip direction.</summary>
        public float AngularVelocity { get; private set; }
        /// <summary>Signed rotation accumulated during the current airtime (degrees, unbounded; 0 on the ground).</summary>
        public float AirRotation { get; private set; }
        /// <summary>True while flip input is actively driving rotation.</summary>
        public bool IsFlipping { get; private set; }

        public BoardOrientation(Settings settings)
        {
            this.settings = settings ?? new Settings();
        }

        /// <summary>Instantly sets the angle (spawn, respawn).</summary>
        public void Snap(float angle)
        {
            Angle = PreviousAngle = Normalize(angle);
            AngularVelocity = 0f;
            AirRotation = 0f;
            IsFlipping = false;
            groundAlignVelocity = 0f;
        }

        /// <summary>Call when the board leaves the ground.</summary>
        public void BeginAir()
        {
            AirRotation = 0f;
            AngularVelocity = 0f;
            groundAlignVelocity = 0f;
        }

        public void StepGrounded(float slopeAngle, float dt)
        {
            PreviousAngle = Angle;
            IsFlipping = false;
            AngularVelocity = 0f;
            AirRotation = 0f;   // the landing has already been judged; don't carry stale rotation
            float next = Mathf.SmoothDampAngle(Angle, slopeAngle, ref groundAlignVelocity, settings.groundAlignSmoothTime, Mathf.Infinity, dt);
            Angle = Normalize(next);
        }

        /// <param name="landingAngle">Slope angle of the ground about to be landed on, if known. When not
        /// flipping, the board settles towards it (smooth, fair landings off natural crests).</param>
        public void StepAir(float flightAngle, bool flipHeld, float airTime, float dt, float? landingAngle = null)
        {
            PreviousAngle = Angle;
            IsFlipping = flipHeld && airTime >= settings.minAirTimeBeforeFlip;

            float delta;
            if (IsFlipping)
            {
                AngularVelocity = Mathf.MoveTowards(AngularVelocity, settings.maxFlipSpeed, settings.flipAcceleration * dt);
                delta = AngularVelocity * dt;
            }
            else
            {
                AngularVelocity *= Mathf.Exp(-settings.releaseDamping * dt);
                if (Mathf.Abs(AngularVelocity) < 1f) AngularVelocity = 0f;
                delta = AngularVelocity * dt;

                // Assist only when nearly still and close to upright: it can't rescue a bad flip.
                float target = landingAngle ?? Mathf.Clamp(flightAngle, -settings.maxAirTilt, settings.maxAirTilt);
                float rate = settings.airLevelingSpeed * (landingAngle.HasValue ? 2f : 1f);
                float error = Mathf.DeltaAngle(Angle + delta, target);
                if (Mathf.Abs(AngularVelocity) < 60f && Mathf.Abs(error) < settings.airLevelingRange)
                    delta += Mathf.Clamp(error, -rate * dt, rate * dt);
            }

            AirRotation += delta;
            Angle = Normalize(Angle + delta);
        }

        public static float Normalize(float degrees) => Mathf.DeltaAngle(0f, degrees);
    }
}
