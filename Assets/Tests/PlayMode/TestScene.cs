using System.Collections;
using DuneDrift.Core;
using DuneDrift.Gameplay;
using DuneDrift.Player;
using DuneDrift.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DuneDrift.Tests
{
    /// <summary>Shared helpers for scene-level tests.</summary>
    public static class TestScene
    {
        public const string Name = "Gameplay";

        /// <summary>Loads the Gameplay scene with a fixed terrain seed. Obstacles are off unless requested,
        /// so physics/visual tests stay deterministic; course tests opt in.</summary>
        public static IEnumerator Load(int seed, bool obstacles = false)
        {
            Time.timeScale = 1f;
            ScoreSystem.PersistenceEnabled = false;
            GameSettings.PersistenceEnabled = false;
            GameSettings.ResetMemory();
            CourseDirector.ObstaclesEnabledOverride = obstacles;
            TerrainGenerator.SeedOverride = seed;
            yield return SceneManager.LoadSceneAsync(Name, LoadSceneMode.Single);
            yield return null;
            yield return new WaitForFixedUpdate();
        }

        public static GameManager Game => GameManager.Instance;
        public static PlayerController Player => GameManager.Instance.Player;
        public static TerrainGenerator Terrain => GameManager.Instance.Terrain;
        public static ScoreSystem Score => GameManager.Instance.Score;

        public static IEnumerator WaitUntilGrounded(float timeout)
        {
            float t = 0f;
            yield return new WaitForFixedUpdate();
            while (!Player.IsGrounded && t < timeout)
            {
                yield return new WaitForFixedUpdate();
                t += Time.fixedDeltaTime;
            }
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
        }

        /// <summary>Waits (in physics steps) until the condition holds or timeout elapses.</summary>
        public static IEnumerator WaitFixed(System.Func<bool> until, float timeout)
        {
            float t = 0f;
            while (!until() && t < timeout)
            {
                yield return new WaitForFixedUpdate();
                t += Time.fixedDeltaTime;
            }
        }
    }
}
