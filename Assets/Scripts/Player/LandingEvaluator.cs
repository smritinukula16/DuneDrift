using System;
using UnityEngine;

namespace DuneDrift.Player
{
    public enum LandingQuality
    {
        /// <summary>Board almost exactly parallel to the slope.</summary>
        Perfect,
        /// <summary>Clean enough; full credit, no bonus.</summary>
        Good,
        /// <summary>Survived but scrappy: loses speed and breaks the combo.</summary>
        Sloppy,
        /// <summary>Too far off the slope (or still spinning hard): wipeout.</summary>
        Crash,
    }

    public enum CrashReason
    {
        BadLanding,
        FellOutOfWorld,
        HitObstacle,
    }

    /// <summary>Everything known about a touchdown. Raised via <see cref="PlayerController.Landed"/>.</summary>
    public struct LandingInfo
    {
        public LandingQuality Quality;
        public float AirTime;
        /// <summary>Completed backflips credited for this jump (0 on a crash).</summary>
        public int Flips;
        /// <summary>|board angle − slope angle| at touchdown, including look-ahead (degrees).</summary>
        public float AngleError;
        /// <summary>Total rotation performed in the air (degrees).</summary>
        public float AirRotation;

        public bool Survived => Quality != LandingQuality.Crash;
        public override string ToString() => $"{Quality} (err {AngleError:0}°, flips {Flips}, air {AirTime:0.00}s)";
    }

    /// <summary>Pure landing rules, kept separate from physics so they are easy to tune and unit-test.</summary>
    public static class LandingEvaluator
    {
        [Serializable]
        public sealed class Settings
        {
            [Tooltip("Max angle error for a Perfect landing (degrees).")]
            [Range(0f, 90f)] public float perfectAngle = 12f;
            [Tooltip("Max angle error for a Good landing (degrees).")]
            [Range(0f, 90f)] public float goodAngle = 30f;
            [Tooltip("Max angle error that can be survived at all (degrees). Beyond this = crash.")]
            [Range(0f, 120f)] public float safeAngle = 55f;
            [Tooltip("Angular velocity is projected this far ahead (s), so landing mid-spin is judged harshly.")]
            [Min(0f)] public float angularLookAhead = 0.06f;
            [Tooltip("A flip counts if within this many degrees of a full turn.")]
            [Range(0f, 90f)] public float flipCompletionTolerance = 40f;
            [Tooltip("Fraction of speed lost on a Sloppy landing.")]
            [Range(0f, 1f)] public float sloppySpeedLoss = 0.3f;
        }

        public static LandingInfo Evaluate(float boardAngle, float angularVelocity, float slopeAngle,
                                           float airRotation, float airTime, Settings s)
        {
            float predicted = boardAngle + angularVelocity * s.angularLookAhead;
            float error = Mathf.Abs(Mathf.DeltaAngle(predicted, slopeAngle));

            LandingQuality quality =
                error <= s.perfectAngle ? LandingQuality.Perfect :
                error <= s.goodAngle ? LandingQuality.Good :
                error <= s.safeAngle ? LandingQuality.Sloppy :
                LandingQuality.Crash;

            int flips = 0;
            if (quality != LandingQuality.Crash && airRotation > 0f)
                flips = Mathf.FloorToInt((airRotation + s.flipCompletionTolerance) / 360f);

            return new LandingInfo
            {
                Quality = quality,
                AirTime = airTime,
                Flips = flips,
                AngleError = error,
                AirRotation = airRotation,
            };
        }
    }
}
