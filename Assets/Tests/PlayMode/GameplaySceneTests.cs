using System.Collections;
using DuneDrift.CameraSystem;
using DuneDrift.Core;
using DuneDrift.Player;
using DuneDrift.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DuneDrift.Tests
{
    /// <summary>
    /// End-to-end checks against the generated Gameplay scene (it must be in Build Settings; the scene
    /// builder registers it). Input is driven through PlayerController's public API — the same methods
    /// the PlayerInputHandler calls — so these run headless in batch mode.
    /// </summary>
    public class GameplaySceneTests
    {
        private const string SceneName = "Gameplay";

        private GameManager gm;
        private PlayerController player;
        private TerrainGenerator terrain;
        private Camera cam;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            ScoreSystem.PersistenceEnabled = false;
            DuneDrift.Core.GameSettings.PersistenceEnabled = false;
            DuneDrift.Gameplay.CourseDirector.ObstaclesEnabledOverride = false;
            TerrainGenerator.SeedOverride = 1;   // deterministic course
            yield return SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Single);
            yield return null;
            yield return new WaitForFixedUpdate();

            gm = GameManager.Instance;
            player = Object.FindAnyObjectByType<PlayerController>();
            terrain = Object.FindAnyObjectByType<TerrainGenerator>();
            cam = Camera.main;
        }

        [UnityTest]
        public IEnumerator Scene_ContainsAllFoundationSystems()
        {
            Assert.IsNotNull(gm, "GameManager");
            Assert.IsNotNull(player, "PlayerController");
            Assert.IsNotNull(terrain, "TerrainGenerator");
            Assert.IsNotNull(cam, "Main camera");
            Assert.IsTrue(cam.orthographic, "Camera must be orthographic");
            Assert.IsNotNull(cam.GetComponent<CameraFollow>(), "CameraFollow");
            Assert.IsNotNull(player.GetComponent<Rigidbody2D>(), "Rigidbody2D");
            Assert.IsNotNull(player.GetComponent<CircleCollider2D>(), "CircleCollider2D");
            Assert.IsNotNull(player.GetComponent<PlayerInputHandler>(), "PlayerInputHandler");
            Assert.Greater(player.GetComponentsInChildren<SpriteRenderer>().Length, 1, "Rider + board sprites");
            Assert.Greater(terrain.ActiveChunkCount, 0, "Terrain chunks generated");
            Assert.AreEqual(GameState.Ready, gm.State);
            yield break;
        }

        [UnityTest]
        public IEnumerator Player_RestsOnTerrain_UntilRunStarts()
        {
            Vector2 start = player.transform.position;
            yield return new WaitForSeconds(0.5f);
            Vector2 now = player.transform.position;

            Assert.Less((now - start).magnitude, 0.01f, "Player must not slide before the run starts");
            float surface = terrain.GetHeight(now.x);
            Assert.That(now.y - surface, Is.InRange(0.2f, 0.45f), "Player should be resting on the surface");
        }

        [UnityTest]
        public IEnumerator Player_MovesForwardAutomatically_AndStaysOnTerrain()
        {
            float startX = player.transform.position.x;
            gm.StartRun();
            Assert.AreEqual(GameState.Playing, gm.State);

            float minClearance = float.MaxValue;
            float t = 0f;
            while (t < 4f)
            {
                yield return new WaitForFixedUpdate();
                t += Time.fixedDeltaTime;
                Vector2 p = player.transform.position;
                minClearance = Mathf.Min(minClearance, p.y - terrain.GetHeight(p.x));
                Assert.Greater(player.Velocity.x, 0f, "Must always move forward");
            }

            float travelled = player.transform.position.x - startX;
            Assert.Greater(travelled, 25f, "Should cover ground at riding speed");
            Assert.Greater(minClearance, 0f, "Must never sink through the terrain");
            Assert.Greater(gm.Distance, 25f, "GameManager tracks distance");
            Assert.LessOrEqual(terrain.ActiveChunkCount, 6, "Old chunks must be recycled");
        }

        [UnityTest]
        public IEnumerator Jump_LeavesGround_ThenLands()
        {
            gm.StartRun();
            yield return WaitUntilGrounded(2f);
            Assert.IsTrue(player.IsGrounded, "Should be grounded before jumping");

            bool landed = false;
            player.Landed += _ => landed = true;

            float yBefore = player.transform.position.y - terrain.GetHeight(player.transform.position.x);
            player.RequestJump();
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();

            Assert.IsFalse(player.IsGrounded, "Jump must leave the ground");
            Assert.Greater(player.Velocity.y, 0f, "Jump must move upward");
            Assert.AreEqual(1, player.JumpCount);

            float peak = 0f;
            float t = 0f;
            while (!landed && t < 3f)
            {
                yield return new WaitForFixedUpdate();
                t += Time.fixedDeltaTime;
                Vector2 p = player.transform.position;
                peak = Mathf.Max(peak, p.y - terrain.GetHeight(p.x) - yBefore);
            }

            Assert.IsTrue(landed, "Player must land again");
            Assert.IsTrue(player.IsGrounded);
            Assert.Greater(peak, 1f, "Jump should clear a noticeable height above the slope");
            Assert.Greater(player.Velocity.x, 0f, "Momentum is kept after landing");
        }

        [UnityTest]
        public IEnumerator Jump_CannotBeRepeatedInTheAir()
        {
            gm.StartRun();
            yield return WaitUntilGrounded(2f);

            player.RequestJump();
            yield return new WaitForSeconds(0.25f);
            Assert.IsFalse(player.IsGrounded, "Should be airborne");
            float vyBefore = player.Velocity.y;

            for (int i = 0; i < 5; i++)
            {
                player.RequestJump();
                yield return new WaitForFixedUpdate();
            }

            Assert.AreEqual(1, player.JumpCount, "Air jumps must be rejected");
            Assert.LessOrEqual(player.Velocity.y, vyBefore + 0.01f, "No upward boost in the air");
        }

        [UnityTest]
        public IEnumerator Camera_KeepsPlayerVisible_LeftOfCentre()
        {
            gm.StartRun();
            float t = 0f;
            float nextJump = 0.5f;
            float lastCamX = cam.transform.position.x;
            float settledViewportXSum = 0f;
            int settledSamples = 0;

            while (t < 8f)
            {
                yield return null;
                t += Time.deltaTime;
                if (t > nextJump) { player.RequestJump(); nextJump += 1.3f; }

                Vector3 vp = cam.WorldToViewportPoint(player.transform.position);
                Assert.That(vp.x, Is.InRange(0f, 1f), $"Player left the screen horizontally at t={t:0.00}");
                Assert.That(vp.y, Is.InRange(0f, 1f), $"Player left the screen vertically at t={t:0.00}");

                float camX = cam.transform.position.x;
                Assert.GreaterOrEqual(camX, lastCamX - 0.001f, "Camera must never move backwards (jitter)");
                lastCamX = camX;

                if (t > 1f) { settledViewportXSum += vp.x; settledSamples++; }
            }

            float avgX = settledViewportXSum / settledSamples;
            Assert.That(avgX, Is.InRange(0.2f, 0.48f), "Player should sit left of screen centre");
        }

        private IEnumerator WaitUntilGrounded(float timeout)
        {
            float t = 0f;
            yield return new WaitForFixedUpdate();
            while (!player.IsGrounded && t < timeout)
            {
                yield return new WaitForFixedUpdate();
                t += Time.fixedDeltaTime;
            }
            // Settle a couple of steps on the slope.
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
        }
    }
}
