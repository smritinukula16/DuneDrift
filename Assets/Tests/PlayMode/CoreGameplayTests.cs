using System.Collections;
using DuneDrift.Core;
using DuneDrift.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DuneDrift.Tests
{
    /// <summary>
    /// Scene-level tests of the core loop on procedural dunes with fixed seeds. Flip input is driven via
    /// PlayerController.SetFlipHeld and jumps via RequestJump (the same paths device input uses).
    /// </summary>
    public class CoreGameplayTests
    {
        private const int Seed = 4242;

        [TearDown]
        public void RestoreTime() => Time.timeScale = 1f;

        [UnityTest]
        public IEnumerator Ride_OnDunes_WithJumps_NeverCrashesOrSinks([Values(4242, 7, 31337)] int seed)
        {
            yield return TestScene.Load(seed);
            var player = TestScene.Player;
            var terrain = TestScene.Terrain;
            int landings = 0;
            player.Landed += _ => landings++;
            TestScene.Game.StartRun();
            Time.timeScale = 4f;   // 40 s of riding in ~10 s

            float t = 0f, nextJump = 2f, minClearance = float.MaxValue, maxSpeed = 0f, minVx = float.MaxValue;
            float maxStepRotation = 0f, lastAngle = player.BoardAngle;
            while (t < 40f)
            {
                yield return new WaitForFixedUpdate();
                t += Time.fixedDeltaTime;
                if (t > nextJump) { player.RequestJump(); nextJump += 2.7f; }

                Vector2 p = player.transform.position;
                minClearance = Mathf.Min(minClearance, p.y - terrain.GetHeight(p.x));
                maxSpeed = Mathf.Max(maxSpeed, player.Speed);
                minVx = Mathf.Min(minVx, player.Velocity.x);
                maxStepRotation = Mathf.Max(maxStepRotation, Mathf.Abs(Mathf.DeltaAngle(lastAngle, player.BoardAngle)));
                lastAngle = player.BoardAngle;

                Assert.IsFalse(player.IsCrashed, $"Crashed without doing tricks at t={t:0.0}s, x={p.x:0}: {player.LastLanding}");
            }

            Debug.Log($"[T] seed {seed}: dist {TestScene.Game.Distance:0}, landings {landings}, jumps {player.JumpCount}, " +
                      $"min clearance {minClearance:0.00}, max speed {maxSpeed:0.0}, min vx {minVx:0.0}, max step rot {maxStepRotation:0.0}°");
            Assert.AreEqual(GameState.Playing, TestScene.Game.State);
            Assert.Greater(minClearance, 0f, "Never sinks into the sand");
            Assert.Greater(minVx, 0f, "Always moving forward");
            Assert.Greater(TestScene.Game.Distance, 300f);
            Assert.Greater(TestScene.Score.DistancePoints, 300, "Distance score accumulates");
            Assert.Greater(landings, 5, "Jumps should be judged as landings");
            Assert.Less(maxStepRotation, 15f, "Board never snaps/rotates uncontrollably on the ground or in jumps");
        }

        [UnityTest]
        public IEnumerator Momentum_DownhillFaster_UphillSlower()
        {
            yield return TestScene.Load(Seed);
            var player = TestScene.Player;
            TestScene.Game.StartRun();
            Time.timeScale = 4f;

            float uphillAccel = 0f, downhillAccel = 0f;
            int uphillSamples = 0, downhillSamples = 0;
            float lastSpeed = player.Speed;
            float t = 0f;
            while (t < 30f)
            {
                yield return new WaitForFixedUpdate();
                t += Time.fixedDeltaTime;
                float speed = player.Speed;
                if (player.IsGrounded && speed > player.TargetSpeed + 1f)
                {
                    float a = (speed - lastSpeed) / Time.fixedDeltaTime;
                    if (player.SlopeAngle > 8f) { uphillAccel += a; uphillSamples++; }
                    if (player.SlopeAngle < -20f) { downhillAccel += a; downhillSamples++; }
                }
                lastSpeed = speed;
            }
            Assume.That(uphillSamples > 10 && downhillSamples > 10, "Course had uphill and steep downhill sections");
            Debug.Log($"[T] mean accel uphill {uphillAccel / uphillSamples:0.0}, downhill {downhillAccel / downhillSamples:0.0}");
            Assert.Less(uphillAccel / uphillSamples, -1f, "Uphill bleeds speed (gravity + momentum, not forced speed)");
            Assert.Greater(downhillAccel / downhillSamples, 1f, "Steep downhill builds speed");
        }

        [UnityTest]
        public IEnumerator Backflip_HeldThenReleased_LandsCleanly_AndScores()
        {
            yield return TestScene.Load(Seed);
            var player = TestScene.Player;
            var score = TestScene.Score;
            TestScene.Game.StartRun();
            yield return TestScene.WaitUntilGrounded(2f);

            LandingInfo? landed = null;
            player.Landed += info => landed = info;

            player.RequestJump();
            player.SetFlipHeld(true);
            float maxStep = 0f, last = player.AirRotation;
            yield return TestScene.WaitFixed(() =>
            {
                maxStep = Mathf.Max(maxStep, player.AirRotation - last);
                last = player.AirRotation;
                return player.AirRotation >= 300f;
            }, 3f);
            player.SetFlipHeld(false);
            Debug.Log($"[T] released at rotation {player.AirRotation:0}°, air {player.AirTime:0.00}s");

            yield return TestScene.WaitFixed(() => landed.HasValue || player.IsCrashed, 3f);

            Assert.IsFalse(player.IsCrashed, $"A well-timed backflip should land: {player.LastLanding}");
            Assert.IsTrue(landed.HasValue);
            Debug.Log($"[T] landing {landed.Value}");
            Assert.AreEqual(1, landed.Value.Flips, "One full rotation completed");
            Assert.LessOrEqual(maxStep, 560f * Time.fixedDeltaTime + 0.5f, "Rotation speed is bounded (no instant spin)");
            Assert.GreaterOrEqual(score.TrickPoints, 250, "Backflip points awarded");
            Assert.AreEqual(2, score.Multiplier, "Combo multiplier increased");
            var fx = player.GetComponent<PlayerEffects>();
            Assert.IsNotNull(fx);
            Assert.Greater(fx.Sparkles.particleCount, 0, "Successful trick fires the sparkle burst");
            Assert.AreEqual(GameState.Playing, TestScene.Game.State);
        }

        [UnityTest]
        public IEnumerator HalfFlip_LandsUpsideDown_Crashes_ThenGameOver()
        {
            yield return TestScene.Load(Seed);
            var player = TestScene.Player;
            var game = TestScene.Game;
            game.StartRun();
            yield return TestScene.WaitUntilGrounded(2f);

            bool crashed = false;
            player.Crashed += (_, __) => crashed = true;

            player.RequestJump();
            player.SetFlipHeld(true);
            yield return TestScene.WaitFixed(() => player.AirRotation >= 150f, 3f);
            player.SetFlipHeld(false);
            yield return TestScene.WaitFixed(() => crashed, 3f);

            Assert.IsTrue(crashed, $"Landing upside-down must crash (rotation {player.AirRotation:0}°)");
            Assert.AreEqual(GameState.Crashed, game.State);
            Assert.AreEqual(LandingQuality.Crash, player.LastLanding.Quality);
            Assert.AreEqual(0, TestScene.Score.TrickPoints, "Crashed tricks score nothing");

            // Crash slide decelerates; then the run ends.
            float vAtCrash = player.Speed;
            yield return new WaitForSeconds(1f);
            Assert.Less(player.Speed, vAtCrash, "Rider slides to a stop");
            player.RequestJump();
            Assert.AreEqual(1, player.JumpCount, "No jumping while crashed");

            yield return new WaitForSeconds(1f);
            Assert.AreEqual(GameState.GameOver, game.State);
            Assert.IsFalse(player.IsRunning);
            Assert.AreEqual(TestScene.Score.Score, TestScene.Score.BestScore, "Best score updated at game over");
        }

        [UnityTest]
        public IEnumerator Pause_FreezesRun_AndResumes()
        {
            yield return TestScene.Load(Seed);
            var game = TestScene.Game;
            var player = TestScene.Player;
            game.StartRun();
            yield return new WaitForSeconds(1f);

            game.Pause();
            Assert.AreEqual(GameState.Paused, game.State);
            Assert.AreEqual(0f, Time.timeScale);
            Vector3 frozenAt = player.transform.position;
            float distance = game.Distance;
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.Less((player.transform.position - frozenAt).magnitude, 0.001f, "No movement while paused");
            Assert.AreEqual(distance, game.Distance);

            player.RequestJump();   // scripted calls still buffer, but no time passes...
            game.Resume();
            Assert.AreEqual(GameState.Playing, game.State);
            Assert.AreEqual(1f, Time.timeScale);
            yield return new WaitForSeconds(0.5f);
            Assert.Greater(player.transform.position.x, frozenAt.x + 3f, "Run continues after resume");
        }

        [UnityTest]
        public IEnumerator Restart_FromGameOver_ReloadsFreshRun()
        {
            yield return TestScene.Load(Seed);
            var game = TestScene.Game;
            game.StartRun();
            yield return new WaitForSeconds(0.5f);
            TestScene.Player.Crash(CrashReason.BadLanding);
            yield return new WaitForSeconds(2f);
            Assert.AreEqual(GameState.GameOver, game.State);

            game.RestartRun();
            yield return null;
            yield return null;
            Assert.AreNotSame(game, GameManager.Instance, "Scene was reloaded");
            Assert.AreEqual(GameState.Playing, GameManager.Instance.State, "Retry skips the menu and starts riding");
            Assert.AreEqual(0, GameManager.Instance.Score.Coins);
            Assert.Less(GameManager.Instance.Score.Score, 5, "Fresh score");
        }
    }
}
