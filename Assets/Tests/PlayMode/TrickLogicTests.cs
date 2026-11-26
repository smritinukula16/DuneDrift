using DuneDrift.Core;
using DuneDrift.Player;
using NUnit.Framework;
using UnityEngine;

namespace DuneDrift.Tests
{
    /// <summary>Pure-logic tests: rotation model, landing rules and scoring (no physics, no scene).</summary>
    public class TrickLogicTests
    {
        private const float Dt = 0.02f;

        [Test]
        public void Rotation_BuildsGradually_IsCapped_AndStopsAfterRelease()
        {
            var settings = new BoardOrientation.Settings();
            var o = new BoardOrientation(settings);
            o.Snap(0f);
            o.BeginAir();

            o.StepAir(0f, true, airTime: 0.5f, Dt);
            Assert.LessOrEqual(o.AngularVelocity, settings.flipAcceleration * Dt + 0.01f, "No instant spin");
            Assert.Greater(o.AngularVelocity, 0f, "Holding rotates in the backflip direction");

            for (int i = 0; i < 100; i++) o.StepAir(0f, true, 0.5f, Dt);
            Assert.AreEqual(settings.maxFlipSpeed, o.AngularVelocity, 0.01f, "Rotation speed is capped");

            float rotationAtRelease = o.AirRotation;
            for (int i = 0; i < 50; i++) o.StepAir(0f, false, 0.5f, Dt);
            Assert.Less(Mathf.Abs(o.AngularVelocity), 1f, "Releasing stops the rotation");
            float overshoot = o.AirRotation - rotationAtRelease;
            Assert.Less(overshoot, settings.maxFlipSpeed / settings.releaseDamping + 80f, "Rotation after release is limited");
        }

        [Test]
        public void Rotation_IgnoresInput_RightAfterTakeoff()
        {
            var settings = new BoardOrientation.Settings();
            var o = new BoardOrientation(settings);
            o.Snap(0f);
            o.BeginAir();
            o.StepAir(0f, true, airTime: settings.minAirTimeBeforeFlip * 0.5f, Dt);
            Assert.IsFalse(o.IsFlipping);
            Assert.AreEqual(0f, o.AngularVelocity);
        }

        [Test]
        public void Landing_Quality_FollowsAngleError()
        {
            var s = new LandingEvaluator.Settings();
            Assert.AreEqual(LandingQuality.Perfect, LandingEvaluator.Evaluate(-10f, 0f, -12f, 0f, 1f, s).Quality);
            Assert.AreEqual(LandingQuality.Good, LandingEvaluator.Evaluate(10f, 0f, -10f, 0f, 1f, s).Quality);
            Assert.AreEqual(LandingQuality.Sloppy, LandingEvaluator.Evaluate(30f, 0f, -15f, 0f, 1f, s).Quality);
            Assert.AreEqual(LandingQuality.Crash, LandingEvaluator.Evaluate(170f, 0f, -10f, 180f, 1f, s).Quality, "Upside down");
            Assert.AreEqual(LandingQuality.Crash, LandingEvaluator.Evaluate(60f, 0f, -10f, 0f, 1f, s).Quality, "Nose far too high");
            // Landing mid-spin is judged on where the board is heading.
            Assert.AreEqual(LandingQuality.Crash, LandingEvaluator.Evaluate(5f, 1000f, 0f, 365f, 1f, s).Quality);
        }

        [Test]
        public void Landing_CountsCompletedFlips_OnlyWhenSurvived()
        {
            var s = new LandingEvaluator.Settings();
            Assert.AreEqual(1, LandingEvaluator.Evaluate(0f, 0f, 0f, 350f, 1f, s).Flips);
            Assert.AreEqual(2, LandingEvaluator.Evaluate(0f, 0f, 0f, 715f, 1f, s).Flips);
            Assert.AreEqual(0, LandingEvaluator.Evaluate(0f, 0f, 0f, 200f, 1f, s).Flips);
            Assert.AreEqual(0, LandingEvaluator.Evaluate(180f, 0f, 0f, 180f, 1f, s).Flips, "Crash scores nothing");
        }

        [Test]
        public void Scoring_FlipsLandingsAndCombo()
        {
            var go = new GameObject("ScoreTest");
            var score = go.AddComponent<ScoreSystem>();
            try
            {
                var flip = new LandingInfo { Quality = LandingQuality.Perfect, AirTime = 1f, Flips = 1 };
                TrickAward first = score.ScoreLanding(flip);
                Assert.AreEqual(40 + 250 + 150, first.Points, "air + flip + perfect bonus");
                Assert.AreEqual(1, first.Multiplier);
                Assert.AreEqual(2, score.Multiplier, "Landed flip raises the combo");

                TrickAward second = score.ScoreLanding(flip);
                Assert.AreEqual((40 + 250 + 150) * 2, second.Points, "Combo multiplies trick points");
                Assert.AreEqual(3, score.Multiplier);

                var dbl = new LandingInfo { Quality = LandingQuality.Good, AirTime = 1.5f, Flips = 2 };
                TrickAward third = score.ScoreLanding(dbl);
                Assert.AreEqual((60 + 1000 + 50) * 3, third.Points, "Double backflip = 4x flip points");

                var sloppy = new LandingInfo { Quality = LandingQuality.Sloppy, AirTime = 1f, Flips = 1 };
                TrickAward fourth = score.ScoreLanding(sloppy);
                Assert.AreEqual(1, fourth.Multiplier, "Sloppy landing breaks the combo before scoring");
                Assert.AreEqual(1, score.Multiplier, "...and doesn't build a new one");

                var hop = new LandingInfo { Quality = LandingQuality.Perfect, AirTime = 0.2f, Flips = 0 };
                Assert.AreEqual(0, score.ScoreLanding(hop).Points, "Tiny hops score nothing");

                Assert.AreEqual(first.Points + second.Points + third.Points + fourth.Points, score.TrickPoints);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
