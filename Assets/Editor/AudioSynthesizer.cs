using System;
using System.IO;
using DuneDrift.Audio;
using UnityEditor;
using UnityEngine;

namespace DuneDrift.EditorTools
{
    /// <summary>
    /// Renders DUNE DRIFT's placeholder audio from code into WAV assets, so every clip is original and
    /// royalty-free by construction. Each file is only written when missing, so replace any WAV with licensed
    /// audio (or assign different clips in Audio/AudioLibrary.asset) and it is kept.
    ///
    /// Music: 48 s seamless loop, 80 BPM, D dorian. Soft detuned pads (Dm9 – B♭maj7 – Fmaj7 – Cadd9), a warm
    /// bass, pentatonic plucks with a dotted-eighth echo, and a soft shaker in the second half.
    /// </summary>
    public static class AudioSynthesizer
    {
        public const string Root = "Assets/Audio";
        public const string LibraryPath = Root + "/AudioLibrary.asset";
        private const int Rate = 32000;

        public static AudioLibrary EnsureLibrary()
        {
            EnsureFolder(Root); EnsureFolder(Root + "/Music"); EnsureFolder(Root + "/Ambience"); EnsureFolder(Root + "/SFX");

            AudioClip music = Clip(Root + "/Music/DesertDrift_Loop.wav", Music, ImportKind.Music);
            AudioClip sand = Clip(Root + "/Ambience/Sand_Loop.wav", () => NoiseLoop(4f, 1400f, 0.35f, 3.1f, 11), ImportKind.Ambience);
            AudioClip wind = Clip(Root + "/Ambience/Wind_Loop.wav", () => NoiseLoop(8f, 380f, 0.6f, 0.23f, 23), ImportKind.Ambience);
            AudioClip jump = Clip(Root + "/SFX/Jump.wav", Jump, ImportKind.Sfx);
            AudioClip land = Clip(Root + "/SFX/Land.wav", Land, ImportKind.Sfx);
            AudioClip coin = Clip(Root + "/SFX/Coin.wav", Coin, ImportKind.Sfx);
            AudioClip trick = Clip(Root + "/SFX/Trick.wav", Trick, ImportKind.Sfx);
            AudioClip crash = Clip(Root + "/SFX/Crash.wav", Crash, ImportKind.Sfx);
            AudioClip button = Clip(Root + "/SFX/Button.wav", Button, ImportKind.Sfx);

            var lib = AssetDatabase.LoadAssetAtPath<AudioLibrary>(LibraryPath);
            bool created = lib == null;
            if (created) lib = ScriptableObject.CreateInstance<AudioLibrary>();
            // Only fill empty (or missing) slots, so clips the user assigned are never replaced.
            lib.music = lib.music != null ? lib.music : music;
            lib.sandAmbience = lib.sandAmbience != null ? lib.sandAmbience : sand;
            lib.windAmbience = lib.windAmbience != null ? lib.windAmbience : wind;
            lib.jump = lib.jump != null ? lib.jump : jump;
            lib.land = lib.land != null ? lib.land : land;
            lib.coin = lib.coin != null ? lib.coin : coin;
            lib.trick = lib.trick != null ? lib.trick : trick;
            lib.crash = lib.crash != null ? lib.crash : crash;
            lib.button = lib.button != null ? lib.button : button;
            if (created) AssetDatabase.CreateAsset(lib, LibraryPath);
            else EditorUtility.SetDirty(lib);
            return lib;
        }

        // ================================================================== clips

        private static float[] Music()
        {
            const float bpm = 80f, beat = 60f / bpm, bar = beat * 4f;
            const int bars = 16;
            float length = bars * bar;               // 48 s
            float tail = 5f;
            var buf = new float[(int)((length + tail) * Rate)];

            // Chords (MIDI): 2 bars each, repeated.
            int[][] chords =
            {
                new[] { 50, 57, 60, 64, 65 },             // Dm9:    D3 A3 C4 E4 F4
                new[] { 46, 53, 57, 62, 65 },             // B♭maj7: B♭2 F3 A3 D4 F4
                new[] { 53, 57, 60, 64, 67 },             // Fmaj7(add9-ish): F3 A3 C4 E4 G4
                new[] { 48, 55, 62, 64, 67 },             // Cadd9: C3 G3 D4 E4 G4
            };
            int[] roots = { 38, 34, 41, 36 };

            for (int c = 0; c < 8; c++)
            {
                int[] chord = chords[c % 4];
                float start = c * 2f * bar;
                foreach (int note in chord) Pad(buf, Midi(note), start, 2f * bar + 1.5f, 0.055f);
                for (int b = 0; b < 2; b++) Bass(buf, Midi(roots[c % 4]), start + b * bar, 0.16f);
            }

            // Pentatonic plucks (D minor pentatonic), deterministic pattern; busier in the second half.
            int[] scale = { 62, 65, 67, 69, 72, 74, 77, 79 };
            var rnd = new System.Random(4242);
            for (int step = 0; step < bars * 8; step++)
            {
                int barIndex = step / 8;
                float density = barIndex < 4 ? 0.18f : barIndex < 8 ? 0.32f : 0.45f;
                if (step % 8 == 0 || rnd.NextDouble() < density)
                {
                    int n = scale[rnd.Next(scale.Length)];
                    float t = step * beat * 0.5f;
                    float vel = step % 2 == 0 ? 0.11f : 0.075f;
                    Pluck(buf, Midi(n), t, vel);
                    Pluck(buf, Midi(n), t + beat * 0.75f, vel * 0.38f);        // dotted-eighth echo
                    Pluck(buf, Midi(n), t + beat * 1.5f, vel * 0.15f);
                }
            }

            // Soft shaker on off-beats in bars 5–16.
            var noise = new Noise(99);
            for (int step = 32; step < bars * 8; step++)
            {
                if (step % 2 == 0) continue;
                int s0 = (int)(step * beat * 0.5f * Rate);
                float hp = 0f, prev = 0f;
                for (int i = 0; i < (int)(0.07f * Rate) && s0 + i < buf.Length; i++)
                {
                    float x = noise.Next();
                    hp = 0.85f * (hp + x - prev); prev = x;           // crude high-pass
                    buf[s0 + i] += hp * 0.02f * Mathf.Exp(-i / (0.018f * Rate));
                }
            }

            return WrapLoop(buf, (int)(length * Rate));
        }

        private static float[] NoiseLoop(float seconds, float cutoff, float flutterDepth, float flutterHz, int seed)
        {
            int n = (int)(seconds * Rate), fade = (int)(0.6f * Rate);
            var buf = new float[n + fade];
            var noise = new Noise(seed);
            float lp1 = 0f, lp2 = 0f, a = OnePole(cutoff);
            for (int i = 0; i < buf.Length; i++)
            {
                lp1 += a * (noise.Next() - lp1);
                lp2 += a * (lp1 - lp2);
                float t = i / (float)Rate;
                float flutter = 1f - flutterDepth * 0.5f * (1f + Mathf.Sin(2f * Mathf.PI * flutterHz * t + Mathf.Sin(t * 0.7f) * 2f));
                buf[i] = lp2 * flutter;
            }
            // Crossfade the tail into the head for a seamless loop.
            var loop = new float[n];
            Array.Copy(buf, loop, n);
            for (int i = 0; i < fade; i++)
            {
                float w = i / (float)fade;
                loop[i] = loop[i] * w + buf[n + i] * (1f - w);
            }
            return Normalize(loop, 0.7f);
        }

        private static float[] Jump()
        {
            var b = new float[(int)(0.28f * Rate)];
            var noise = new Noise(5);
            float lp = 0f;
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Rate, k = t / 0.28f;
                lp += OnePole(Mathf.Lerp(500f, 2600f, k)) * (noise.Next() - lp);           // rising whoosh
                float whoosh = lp * Mathf.Sin(Mathf.PI * Mathf.Min(1f, k * 1.3f)) * 0.8f;
                float thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(140f, 230f, k) * t) * Mathf.Exp(-t * 28f) * 0.6f;
                b[i] = whoosh + thump;
            }
            return Normalize(b, 0.8f);
        }

        private static float[] Land()
        {
            var b = new float[(int)(0.35f * Rate)];
            var noise = new Noise(6);
            float lp = 0f;
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Rate;
                lp += OnePole(900f) * (noise.Next() - lp);
                b[i] = Mathf.Sin(2f * Mathf.PI * 85f * t) * Mathf.Exp(-t * 18f) * 0.9f + lp * Mathf.Exp(-t * 14f) * 1.4f;
            }
            return Normalize(b, 0.85f);
        }

        private static float[] Coin()
        {
            var b = new float[(int)(0.4f * Rate)];
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Rate;
                float f = t < 0.06f ? 1318.5f : 1975.5f;                                     // E6 → B6
                float env = t < 0.06f ? Mathf.Exp(-t * 20f) : Mathf.Exp(-(t - 0.06f) * 9f);
                b[i] = (Mathf.Sin(2f * Mathf.PI * f * t) + 0.25f * Mathf.Sin(4f * Mathf.PI * f * t)) * env * Mathf.Min(1f, t * 400f);
            }
            return Normalize(b, 0.7f);
        }

        private static float[] Trick()
        {
            var b = new float[(int)(0.9f * Rate)];
            int[] notes = { 74, 79, 83, 86 };                                                   // D5 G5 B5 D6
            for (int n = 0; n < notes.Length; n++) Pluck(b, Midi(notes[n]), n * 0.075f, 0.5f, 0.5f);
            return Normalize(b, 0.75f);
        }

        private static float[] Crash()
        {
            var b = new float[(int)(0.9f * Rate)];
            var noise = new Noise(7);
            float lp = 0f;
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Rate;
                lp += OnePole(Mathf.Lerp(2200f, 400f, t / 0.9f)) * (noise.Next() - lp);
                float crunch = lp * Mathf.Exp(-t * 4.5f) * 1.6f;
                float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(70f, 45f, t) * t) * Mathf.Exp(-t * 7f);
                float rattle = t > 0.12f && t < 0.3f ? noise.Next() * 0.25f * Mathf.Exp(-(t - 0.12f) * 20f) : 0f;
                b[i] = crunch + thud + rattle;
            }
            return Normalize(b, 0.9f);
        }

        private static float[] Button()
        {
            var b = new float[(int)(0.09f * Rate)];
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Rate;
                b[i] = Mathf.Sin(2f * Mathf.PI * 740f * t) * Mathf.Exp(-t * 55f) * Mathf.Min(1f, t * 2000f)
                     + Mathf.Sin(2f * Mathf.PI * 1480f * t) * Mathf.Exp(-t * 90f) * 0.3f;
            }
            return Normalize(b, 0.6f);
        }

        // ================================================================== instruments

        private static void Pad(float[] buf, float freq, float start, float duration, float gain)
        {
            int s0 = (int)(start * Rate), n = (int)(duration * Rate);
            const float attack = 1.6f, release = 1.8f;
            for (int i = 0; i < n && s0 + i < buf.Length; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Min(1f, t / attack) * Mathf.Clamp01((duration - t) / release);
                env = env * env * (3f - 2f * env);
                float tt = (start + t);
                float v = Mathf.Sin(2f * Mathf.PI * freq * 1.0017f * tt) + Mathf.Sin(2f * Mathf.PI * freq * 0.9983f * tt)
                        + 0.18f * Mathf.Sin(2f * Mathf.PI * freq * 2f * tt);
                buf[s0 + i] += v * env * gain;
            }
        }

        private static void Bass(float[] buf, float freq, float start, float gain)
        {
            int s0 = (int)(start * Rate), n = (int)(3.2f * Rate);
            for (int i = 0; i < n && s0 + i < buf.Length; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Min(1f, t * 30f) * Mathf.Exp(-t * 1.1f);
                buf[s0 + i] += (Mathf.Sin(2f * Mathf.PI * freq * t) + 0.3f * Mathf.Sin(4f * Mathf.PI * freq * t)) * env * gain;
            }
        }

        private static void Pluck(float[] buf, float freq, float start, float gain, float decay = 0.9f)
        {
            int s0 = (int)(start * Rate), n = (int)(decay * 3f * Rate);
            for (int i = 0; i < n && s0 + i < buf.Length; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Min(1f, t * 300f) * Mathf.Exp(-t * 3f / decay);
                buf[s0 + i] += (Mathf.Sin(2f * Mathf.PI * freq * t) + 0.35f * Mathf.Sin(4f * Mathf.PI * freq * t) * Mathf.Exp(-t * 6f)) * env * gain;
            }
        }

        // ================================================================== helpers

        private static float Midi(int note) => 440f * Mathf.Pow(2f, (note - 69) / 12f);
        private static float OnePole(float cutoff) => 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / Rate);

        /// <summary>Folds everything past <paramref name="loopLength"/> back onto the start: a seamless loop.</summary>
        private static float[] WrapLoop(float[] buf, int loopLength)
        {
            var loop = new float[loopLength];
            Array.Copy(buf, loop, loopLength);
            for (int i = loopLength; i < buf.Length; i++) loop[(i - loopLength) % loopLength] += buf[i];
            return Normalize(loop, 0.85f);
        }

        private static void FadeOut(float[] b, float seconds)
        {
            int n = Mathf.Min(b.Length, (int)(seconds * Rate));
            for (int i = 0; i < n; i++) b[b.Length - 1 - i] *= i / (float)n;
        }

        private static float[] Normalize(float[] b, float peak)
        {
            float max = 1e-6f;
            foreach (float v in b) max = Mathf.Max(max, Mathf.Abs(v));
            float k = peak / max;
            for (int i = 0; i < b.Length; i++) b[i] *= k;
            return b;
        }

        private sealed class Noise
        {
            private uint s;
            public Noise(int seed) { s = (uint)seed * 2654435761u + 1u; }
            public float Next()
            {
                s ^= s << 13; s ^= s >> 17; s ^= s << 5;
                return (s & 0xFFFFFF) / 8388608f - 1f;
            }
        }

        private enum ImportKind { Music, Ambience, Sfx }

        private static AudioClip Clip(string path, Func<float[]> render, ImportKind kind)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (existing != null) return existing;

            float[] samples = render();
            if (kind == ImportKind.Sfx) FadeOut(samples, 0.02f);   // one-shots must end at zero (no click)
            WriteWav(path, samples);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            importer.forceToMono = true;
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            switch (kind)
            {
                case ImportKind.Music:
                    settings.loadType = AudioClipLoadType.Streaming;
                    settings.compressionFormat = AudioCompressionFormat.Vorbis;
                    settings.quality = 0.55f;
                    break;
                case ImportKind.Ambience:
                    settings.loadType = AudioClipLoadType.CompressedInMemory;
                    settings.compressionFormat = AudioCompressionFormat.Vorbis;
                    settings.quality = 0.5f;
                    break;
                default:
                    settings.loadType = AudioClipLoadType.DecompressOnLoad;
                    settings.compressionFormat = AudioCompressionFormat.ADPCM;
                    break;
            }
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path) ?? throw new InvalidOperationException($"Failed to import {path}");
        }

        private static void WriteWav(string path, float[] samples)
        {
            using var fs = new FileStream(path, FileMode.Create);
            using var w = new BinaryWriter(fs);
            int dataBytes = samples.Length * 2;
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + dataBytes);
            w.Write(new[] { 'W', 'A', 'V', 'E' }); w.Write(new[] { 'f', 'm', 't', ' ' });
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(dataBytes);
            foreach (float s in samples) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * 32767f), -32768, 32767));
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            AssetDatabase.CreateFolder(Path.GetDirectoryName(path)!.Replace('\\', '/'), Path.GetFileName(path));
        }
    }
}
