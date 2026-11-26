using System;
using UnityEngine;

namespace DuneDrift.Core
{
    /// <summary>Player-facing settings, persisted in PlayerPrefs. Read by audio, camera and UI.</summary>
    public static class GameSettings
    {
        private const string MusicKey = "DuneDrift.Settings.Music";
        private const string SfxKey = "DuneDrift.Settings.Sfx";
        private const string ShakeKey = "DuneDrift.Settings.Shake";
        private const string TutorialKey = "DuneDrift.TutorialDone";

        public static event Action Changed;

        /// <summary>Tests switch this off: values then live in memory only and never touch the player's prefs.</summary>
        public static bool PersistenceEnabled { get; set; } = true;
        private static readonly System.Collections.Generic.Dictionary<string, bool> memory = new System.Collections.Generic.Dictionary<string, bool>();

        public static bool MusicOn { get => Get(MusicKey, true); set => Set(MusicKey, value); }
        public static bool SoundOn { get => Get(SfxKey, true); set => Set(SfxKey, value); }
        public static bool CameraShakeOn { get => Get(ShakeKey, true); set => Set(ShakeKey, value); }
        /// <summary>True once the player has landed a backflip (hides first-run hints).</summary>
        public static bool TutorialDone { get => Get(TutorialKey, false); set => Set(TutorialKey, value); }

        private static bool Get(string key, bool fallback)
        {
            if (!PersistenceEnabled) return memory.TryGetValue(key, out bool v) ? v : fallback;
            return PlayerPrefs.GetInt(key, fallback ? 1 : 0) == 1;
        }

        private static void Set(string key, bool value)
        {
            if (!PersistenceEnabled) memory[key] = value;
            else
            {
                PlayerPrefs.SetInt(key, value ? 1 : 0);
                PlayerPrefs.Save();
            }
            Changed?.Invoke();
        }

        /// <summary>Clears in-memory (non-persistent) values; used by tests between runs.</summary>
        public static void ResetMemory() => memory.Clear();
    }
}
