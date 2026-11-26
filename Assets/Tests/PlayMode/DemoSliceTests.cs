using System.Collections;
using System.Collections.Generic;
using DuneDrift.Audio;
using DuneDrift.Core;
using DuneDrift.Gameplay;
using DuneDrift.Player;
using DuneDrift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DuneDrift.Tests
{
    /// <summary>
    /// Vertical-slice checks: fair obstacles, coin integrity, difficulty, the full menu → run → game over →
    /// retry/menu loop through the real UI buttons, UI layout and audio hooks. Any Debug.LogError during these
    /// tests fails them (Unity Test Framework default), which doubles as the "no console errors" check.
    /// </summary>
    public class DemoSliceTests
    {
        [TearDown]
        public void Restore() => Time.timeScale = 1f;

        private static CourseDirector Course => Object.FindAnyObjectByType<CourseDirector>();
        private static GameUIController UI => Object.FindAnyObjectByType<GameUIController>();

        /// <summary>A simple autopilot that only jumps (no flips) when an obstacle is ~0.25 s ahead.</summary>
        private static IEnumerator Autopilot(float seconds, System.Action<int> onObstaclesPassed = null)
        {
            var p = TestScene.Player;
            var seen = new HashSet<int>();   // by position: obstacle objects are pooled and reused
            float t = 0f;
            while (t < seconds && !p.IsCrashed)
            {
                yield return new WaitForFixedUpdate();
                t += Time.fixedDeltaTime;
                float x = p.transform.position.x, vx = Mathf.Max(p.Velocity.x, 1f);
                foreach (Obstacle o in Course.ActiveObstacles)
                {
                    if (o.EndX < x) { seen.Add(Mathf.RoundToInt(o.StartX * 10f)); continue; }
                    float timeTo = (o.StartX - x) / vx;
                    if (p.IsGrounded && timeTo > 0f && timeTo < 0.26f) p.RequestJump();
                }
            }
            onObstaclesPassed?.Invoke(seen.Count);
        }

        [UnityTest]
        public IEnumerator Obstacles_AreAlwaysAvoidable_AutopilotSurvives([Values(4242, 7, 31337)] int seed)
        {
            yield return TestScene.Load(seed, obstacles: true);
            TestScene.Game.StartRun();
            Time.timeScale = 4f;
            int passed = 0;
            yield return Autopilot(95f, n => passed = n);
            Time.timeScale = 1f;

            var p = TestScene.Player;
            Debug.Log($"[T] seed {seed}: {TestScene.Game.Distance:0} m, obstacles passed {passed}, spawned {Course.ObstaclesSpawned}, coins {TestScene.Score.Coins}");
            Assert.IsFalse(p.IsCrashed, $"Autopilot crashed at {TestScene.Game.Distance:0} m ({TestScene.Game.LastCrashReason}): an obstacle was unavoidable");
            Assert.Greater(passed, 12, "The course actually contained obstacles");
            Assert.Greater(TestScene.Score.Coins, 15, "Coins were collected along the way");
        }

        [UnityTest]
        public IEnumerator Obstacles_RespectOpeningAndSpacing()
        {
            yield return TestScene.Load(99, obstacles: true);
            TestScene.Game.StartRun();
            Time.timeScale = 4f;
            var xs = new SortedSet<float>();
            float t = 0f;
            while (t < 60f)
            {
                yield return Autopilot(1f);
                t += 1f;
                foreach (Obstacle o in Course.ActiveObstacles) xs.Add(Mathf.Round(o.StartX * 10f) / 10f);
                if (TestScene.Player.IsCrashed) break;
            }
            Time.timeScale = 1f;
            Assert.IsNotEmpty(xs);

            var list = new List<float>(xs);
            Assert.GreaterOrEqual(list[0], 130f, "Opening stretch is obstacle-free");
            // Group obstacles closer than 4 m (clusters), then require generous gaps between groups.
            float minGroupGap = float.MaxValue, groupEnd = list[0];
            for (int i = 1; i < list.Count; i++)
            {
                float gap = list[i] - groupEnd;
                if (gap > 4f) minGroupGap = Mathf.Min(minGroupGap, gap);
                groupEnd = list[i];
            }
            Debug.Log($"[T] obstacles {list.Count}, first at {list[0]:0}, min group gap {minGroupGap:0.0}");
            Assert.GreaterOrEqual(minGroupGap, 18f, "Groups are spaced for landing, recovering and jumping again");
        }

        [UnityTest]
        public IEnumerator Coins_AreAboveSand_AndScoreExactlyOnce()
        {
            yield return TestScene.Load(4242);
            yield return null;
            var terrain = TestScene.Terrain;
            Assert.Greater(Course.ActiveCoins.Count, 5, "Coins are placed from the start");
            foreach (Coin c in Course.ActiveCoins)
            {
                Vector3 pos = c.transform.position;
                Assert.GreaterOrEqual(pos.y - terrain.GetHeight(pos.x), 0.55f, "Coin buried in the sand");
            }

            // Fire the trigger repeatedly with every player collider: one coin, one point.
            Coin coin = Course.ActiveCoins[0];
            int coinsBefore = TestScene.Score.Coins, scoreBefore = TestScene.Score.Score;
            foreach (Collider2D col in TestScene.Player.GetComponentsInChildren<Collider2D>())
            {
                coin.SendMessage("OnTriggerEnter2D", col);
                coin.SendMessage("OnTriggerEnter2D", col);
            }
            Assert.AreEqual(coinsBefore + 1, TestScene.Score.Coins, "Coin counted exactly once");
            Assert.AreEqual(scoreBefore + TestScene.Score.CoinValue, TestScene.Score.Score);
            Assert.IsTrue(coin.Collected);

            // Riding collects coins naturally.
            TestScene.Game.StartRun();
            yield return new WaitForSeconds(6f);
            Assert.Greater(TestScene.Score.Coins, coinsBefore + 3, "Ground trails are collected just by riding");
        }

        [UnityTest]
        public IEnumerator HittingObstacle_Crashes_ThenGameOver_ThenRetryAndMenuLoop()
        {
            yield return TestScene.Load(7, obstacles: true);
            var ui = UI;
            Assert.IsTrue(ui.MenuScreen.gameObject.activeSelf, "Main menu shows first");
            Assert.IsFalse(ui.HudScreen.gameObject.activeSelf);

            ui.PlayButton.onClick.Invoke();
            Assert.AreEqual(GameState.Playing, TestScene.Game.State);
            yield return null;
            Assert.IsTrue(ui.HudScreen.gameObject.activeSelf, "HUD shows while riding");

            // Never jump: the rider must eventually hit an obstacle.
            Time.timeScale = 4f;
            yield return TestScene.WaitFixed(() => TestScene.Player.IsCrashed, 60f);
            Time.timeScale = 1f;
            Assert.AreEqual(CrashReason.HitObstacle, TestScene.Game.LastCrashReason);
            Assert.AreEqual(GameState.Crashed, TestScene.Game.State);

            yield return new WaitForSeconds(2.2f);
            Assert.AreEqual(GameState.GameOver, TestScene.Game.State);
            Assert.IsTrue(ui.GameOverScreen.gameObject.activeSelf, "Game Over screen shows");
            Assert.AreEqual(TestScene.Score.Score.ToString("N0"), ui.GameOverScoreText.text, "Final score shown");
            Assert.AreEqual(TestScene.Score.BestScore.ToString("N0"), ui.GameOverBestText.text, "Best score shown");
            Assert.GreaterOrEqual(TestScene.Score.BestScore, TestScene.Score.Score, "Best includes this run");
            Assert.IsTrue(ui.NewBestBadge.gameObject.activeSelf, "First run in a fresh session is a new best");

            ui.RetryButton.onClick.Invoke();
            yield return null;
            yield return null;
            Assert.AreEqual(GameState.Playing, GameManager.Instance.State, "Retry starts a fresh run");
            Assert.AreEqual(0, GameManager.Instance.Score.Coins);
            Assert.IsFalse(GameManager.Instance.Player.IsCrashed);

            UI.PauseButton.onClick.Invoke();
            Assert.AreEqual(GameState.Paused, GameManager.Instance.State);
            yield return null;
            Assert.IsTrue(UI.PauseScreen.gameObject.activeSelf);
            UI.PauseMenuButton.onClick.Invoke();
            yield return null;
            yield return null;
            Assert.AreEqual(GameState.Ready, GameManager.Instance.State, "Main Menu returns to the title screen");
            Assert.AreEqual(1f, Time.timeScale, "Time is never left frozen");
            Assert.IsTrue(UI.MenuScreen.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator PauseMenu_ResumeAndRestart_Work()
        {
            yield return TestScene.Load(4242);
            var ui = UI;
            ui.PlayButton.onClick.Invoke();
            yield return new WaitForSeconds(1f);
            ui.PauseButton.onClick.Invoke();
            Assert.AreEqual(0f, Time.timeScale);
            ui.ResumeButton.onClick.Invoke();
            Assert.AreEqual(GameState.Playing, TestScene.Game.State);
            Assert.AreEqual(1f, Time.timeScale);
            yield return new WaitForSeconds(0.5f);
            ui.PauseButton.onClick.Invoke();
            ui.RestartButton.onClick.Invoke();
            yield return null;
            yield return null;
            Assert.AreEqual(GameState.Playing, GameManager.Instance.State);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.Less(GameManager.Instance.Distance, 3f, "Restarted from the beginning");
        }

        [UnityTest]
        public IEnumerator UI_FitsOnScreen_AndControlsDoNotOverlap()
        {
            yield return TestScene.Load(4242);
            var ui = UI;
            var canvas = ui.GetComponent<Canvas>();
            Camera cam = canvas.worldCamera;
            Rect screen = new Rect(0, 0, Screen.width, Screen.height);

            IEnumerator CheckScreen(CanvasGroup g, string name)
            {
                yield return null;
                Canvas.ForceUpdateCanvases();
                foreach (RectTransform rt in g.GetComponentsInChildren<RectTransform>(false))
                {
                    if (rt.GetComponent<UnityEngine.UI.Graphic>() == null || rt.name == "Dim" || rt.name == "Vignette" || rt.name == "FloatingText" || rt.name.StartsWith("Float")) continue;
                    var corners = new Vector3[4];
                    rt.GetWorldCorners(corners);
                    foreach (Vector3 c in corners)
                    {
                        Vector2 s = RectTransformUtility.WorldToScreenPoint(cam, c);
                        Assert.IsTrue(s.x >= -1f && s.x <= screen.width + 1f && s.y >= -1f && s.y <= screen.height + 1f,
                                      $"{name}/{rt.name} is outside the screen ({s}) at {Screen.width}x{Screen.height}");
                    }
                }
            }

            yield return CheckScreen(ui.MenuScreen, "Menu");
            ui.SettingsButton.onClick.Invoke();
            yield return CheckScreen(ui.SettingsScreen, "Settings");
            ui.SettingsScreen.GetComponentInChildren<UnityEngine.UI.Button>().onClick.Invoke();   // first toggle (music)
            Assert.IsFalse(GameSettings.MusicOn, "Settings toggles work");

            TestScene.Game.StartRun();
            yield return CheckScreen(ui.HudScreen, "HUD");
            Rect PauseRect() => ScreenRect((RectTransform)ui.PauseButton.transform, cam);
            Rect CoinsRect() => ScreenRect((RectTransform)ui.CoinText.transform.parent, cam);
            Rect ScoreRect() => ScreenRect((RectTransform)ui.ScoreText.transform, cam);
            Assert.IsFalse(PauseRect().Overlaps(CoinsRect()), "Pause button overlaps the coin counter");
            Assert.IsFalse(PauseRect().Overlaps(ScoreRect()), "Pause button overlaps the score");

            TestScene.Game.Pause();
            yield return CheckScreen(ui.PauseScreen, "Pause");
            TestScene.Game.Resume();
            TestScene.Player.Crash(CrashReason.BadLanding);
            yield return new WaitForSeconds(2.2f);
            yield return CheckScreen(ui.GameOverScreen, "GameOver");
        }

        private static Rect ScreenRect(RectTransform rt, Camera cam)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, c[0]), b = RectTransformUtility.WorldToScreenPoint(cam, c[2]);
            return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
        }

        [UnityTest]
        public IEnumerator PressOnButton_DoesNotJump_ButTapElsewhereStarts()
        {
            yield return TestScene.Load(4242);
            var ui = UI;
            Canvas.ForceUpdateCanvases();
            Vector2 playCenter = RectTransformUtility.WorldToScreenPoint(ui.GetComponent<Canvas>().worldCamera, ui.PlayButton.transform.position);
            Assert.IsTrue(ui.IsPointerOverUI(playCenter), "Play button blocks gameplay input");
            Assert.IsFalse(ui.IsPointerOverUI(new Vector2(Screen.width * 0.85f, Screen.height * 0.5f)), "Open desert does not");
        }

        [UnityTest]
        public IEnumerator Difficulty_RampsSpeed_AndAudioReactsToEvents()
        {
            yield return TestScene.Load(4242);
            var difficulty = Object.FindAnyObjectByType<DifficultyDirector>();
            Assert.AreEqual(0f, difficulty.DifficultyAt(50f), 1e-4f, "Calm opening");
            Assert.Greater(difficulty.TargetSpeedAt(1000f), difficulty.TargetSpeedAt(100f) + 2f, "Faster later");
            Assert.AreEqual(1f, difficulty.DifficultyAt(5000f), 1e-4f);

            var audio = AudioManager.Instance;
            Assert.IsNotNull(audio);
            AudioLibrary lib = audio.Library;
            foreach (AudioClip clip in new[] { lib.music, lib.sandAmbience, lib.windAmbience, lib.jump, lib.land, lib.coin, lib.trick, lib.crash, lib.button })
                Assert.IsNotNull(clip, "Every audio slot is filled");

            TestScene.Game.StartRun();
            yield return TestScene.WaitUntilGrounded(2f);
            int before = audio.SfxPlayed;
            TestScene.Player.RequestJump();
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.AreEqual("Jump", audio.LastSfx);
            yield return TestScene.WaitFixed(() => TestScene.Score.Coins > 0, 6f);
            Assert.Greater(audio.SfxPlayed, before, "SFX played for gameplay events");
            audio.PlayButton();
            Assert.AreEqual("Button", audio.LastSfx);
        }
    }
}
