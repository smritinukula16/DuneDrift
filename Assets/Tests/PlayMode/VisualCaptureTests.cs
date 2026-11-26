using System.Collections;
using System.IO;
using DuneDrift.Visuals;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DuneDrift.Tests
{
    /// <summary>
    /// Renders reference frames of the art direction to Logs/Captures for visual review. Explicit: it only
    /// runs when selected (needs a graphics device, so run WITHOUT -nographics):
    ///   Unity -batchmode -projectPath . -runTests -testPlatform PlayMode -testFilter DuneDrift.Tests.VisualCaptureTests
    /// </summary>
    [Explicit("Writes PNGs for manual visual review; requires a GPU.")]
    public class VisualCaptureTests
    {
        private const string Folder = "Logs/Captures";

        [TearDown]
        public void Restore() => Time.timeScale = 1f;

        [UnityTest]
        public IEnumerator CaptureTimeOfDayPhases()
        {
            Directory.CreateDirectory(Folder);
            string[] names = { "1_golden_sunset", "2_orange_dusk", "3_purple_twilight", "4_deep_blue_night" };
            for (int i = 0; i < 4; i++)
            {
                yield return TestScene.Load(4242);
                AtmosphereController atmo = AtmosphereController.Active;
                atmo.AdvanceOverTime = false;
                atmo.SetCycleTime(i * 0.25f);
                TestScene.Game.StartRun();
                Time.timeScale = 2f;
                yield return new WaitForSeconds(5f + i * 1.5f);
                Time.timeScale = 1f;
                yield return Capture($"{Folder}/{names[i]}.png");
            }
        }

        [UnityTest]
        public IEnumerator CaptureGameplayMoments()
        {
            Directory.CreateDirectory(Folder);
            yield return TestScene.Load(4242);
            AtmosphereController.Active.AdvanceOverTime = false;
            AtmosphereController.Active.SetCycleTime(0.08f);
            var p = TestScene.Player;
            yield return Capture($"{Folder}/5_ready.png");

            TestScene.Game.StartRun();
            yield return new WaitForSeconds(3f);
            yield return TestScene.WaitUntilGrounded(2f);
            p.RequestJump();
            yield return TestScene.WaitFixed(() => !p.IsGrounded && p.AirTime > 0.2f, 2f);
            yield return Capture($"{Folder}/6_jump.png");
            yield return TestScene.WaitUntilGrounded(3f);
            yield return new WaitForSeconds(1f);

            p.RequestJump();
            p.SetFlipHeld(true);
            yield return TestScene.WaitFixed(() => !p.IsGrounded && p.AirRotation >= 150f, 3f);
            yield return Capture($"{Folder}/7_backflip.png");
            yield return TestScene.WaitFixed(() => p.AirRotation >= 300f, 3f);
            p.SetFlipHeld(false);
            yield return TestScene.WaitFixed(() => p.IsGrounded, 3f);
            yield return new WaitForSeconds(0.08f);
            yield return Capture($"{Folder}/8_landing_burst.png");

            yield return new WaitForSeconds(1.5f);
            yield return TestScene.WaitUntilGrounded(2f);
            p.RequestJump();
            p.SetFlipHeld(true);
            yield return TestScene.WaitFixed(() => !p.IsGrounded && p.AirRotation >= 160f, 3f);
            p.SetFlipHeld(false);
            yield return TestScene.WaitFixed(() => p.IsCrashed, 3f);
            yield return new WaitForSeconds(0.35f);
            yield return Capture($"{Folder}/9_crash.png");
        }

        [UnityTest]
        public IEnumerator CaptureInterfaceScreens()
        {
            Directory.CreateDirectory(Folder);
            yield return TestScene.Load(4242, obstacles: true);
            AtmosphereController.Active.AdvanceOverTime = false;
            AtmosphereController.Active.SetCycleTime(0.06f);
            yield return new WaitForSeconds(0.5f);
            yield return Capture($"{Folder}/10_main_menu.png");

            var ui = Object.FindAnyObjectByType<DuneDrift.UI.GameUIController>();
            ui.SettingsButton.onClick.Invoke();
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Capture($"{Folder}/11_settings.png");
            ui.SettingsScreen.transform.Find("Card/Back").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();

            ui.PlayButton.onClick.Invoke();
            var p = TestScene.Player;
            var course = Object.FindAnyObjectByType<DuneDrift.Gameplay.CourseDirector>();
            yield return new WaitForSeconds(1.2f);
            yield return Capture($"{Folder}/12_hud_coins.png");

            // Ride (jumping obstacles) until one is on screen ahead, then capture the approach.
            float t = 0f;
            Time.timeScale = 2f;
            while (t < 40f)
            {
                yield return new WaitForFixedUpdate();
                t += Time.fixedDeltaTime;
                float x = p.transform.position.x, vx = Mathf.Max(1f, p.Velocity.x);
                bool ahead = false;
                foreach (var o in course.ActiveObstacles)
                {
                    float dt = (o.StartX - x) / vx;
                    if (dt > 0f && dt < 0.26f && p.IsGrounded) p.RequestJump();
                    if (o.StartX - x > 6f && o.StartX - x < 9f && t > 8f) ahead = true;
                }
                if (ahead && p.IsGrounded) break;
            }
            Time.timeScale = 1f;
            yield return Capture($"{Folder}/13_obstacle_ahead.png");

            TestScene.Game.Pause();
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Capture($"{Folder}/14_pause.png");
            TestScene.Game.Resume();
            p.Crash(DuneDrift.Player.CrashReason.HitObstacle);
            yield return new WaitForSeconds(2.4f);
            yield return Capture($"{Folder}/15_game_over.png");
        }

        private static IEnumerator Capture(string path)
        {
            Camera cam = Camera.main;
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt;
            yield return null;   // let LateUpdate systems size themselves for the 16:9 target
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            cam.targetTexture = null;
            RenderTexture.active = null;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(rt);
            Object.Destroy(tex);
        }
    }
}
