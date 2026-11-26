using System.Collections;
using System.Collections.Generic;
using DuneDrift.CameraSystem;
using DuneDrift.Player;
using DuneDrift.Visuals;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using AllocIs = UnityEngine.TestTools.Constraints.Is;

namespace DuneDrift.Tests
{
    /// <summary>
    /// Correctness and performance checks for the art systems: they must never affect physics, must scroll at
    /// distinct depths, must transition smoothly, must not allocate per frame and must respect particle caps.
    /// </summary>
    public class VisualSystemsTests
    {
        [TearDown]
        public void Restore() => Time.timeScale = 1f;

        [UnityTest]
        public IEnumerator Environment_IsWired_WithLightsLayersAndProps()
        {
            yield return TestScene.Load(4242);
            Assert.IsNotNull(AtmosphereController.Active, "Atmosphere");
            Assert.IsNotNull(WindController.Active, "Wind");
            Assert.IsNotNull(Object.FindAnyObjectByType<SkyRenderer>(), "Sky");
            Assert.IsNotNull(Object.FindAnyObjectByType<CelestialBodies>(), "Sun/moon/stars");
            Assert.IsNotNull(Object.FindAnyObjectByType<AmbientEffects>(), "Ambient particles");
            Assert.IsNotNull(TestScene.Player.GetComponent<PlayerEffects>(), "Player particles");

            var layers = Object.FindObjectsByType<ParallaxLayer>(FindObjectsSortMode.None);
            Assert.AreEqual(4, layers.Length, "Far, mid, near and foreground layers (the sky is layer 1)");

            var globals = new List<Light2D>();
            foreach (Light2D l in Object.FindObjectsByType<Light2D>(FindObjectsSortMode.None))
                if (l.lightType == Light2D.LightType.Global) globals.Add(l);
            Assert.AreEqual(2, globals.Count, "World + character global 2D lights");

            var decorator = Object.FindAnyObjectByType<TerrainDecorator>();
            Assert.Greater(decorator.ActivePropCount, 0, "Terrain is decorated");

            // Render order: Background < Default (terrain) < Player < Foreground.
            Assert.Less(SortingLayer.GetLayerValueFromName("Background"), SortingLayer.GetLayerValueFromName("Default"));
            Assert.Less(SortingLayer.GetLayerValueFromName("Default"), SortingLayer.GetLayerValueFromName("Player"));
            Assert.Less(SortingLayer.GetLayerValueFromName("Player"), SortingLayer.GetLayerValueFromName("Foreground"));
            foreach (SpriteRenderer r in TestScene.Player.GetComponentsInChildren<SpriteRenderer>())
                Assert.AreEqual("Player", r.sortingLayerName, $"{r.name} should render on the Player layer");
        }

        [UnityTest]
        public IEnumerator Decorations_HaveNoColliders_AndNeverTouchPhysics()
        {
            yield return TestScene.Load(7);
            TestScene.Game.StartRun();
            Time.timeScale = 4f;
            yield return new WaitForSeconds(20f);
            Time.timeScale = 1f;

            var decorator = Object.FindAnyObjectByType<TerrainDecorator>();
            int checkedProps = 0;
            foreach (SpriteRenderer r in decorator.ActiveProps())
            {
                Assert.IsEmpty(r.GetComponentsInChildren<Collider2D>(true), $"Decoration {r.sprite.name} has a collider");
                checkedProps++;
            }
            foreach (ParallaxLayer layer in Object.FindObjectsByType<ParallaxLayer>(FindObjectsSortMode.None))
                Assert.IsEmpty(layer.GetComponentsInChildren<Collider2D>(true), $"{layer.name} has a collider");

            Assert.Greater(checkedProps, 5);
            Assert.IsFalse(TestScene.Player.IsCrashed, "Riding through decorated terrain is unaffected");
        }

        [UnityTest]
        public IEnumerator Parallax_LayersScrollAtDistinctDepths()
        {
            yield return TestScene.Load(4242);
            var cam = Camera.main.transform;
            var layers = Object.FindObjectsByType<ParallaxLayer>(FindObjectsSortMode.None);
            var startRoot = new Dictionary<ParallaxLayer, float>();
            foreach (var l in layers) startRoot[l] = l.transform.position.x;
            float camStart = cam.position.x;

            TestScene.Game.StartRun();
            yield return new WaitForSeconds(3f);

            float camDx = cam.position.x - camStart;
            Assert.Greater(camDx, 20f);
            var measured = new SortedDictionary<float, string>();
            foreach (var l in layers)
            {
                // Apparent speed relative to the world = 1 − (root motion / camera motion).
                float apparent = 1f - (l.transform.position.x - startRoot[l]) / camDx;
                Assert.AreEqual(l.ScrollFactor, apparent, 0.01f, $"{l.name} scrolls at its configured speed");
                measured[apparent] = l.name;
            }
            var ordered = new List<string>(measured.Values);
            CollectionAssert.AreEqual(new[] { "2 Far Mountains", "3 Mid Mesas", "4 Near Formations", "5 Foreground" }, ordered,
                                      "Farther layers must scroll slower");
        }

        [Test]
        public void DayNight_PhasesInOrder_AndTransitionsAreSmooth()
        {
            var profile = ScriptableObject.CreateInstance<AtmosphereProfile>();
            try
            {
                Assert.AreEqual("Golden Sunset", profile.PhaseName(0f));
                Assert.AreEqual("Orange Dusk", profile.PhaseName(0.25f));
                Assert.AreEqual("Purple Twilight", profile.PhaseName(0.5f));
                Assert.AreEqual("Deep Blue Night", profile.PhaseName(0.75f));

                var prev = new AtmospherePalette();
                var cur = new AtmospherePalette();
                profile.Evaluate(0f, ref prev);
                float maxStep = 0f;
                const int steps = 4000;
                for (int i = 1; i <= steps; i++)
                {
                    profile.Evaluate(i / (float)steps, ref cur);
                    maxStep = Mathf.Max(maxStep, Diff(prev.skyTop, cur.skyTop), Diff(prev.skyHorizon, cur.skyHorizon),
                                        Diff(prev.worldLight, cur.worldLight), Diff(prev.nearLayer, cur.nearLayer),
                                        Mathf.Abs(prev.sunHeight - cur.sunHeight), Mathf.Abs(prev.starAlpha - cur.starAlpha));
                    prev = cur;
                }
                Assert.Less(maxStep, 0.005f, "No colour pops anywhere in the cycle (including the night→dawn wrap)");

                profile.Evaluate(0f, ref cur);
                Assert.AreEqual(0f, cur.starAlpha, 1e-3f, "No stars at golden sunset");
                profile.Evaluate(0.75f, ref cur);
                Assert.AreEqual(1f, cur.starAlpha, 1e-3f, "Full stars at night");
                Assert.Less(cur.sunHeight, 0f, "Sun below the horizon at night");
                Assert.Greater(cur.worldLight.b, cur.worldLight.r, "Night light is blue");
            }
            finally
            {
                Object.DestroyImmediate(profile);
            }
        }

        private static float Diff(Color a, Color b) => Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b));

        [UnityTest]
        public IEnumerator Lighting_FollowsTimeOfDay()
        {
            yield return TestScene.Load(4242);
            var atmo = AtmosphereController.Active;
            Light2D world = null;
            foreach (Light2D l in Object.FindObjectsByType<Light2D>(FindObjectsSortMode.None))
                if (l.name.StartsWith("World")) world = l;
            Assert.IsNotNull(world);

            atmo.SetCycleTime(0f);
            float dayIntensity = world.intensity;
            Color dayColor = world.color;
            atmo.SetCycleTime(0.75f);
            Assert.Less(world.intensity, dayIntensity, "Night is darker");
            Assert.Greater(world.color.b - world.color.r, dayColor.b - dayColor.r, "Night light shifts towards blue");
        }

        [UnityTest]
        public IEnumerator PerFrameVisualUpdates_DoNotAllocate()
        {
            yield return TestScene.Load(4242);
            TestScene.Game.StartRun();
            yield return new WaitForSeconds(1.5f);   // warm up pools, tiles and particle buffers
            yield return TestScene.WaitUntilGrounded(2f);

            var atmo = AtmosphereController.Active;
            var sky = Object.FindAnyObjectByType<SkyRenderer>();
            var celestial = Object.FindAnyObjectByType<CelestialBodies>();
            var ambient = Object.FindAnyObjectByType<AmbientEffects>();
            var playerFx = TestScene.Player.GetComponent<PlayerEffects>();
            var layers = Object.FindObjectsByType<ParallaxLayer>(FindObjectsSortMode.None);
            atmo.SetCycleTime(0.6f);   // stars visible so twinkling runs

            // Warm each path once, then assert zero GC allocation.
            atmo.Tick(0.016f); sky.Apply(); celestial.Apply(1f); ambient.Tick(0.2f); playerFx.Tick(0.2f);
            foreach (var l in layers) l.UpdateLayer();

            Assert.That(() => atmo.Tick(0.016f), AllocIs.Not.AllocatingGCMemory(), "AtmosphereController");
            Assert.That(() => sky.Apply(), AllocIs.Not.AllocatingGCMemory(), "SkyRenderer");
            Assert.That(() => celestial.Apply(2f), AllocIs.Not.AllocatingGCMemory(), "CelestialBodies (stars)");
            Assert.That(() => ambient.Tick(0.2f), AllocIs.Not.AllocatingGCMemory(), "AmbientEffects");
            Assert.That(() => playerFx.Tick(0.2f), AllocIs.Not.AllocatingGCMemory(), "PlayerEffects spray");
            foreach (var l in layers)
                Assert.That(() => l.UpdateLayer(), AllocIs.Not.AllocatingGCMemory(), l.name);
        }

        [UnityTest]
        public IEnumerator Meshes_AreBuiltOncePerChunk_AndParticlesAreCapped()
        {
            yield return TestScene.Load(31337);
            var terrain = TestScene.Terrain;
            var layers = Object.FindObjectsByType<ParallaxLayer>(FindObjectsSortMode.None);
            int initialChunks = terrain.TotalChunkBuilds;
            var initialTiles = new Dictionary<ParallaxLayer, int>();
            foreach (var l in layers) initialTiles[l] = l.TotalTileBuilds;
            float startX = TestScene.Player.transform.position.x;

            TestScene.Game.StartRun();
            Time.timeScale = 4f;
            float t = 0f, nextJump = 1f;
            var playerFx = TestScene.Player.GetComponent<PlayerEffects>();
            var ambient = Object.FindAnyObjectByType<AmbientEffects>();
            int maxSand = 0, maxSparkles = 0, maxMotes = 0;
            while (t < 20f)
            {
                yield return new WaitForFixedUpdate();
                t += Time.fixedDeltaTime;
                if (t > nextJump) { TestScene.Player.RequestJump(); nextJump += 2.5f; }
                maxSand = Mathf.Max(maxSand, playerFx.Sand.particleCount);
                maxSparkles = Mathf.Max(maxSparkles, playerFx.Sparkles.particleCount);
                maxMotes = Mathf.Max(maxMotes, ambient.Motes.particleCount);
            }
            Time.timeScale = 1f;

            float travelled = TestScene.Player.transform.position.x - startX;
            int expectedChunks = Mathf.CeilToInt(travelled / terrain.ChunkWidth) + 2;
            Assert.LessOrEqual(terrain.TotalChunkBuilds - initialChunks, expectedChunks,
                               "Terrain chunks are only built when a new chunk index streams in, never per frame");
            foreach (var l in layers)
            {
                int builds = l.TotalTileBuilds - initialTiles[l];
                Assert.Less(builds, 40, $"{l.name} rebuilt tiles {builds} times in 20 s (should only stream new tiles)");
            }

            Debug.Log($"[T] travelled {travelled:0}, chunk builds {terrain.TotalChunkBuilds - initialChunks}, max particles sand {maxSand} sparkles {maxSparkles} motes {maxMotes}");
            Assert.LessOrEqual(maxSand, playerFx.Sand.main.maxParticles);
            Assert.LessOrEqual(playerFx.Sand.main.maxParticles, 150, "Sand particles have a sensible cap");
            Assert.LessOrEqual(playerFx.Sparkles.main.maxParticles, 60);
            Assert.LessOrEqual(ambient.Motes.main.maxParticles, 60);
            Assert.LessOrEqual(ambient.Streaks.main.maxParticles, 20);
            Assert.Greater(maxSand, 0, "Sand spray actually emits while riding");
        }

        [UnityTest]
        public IEnumerator Rider_PosesAreReadable_AndCameraRecoversAfterLandings()
        {
            yield return TestScene.Load(4242);
            var p = TestScene.Player;
            var visuals = p.GetComponentInChildren<PlayerVisuals>();
            var cam = Camera.main;
            TestScene.Game.StartRun();
            yield return TestScene.WaitUntilGrounded(2f);
            yield return null;
            Assert.AreEqual(PlayerVisuals.PoseId.Ride, visuals.CurrentPose);

            p.RequestJump();
            yield return TestScene.WaitFixed(() => !p.IsGrounded && p.AirTime > 0.15f, 2f);
            yield return null;
            Assert.AreEqual(PlayerVisuals.PoseId.Jump, visuals.CurrentPose, "Jump pose in the air");

            p.SetFlipHeld(true);
            yield return TestScene.WaitFixed(() => p.IsFlipping, 1f);
            yield return null;
            Assert.AreEqual(PlayerVisuals.PoseId.Tuck, visuals.CurrentPose, "Tucked while flipping");
            p.SetFlipHeld(false);

            yield return TestScene.WaitFixed(() => p.IsGrounded || p.IsCrashed, 3f);
            yield return null;
            if (!p.IsCrashed)
                Assert.AreEqual(PlayerVisuals.PoseId.Land, visuals.CurrentPose, "Landing crouch");

            // Several landings (each kicks the camera) must not leave the camera drifting off the rider.
            for (int i = 0; i < 4 && !p.IsCrashed; i++)
            {
                yield return new WaitForSeconds(0.8f);
                p.RequestJump();
            }
            yield return new WaitForSeconds(2f);
            float vy = cam.WorldToViewportPoint(p.transform.position).y;
            Assert.That(vy, NUnit.Framework.Is.InRange(0.22f, 0.74f), "Rider stays framed after repeated landing impulses");
        }
    }
}
