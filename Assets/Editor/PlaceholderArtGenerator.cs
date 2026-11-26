using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DuneDrift.EditorTools
{
    /// <summary>
    /// Procedurally paints original placeholder sprites (rider, sandboard, sky gradient) and imports
    /// them as Sprites. Existing files are never overwritten, so replacing a PNG with real art is safe:
    /// the scene builder will simply use whatever is at the path.
    /// </summary>
    public static class PlaceholderArtGenerator
    {
        public const string SpriteFolder = "Assets/Art/Sprites";
        public const string RiderPath = SpriteFolder + "/Rider_Placeholder.png";
        public const string BoardPath = SpriteFolder + "/Sandboard.png";
        public const string SkyPath = SpriteFolder + "/SkyGradient.png";

        public const float RiderPixelsPerUnit = 160f;
        public const float BoardPixelsPerUnit = 160f;

        public static Sprite GetOrCreateRider() =>
            GetOrCreate(RiderPath, 96, 160, PaintRider, RiderPixelsPerUnit, new Vector2(0.5f, 0f), FilterMode.Bilinear);

        public static Sprite GetOrCreateBoard() =>
            GetOrCreate(BoardPath, 192, 32, PaintBoard, BoardPixelsPerUnit, new Vector2(0.5f, 0.5f), FilterMode.Bilinear);

        public static Sprite GetOrCreateSky() =>
            GetOrCreate(SkyPath, 8, 256, PaintSky, 256f, new Vector2(0.5f, 0.5f), FilterMode.Bilinear);

        // ------------------------------------------------------------------ painting

        private static readonly Color Cloth = new Color(0.20f, 0.27f, 0.42f);
        private static readonly Color Trousers = new Color(0.16f, 0.15f, 0.26f);
        private static readonly Color Skin = new Color(0.93f, 0.78f, 0.62f);
        private static readonly Color Scarf = new Color(0.84f, 0.26f, 0.22f);
        private static readonly Color Goggles = new Color(0.12f, 0.12f, 0.16f);

        private static void PaintRider(Color[] px, int w, int h)
        {
            // Legs (knees slightly bent), torso, arms out for balance, head, goggles, scarf.
            Capsule(px, w, h, new Vector2(34, 8), new Vector2(42, 60), 8, Trousers);
            Capsule(px, w, h, new Vector2(62, 8), new Vector2(54, 60), 8, Trousers);
            RoundedBox(px, w, h, new Vector2(48, 84), new Vector2(17, 27), 10, Cloth);
            Capsule(px, w, h, new Vector2(38, 102), new Vector2(14, 84), 6, Cloth);
            Capsule(px, w, h, new Vector2(58, 102), new Vector2(84, 90), 6, Cloth);
            Circle(px, w, h, new Vector2(48, 132), 15, Skin);
            RoundedBox(px, w, h, new Vector2(52, 134), new Vector2(12, 3.5f), 3, Goggles);
            Capsule(px, w, h, new Vector2(38, 116), new Vector2(60, 116), 5, Scarf);
            Capsule(px, w, h, new Vector2(38, 117), new Vector2(8, 126), 4, Scarf);
        }

        private static void PaintBoard(Color[] px, int w, int h)
        {
            RoundedBox(px, w, h, new Vector2(96, 13), new Vector2(92, 9), 9, new Color(0.36f, 0.22f, 0.16f));
            RoundedBox(px, w, h, new Vector2(96, 18), new Vector2(84, 2.5f), 2.5f, new Color(0.96f, 0.64f, 0.36f));
        }

        private static void PaintSky(Color[] px, int w, int h)
        {
            Color bottom = new Color(0.99f, 0.82f, 0.64f);
            Color middle = new Color(0.94f, 0.60f, 0.53f);
            Color top = new Color(0.38f, 0.34f, 0.56f);
            for (int y = 0; y < h; y++)
            {
                float t = y / (h - 1f);
                Color c = t < 0.45f ? Color.Lerp(bottom, middle, t / 0.45f) : Color.Lerp(middle, top, (t - 0.45f) / 0.55f);
                for (int x = 0; x < w; x++) px[y * w + x] = c;
            }
        }

        // Signed-distance shape painters with 1px anti-aliasing, composited "over" existing pixels.
        private static void Circle(Color[] px, int w, int h, Vector2 c, float r, Color col) =>
            Paint(px, w, h, p => (p - c).magnitude - r, col);

        private static void Capsule(Color[] px, int w, int h, Vector2 a, Vector2 b, float r, Color col) =>
            Paint(px, w, h, p =>
            {
                Vector2 pa = p - a, ba = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
                return (pa - ba * t).magnitude - r;
            }, col);

        private static void RoundedBox(Color[] px, int w, int h, Vector2 c, Vector2 half, float r, Color col) =>
            Paint(px, w, h, p =>
            {
                Vector2 q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + Vector2.one * r;
                return new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - r;
            }, col);

        private static void Paint(Color[] px, int w, int h, Func<Vector2, float> sdf, Color col)
        {
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float a = Mathf.Clamp01(0.5f - sdf(new Vector2(x + 0.5f, y + 0.5f))) * col.a;
                if (a <= 0f) continue;
                int i = y * w + x;
                Color dst = px[i];
                float outA = a + dst.a * (1f - a);
                Color rgb = (col * a + dst * dst.a * (1f - a)) / Mathf.Max(outA, 1e-5f);
                px[i] = new Color(rgb.r, rgb.g, rgb.b, outA);
            }
        }

        // ------------------------------------------------------------------ import

        private static Sprite GetOrCreate(string path, int w, int h, Action<Color[], int, int> painter,
                                          float ppu, Vector2 pivot, FilterMode filter) =>
            GetOrCreateSprite(path, w, h, painter, ppu, pivot, filter, false);

        /// <summary>Paints and imports a sprite if no asset exists at <paramref name="path"/> yet.</summary>
        internal static Sprite GetOrCreateSprite(string path, int w, int h, Action<Color[], int, int> painter,
                                                 float ppu, Vector2 pivot, FilterMode filter, bool mipmaps, Vector4 border = default)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (existing != null) return existing;

            if (!File.Exists(path))
            {
                var pixels = new Color[w * h];
                painter(pixels, w, h);
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.SetPixels(pixels);
                tex.Apply();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = ppu;
            importer.mipmapEnabled = mipmaps;
            importer.alphaIsTransparency = true;
            importer.filterMode = filter;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = pivot;
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteBorder = border;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) throw new InvalidOperationException($"Failed to import sprite at {path}");
            return sprite;
        }
    }
}
