using UnityEngine;

namespace DuneDrift.Audio
{
    /// <summary>
    /// All audio slots in one asset. The shipped clips are original, procedurally synthesised placeholders
    /// (Editor/AudioSynthesizer.cs). Drop licensed or royalty-free replacements into any slot: nothing else
    /// needs to change. Empty slots are simply silent.
    /// </summary>
    [CreateAssetMenu(fileName = "AudioLibrary", menuName = "Dune Drift/Audio Library")]
    public sealed class AudioLibrary : ScriptableObject
    {
        [Header("Loops")]
        public AudioClip music;
        public AudioClip sandAmbience;
        public AudioClip windAmbience;

        [Header("Gameplay SFX")]
        public AudioClip jump;
        public AudioClip land;
        public AudioClip coin;
        public AudioClip trick;
        public AudioClip crash;

        [Header("UI")]
        public AudioClip button;

        [Header("Mix")]
        [Range(0f, 1f)] public float musicVolume = 0.5f;
        [Range(0f, 1f)] public float sfxVolume = 0.85f;
        [Range(0f, 1f)] public float sandVolume = 0.35f;
        [Range(0f, 1f)] public float windVolume = 0.25f;
    }
}
