using System;
using System.Collections.Generic;
using UnityEngine;

namespace DuneDrift.EditorTools
{
    /// <summary>
    /// Original procedural artwork for DUNE DRIFT, painted with anti-aliased signed-distance shapes.
    ///
    /// Style rules: flat minimalist shapes; props and distant structures are WHITE two-tone silhouettes
    /// (1.0 = sun-facing face, ~0.8 = shaded face) so the runtime palette and 2D lighting colour them, which
    /// keeps every element in the same colour language as the sky. The rider is the exception: a fixed
    /// dark-plum silhouette with a teal cloak for contrast against warm sand.
    ///
    /// All files are only created when missing; replace any PNG with real art and it is kept.
    /// </summary>
    public static class ProceduralArt
    {
        public const string Root = "Assets/Art/Sprites";
        public const float CharacterPPU = 160f;

        // ================================================================== canvas

        /// <summary>Simple RGBA canvas with "over" compositing and erase.</summary>
        public sealed class Canvas
        {
            public readonly Color[] Px;
            public readonly int W, H;
            public Canvas(Color[] px, int w, int h) { Px = px; W = w; H = h; }

            public void Fill(Func<Vector2, float> sdf, Color col)
            {
                Bounds2(out int x0, out int y0, out int x1, out int y1);
                for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    float a = Mathf.Clamp01(0.5f - sdf(new Vector2(x + 0.5f, y + 0.5f))) * col.a;
                    if (a <= 0f) continue;
                    int i = y * W + x;
                    Color dst = Px[i];
                    float outA = a + dst.a * (1f - a);
                    Color rgb = (col * a + dst * dst.a * (1f - a)) / Mathf.Max(outA, 1e-5f);
                    Px[i] = new Color(rgb.r, rgb.g, rgb.b, outA);
                }
            }

            public void Erase(Func<Vector2, float> sdf)
            {
                for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float a = Mathf.Clamp01(0.5f - sdf(new Vector2(x + 0.5f, y + 0.5f)));
                    if (a <= 0f) continue;
                    int i = y * W + x;
                    Color c = Px[i];
                    c.a *= 1f - a;
                    Px[i] = c;
                }
            }

            private void Bounds2(out int x0, out int y0, out int x1, out int y1) { x0 = 0; y0 = 0; x1 = W; y1 = H; }

            // Shape helpers ------------------------------------------------------------
            public void Circle(Vector2 c, float r, Color col) => Fill(p => (p - c).magnitude - r, col);
            public void Ellipse(Vector2 c, Vector2 r, float degrees, Color col) => Fill(p => EllipseSdf(p, c, r, degrees), col);
            public void Capsule(Vector2 a, Vector2 b, float r, Color col) => Fill(p => CapsuleSdf(p, a, b, r), col);
            public void Box(float xMin, float yMin, float xMax, float yMax, Color col, float round = 0f) =>
                Fill(p => BoxSdf(p, new Vector2((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f), new Vector2((xMax - xMin) * 0.5f, (yMax - yMin) * 0.5f), round), col);
            public void Polygon(Color col, params Vector2[] pts) => Fill(p => PolygonSdf(p, pts), col);

            public void EraseCircle(Vector2 c, float r) => Erase(p => (p - c).magnitude - r);
            public void EraseBox(float xMin, float yMin, float xMax, float yMax) =>
                Erase(p => BoxSdf(p, new Vector2((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f), new Vector2((xMax - xMin) * 0.5f, (yMax - yMin) * 0.5f), 0f));
            public void ErasePolygon(params Vector2[] pts) => Erase(p => PolygonSdf(p, pts));
            /// <summary>Arched opening: a box with a semicircular top, open at the bottom.</summary>
            public void EraseArch(float cx, float halfWidth, float springHeight)
            {
                EraseBox(cx - halfWidth, -2f, cx + halfWidth, springHeight);
                EraseCircle(new Vector2(cx, springHeight), halfWidth);
            }
        }

        public static Vector2 V(float x, float y) => new Vector2(x, y);
        public static Color G(float v, float a = 1f) => new Color(v, v, v, a);

        public static float CapsuleSdf(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            Vector2 pa = p - a, ba = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-5f, Vector2.Dot(ba, ba)));
            return (pa - ba * t).magnitude - r;
        }

        public static float BoxSdf(Vector2 p, Vector2 c, Vector2 half, float r)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + Vector2.one * r;
            return new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - r;
        }

        public static float EllipseSdf(Vector2 p, Vector2 c, Vector2 r, float degrees)
        {
            float a = -degrees * Mathf.Deg2Rad;
            Vector2 d = p - c;
            d = new Vector2(d.x * Mathf.Cos(a) - d.y * Mathf.Sin(a), d.x * Mathf.Sin(a) + d.y * Mathf.Cos(a));
            float k = new Vector2(d.x / r.x, d.y / r.y).magnitude;
            return (k - 1f) * Mathf.Min(r.x, r.y);   // approximate but smooth enough for AA
        }

        public static float PolygonSdf(Vector2 p, Vector2[] v)
        {
            float d = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
            {
                Vector2 e = v[j] - v[i], w = p - v[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Mathf.Max(1e-5f, Vector2.Dot(e, e)));
                d = Mathf.Min(d, b.sqrMagnitude);
                if ((v[i].y > p.y) != (v[j].y > p.y) && p.x < (v[j].x - v[i].x) * (p.y - v[i].y) / (v[j].y - v[i].y) + v[i].x)
                    inside = !inside;
            }
            float dist = Mathf.Sqrt(d);
            return inside ? -dist : dist;
        }

        private static Sprite Make(string relPath, int w, int h, Action<Canvas> paint, float ppu, Vector2 pivot, bool mipmaps = true, Vector4 border = default) =>
            PlaceholderArtGenerator.GetOrCreateSprite($"{Root}/{relPath}.png", w, h, (px, cw, ch) => paint(new Canvas(px, cw, ch)),
                                                      ppu, pivot, FilterMode.Bilinear, mipmaps, border);

        // ================================================================== gameplay: coin & hazards

        /// <summary>Gold coin with an original sun-ray emblem. Coloured (rendered unlit so it glows at night).</summary>
        public static Sprite Coin() => Make("Gameplay/Coin", 128, 128, c =>
        {
            Color rim = new Color(0.80f, 0.47f, 0.14f), face = new Color(0.99f, 0.77f, 0.31f), light = new Color(1f, 0.92f, 0.62f);
            c.Circle(V(64, 64), 60f, rim);
            c.Circle(V(64, 64), 51f, face);
            c.Circle(V(58, 70), 40f, Color.Lerp(face, light, 0.35f));
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                c.Capsule(V(64, 64) + d * 18f, V(64, 64) + d * (i % 2 == 0 ? 36f : 30f), 4f, rim);
            }
            c.Circle(V(64, 64), 13f, rim);
            c.Circle(V(61, 67), 8f, light);
            c.Capsule(V(30, 86), V(46, 100), 4f, new Color(1f, 1f, 1f, 0.75f));   // glint
        }, 128f, Center);

        /// <summary>Low thorn bramble: the environmental hazard. White silhouette, tinted at runtime.</summary>
        public static Sprite Bramble() => Make("Gameplay/Hazard_Bramble", 224, 80, c =>
        {
            var rnd = new System.Random(19);
            for (int i = 0; i < 26; i++)
            {
                Vector2 a = V(14 + (float)rnd.NextDouble() * 196, 2 + (float)rnd.NextDouble() * 18);
                Vector2 b = V(a.x + (float)(rnd.NextDouble() * 80 - 40), 18 + (float)rnd.NextDouble() * 52);
                c.Capsule(a, b, 2.6f, G(i % 3 == 0 ? 1f : 0.82f));
                Vector2 dir = (b - a).normalized, n = new Vector2(-dir.y, dir.x);
                for (int k = 1; k <= 3; k++)
                {
                    Vector2 p = Vector2.Lerp(a, b, k / 4f);
                    float side = k % 2 == 0 ? 1f : -1f;
                    c.Polygon(G(0.9f), p - dir * 3f, p + dir * 3f, p + n * side * 9f + dir * 2f);
                }
            }
            c.Ellipse(V(112, 6), V(104, 10), 0f, G(0.75f));
        }, 100f, BottomCenter);

        // ================================================================== UI

        public static Sprite UiRounded() => Make("UI/RoundedRect", 96, 96, c => c.Box(0, 0, 96, 96, Color.white, 40f), 100f, Center, false, new Vector4(44, 44, 44, 44));
        public static Sprite UiCircle() => Make("UI/Circle", 128, 128, c => c.Circle(V(64, 64), 62f, Color.white), 100f, Center, false);
        public static Sprite UiPauseIcon() => Make("UI/PauseIcon", 64, 64, c =>
        {
            c.Box(14, 8, 26, 56, Color.white, 4f);
            c.Box(38, 8, 50, 56, Color.white, 4f);
        }, 100f, Center, false);
        public static Sprite UiVignette() => Make("UI/Vignette", 256, 8, c =>
        {
            for (int y = 0; y < c.H; y++)
            for (int x = 0; x < c.W; x++)
            {
                float t = x / (c.W - 1f);
                c.Px[y * c.W + x] = new Color(1f, 1f, 1f, Mathf.Pow(1f - t, 1.6f));
            }
        }, 100f, Center, false);

        private static readonly Vector2 BottomCenter = new Vector2(0.5f, 0f);
        private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);

        // ================================================================== sky & fx

        public static Sprite SoftGlow() => Make("Sky/SoftGlow", 128, 128, c =>
        {
            for (int y = 0; y < c.H; y++)
            for (int x = 0; x < c.W; x++)
            {
                float d = Mathf.Clamp01(new Vector2(x + 0.5f - 64f, y + 0.5f - 64f).magnitude / 64f);
                float a = Mathf.Pow(1f - d, 2.4f);
                c.Px[y * c.W + x] = new Color(1f, 1f, 1f, a);
            }
        }, 128f, Center);

        public static Sprite SunDisc() => Make("Sky/SunDisc", 128, 128, c => c.Circle(V(64, 64), 60f, Color.white), 128f, Center);

        public static Sprite MoonDisc() => Make("Sky/MoonDisc", 128, 128, c =>
        {
            c.Circle(V(64, 64), 60f, Color.white);
            // Soft maria (multiplied grey patches) for a subtle, original moon face.
            c.Circle(V(48, 76), 15f, G(0.86f));
            c.Circle(V(78, 54), 11f, G(0.88f));
            c.Circle(V(70, 86), 7f, G(0.9f));
            c.Circle(V(42, 46), 6f, G(0.9f));
        }, 128f, Center);

        public static Sprite SoftDot() => Make("FX/SoftDot", 32, 32, c =>
        {
            for (int y = 0; y < c.H; y++)
            for (int x = 0; x < c.W; x++)
            {
                float d = Mathf.Clamp01(new Vector2(x + 0.5f - 16f, y + 0.5f - 16f).magnitude / 16f);
                c.Px[y * c.W + x] = new Color(1f, 1f, 1f, Mathf.Pow(1f - d, 1.6f));
            }
        }, 32f, Center, false);

        // ================================================================== terrain props

        public static Sprite[] Rocks() => new[]
        {
            Make("Props/Rock_A", 128, 80, c =>
            {
                c.Polygon(G(0.84f), V(6, 0), V(14, 30), V(40, 62), V(78, 72), V(112, 48), V(124, 0));
                c.Polygon(G(1f), V(40, 62), V(78, 72), V(112, 48), V(72, 40));
                c.Polygon(G(0.7f), V(6, 0), V(14, 30), V(40, 62), V(72, 40), V(58, 0));
            }, 100f, BottomCenter),
            Make("Props/Rock_B", 96, 96, c =>
            {
                c.Polygon(G(0.84f), V(6, 0), V(10, 44), V(34, 86), V(66, 92), V(88, 56), V(92, 0));
                c.Polygon(G(1f), V(34, 86), V(66, 92), V(88, 56), V(58, 48));
                c.Polygon(G(0.7f), V(6, 0), V(10, 44), V(34, 86), V(58, 48), V(46, 0));
            }, 100f, BottomCenter),
            Make("Props/Rock_C", 160, 56, c =>
            {
                c.Polygon(G(0.84f), V(4, 0), V(20, 36), V(70, 52), V(132, 46), V(156, 18), V(158, 0));
                c.Polygon(G(1f), V(20, 36), V(70, 52), V(132, 46), V(98, 28));
                c.Polygon(G(0.72f), V(4, 0), V(20, 36), V(98, 28), V(84, 0));
            }, 100f, BottomCenter),
        };

        public static Sprite[] Cacti() => new[]
        {
            Make("Props/Cactus_Column", 96, 192, c =>
            {
                Color body = G(0.84f), lit = G(1f), rib = G(0.68f);
                c.Capsule(V(48, 0), V(48, 170), 13f, body);
                c.Capsule(V(50, 74), V(74, 74), 9f, body);
                c.Capsule(V(74, 74), V(74, 126), 9f, body);
                c.Capsule(V(46, 102), V(24, 102), 8f, body);
                c.Capsule(V(24, 102), V(24, 140), 8f, body);
                c.Capsule(V(53, 0), V(53, 168), 5f, lit);
                c.Capsule(V(77, 76), V(77, 124), 3.5f, lit);
                c.Capsule(V(27, 104), V(27, 138), 3f, lit);
                c.Capsule(V(43, 4), V(43, 166), 1.3f, rib);
            }, 100f, BottomCenter),
            Make("Props/Cactus_Barrel", 80, 80, c =>
            {
                c.Ellipse(V(40, 30), V(30, 31), 0f, G(0.84f));
                c.Ellipse(V(46, 34), V(16, 25), 0f, G(1f));
                c.Capsule(V(30, 6), V(30, 54), 1.3f, G(0.68f));
                c.Capsule(V(52, 6), V(52, 56), 1.3f, G(0.75f));
                c.Circle(V(40, 62), 5.5f, G(1f));
            }, 100f, BottomCenter),
            Make("Props/Cactus_Paddle", 112, 120, c =>
            {
                c.Ellipse(V(56, 32), V(22, 31), 0f, G(0.84f));
                c.Ellipse(V(33, 74), V(16, 22), 22f, G(0.84f));
                c.Ellipse(V(80, 80), V(17, 24), -20f, G(0.84f));
                c.Ellipse(V(58, 104), V(12, 15), 5f, G(0.84f));
                c.Ellipse(V(62, 36), V(11, 22), 0f, G(1f));
                c.Ellipse(V(84, 84), V(8, 16), -20f, G(1f));
            }, 100f, BottomCenter),
        };

        public static Sprite[] Plants() => new[]
        {
            Make("Props/Shrub_Dry", 128, 72, c =>
            {
                var rnd = new System.Random(7);
                for (int i = 0; i < 15; i++)
                {
                    float ang = Mathf.Lerp(-72f, 72f, i / 14f) + (float)(rnd.NextDouble() * 10 - 5);
                    float len = Mathf.Lerp(34f, 62f, (float)rnd.NextDouble()) * (1f - Mathf.Abs(ang) / 200f);
                    Vector2 tip = V(64, 2) + new Vector2(Mathf.Sin(ang * Mathf.Deg2Rad), Mathf.Cos(ang * Mathf.Deg2Rad)) * len;
                    c.Capsule(V(64, 2), tip, 2.2f, G(i % 3 == 0 ? 1f : 0.8f));
                    c.Circle(tip, 3.4f, G(0.9f));
                }
            }, 100f, BottomCenter),
            Make("Props/Grass_Tuft", 96, 64, c =>
            {
                var rnd = new System.Random(3);
                for (int i = 0; i < 11; i++)
                {
                    float bx = 30 + i * 3.6f;
                    float ang = Mathf.Lerp(-55f, 55f, i / 10f) + (float)(rnd.NextDouble() * 12 - 6);
                    float len = Mathf.Lerp(30f, 58f, (float)rnd.NextDouble());
                    Vector2 tip = V(bx, 0) + new Vector2(Mathf.Sin(ang * Mathf.Deg2Rad), Mathf.Cos(ang * Mathf.Deg2Rad)) * len;
                    c.Polygon(G(i % 2 == 0 ? 1f : 0.8f), V(bx - 3, 0), V(bx + 3, 0), tip);
                }
            }, 100f, BottomCenter),
        };

        public static Sprite[] SmallRuins() => new[]
        {
            Make("Props/Ruin_Column", 64, 160, c =>
            {
                c.Polygon(G(0.82f), V(18, 0), V(46, 0), V(46, 118), V(40, 132), V(33, 122), V(25, 142), V(18, 128));
                c.Polygon(G(1f), V(33, 0), V(46, 0), V(46, 118), V(40, 132), V(33, 122));
                c.Box(8, 0, 56, 12, G(0.9f));
                c.Box(22, 40, 42, 43, G(0.7f));
                c.Box(22, 84, 42, 87, G(0.7f));
            }, 100f, BottomCenter),
            Make("Props/Ruin_Arch", 192, 160, c =>
            {
                c.Box(16, 0, 176, 140, G(0.84f));
                c.Box(96, 0, 176, 140, G(1f));
                c.Box(10, 128, 182, 142, G(0.92f));
                c.EraseArch(96, 34, 70);
                c.ErasePolygon(V(132, 160), V(192, 160), V(192, 92), V(170, 104), V(158, 122), V(144, 126));
                c.ErasePolygon(V(0, 160), V(30, 160), V(22, 150), V(0, 146));
            }, 100f, BottomCenter),
            Make("Props/Ruin_Obelisk", 64, 192, c =>
            {
                c.Polygon(G(0.82f), V(18, 10), V(46, 10), V(41, 160), V(32, 182), V(23, 160));
                c.Polygon(G(1f), V(32, 10), V(46, 10), V(41, 160), V(32, 182));
                c.Box(8, 0, 56, 12, G(0.9f));
                c.Box(28, 120, 36, 132, G(0.65f));
            }, 100f, BottomCenter),
        };

        // ================================================================== distant structures (flat silhouettes)

        public static Sprite[] DistantStructures() => new[]
        {
            Make("Distant/Tower_Domed", 160, 320, c =>
            {
                c.Box(30, 0, 130, 180, G(1f));
                c.Box(46, 180, 114, 250, G(1f));
                c.Circle(V(80, 250), 34f, G(1f));
                c.Box(77, 270, 83, 306, G(1f));
                c.Circle(V(80, 310), 6f, G(1f));
                c.EraseArch(80, 9, 140);
                c.EraseArch(56, 5, 96);
                c.EraseArch(104, 5, 96);
                c.EraseArch(80, 6, 205);
                c.EraseArch(80, 16, 22);
            }, 100f, BottomCenter),
            Make("Distant/Gate_Arches", 384, 200, c =>
            {
                c.Box(0, 0, 384, 150, G(1f));
                for (int i = 0; i < 3; i++) c.EraseArch(64 + 128 * i, 36, 78);
                for (int x = 6; x < 384; x += 34) c.EraseBox(x, 138, x + 14, 152);
                c.Box(170, 150, 214, 196, G(1f));
                c.EraseArch(192, 8, 166);
                c.ErasePolygon(V(330, 200), V(384, 200), V(384, 96), V(360, 112), V(344, 136));
            }, 100f, BottomCenter),
            Make("Distant/Ziggurat", 320, 200, c =>
            {
                c.Box(20, 0, 300, 50, G(1f));
                c.Box(52, 50, 268, 94, G(1f));
                c.Box(84, 94, 236, 132, G(1f));
                c.Box(116, 132, 204, 164, G(1f));
                c.Box(146, 164, 174, 196, G(1f));
                c.EraseArch(160, 12, 22);
                c.EraseBox(150, 50, 170, 52);
            }, 100f, BottomCenter),
            Make("Distant/Spire", 96, 384, c =>
            {
                c.Polygon(G(1f), V(26, 0), V(70, 0), V(58, 250), V(48, 374), V(38, 250));
                c.Box(30, 248, 66, 260, G(1f));
                c.Circle(V(48, 300), 10f, G(1f));
                c.EraseArch(48, 6, 60);
            }, 100f, BottomCenter),
            Make("Distant/Watchtower", 128, 288, c =>
            {
                c.Polygon(G(1f), V(20, 0), V(108, 0), V(94, 200), V(34, 200));
                c.Box(24, 200, 104, 236, G(1f));
                c.Polygon(G(1f), V(16, 236), V(112, 236), V(64, 284));
                c.EraseArch(64, 7, 150);
                c.EraseBox(36, 210, 92, 222);
                c.Box(36, 210, 40, 222, G(1f)); c.Box(62, 210, 66, 222, G(1f)); c.Box(88, 210, 92, 222, G(1f));
            }, 100f, BottomCenter),
        };

        /// <summary>Tall foreground formations (rock spires and hoodoos) for near layers.</summary>
        public static Sprite[] Formations() => new[]
        {
            Make("Distant/Hoodoo", 128, 256, c =>
            {
                c.Polygon(G(1f), V(30, 0), V(98, 0), V(84, 120), V(90, 170), V(74, 210), V(52, 206), V(40, 160), V(46, 110));
                c.Ellipse(V(64, 222), V(40, 18), -6f, G(1f));
            }, 100f, BottomCenter),
            Make("Distant/Mesa", 384, 160, c =>
            {
                c.Polygon(G(1f), V(0, 0), V(40, 90), V(70, 140), V(300, 146), V(330, 100), V(384, 0));
            }, 100f, BottomCenter),
            Make("Distant/Arch_Natural", 320, 200, c =>
            {
                c.Polygon(G(1f), V(10, 0), V(40, 150), V(110, 196), V(220, 190), V(290, 140), V(312, 0));
                c.Erase(p => EllipseSdf(p, V(164, 40), V(84, 100), 0f));
            }, 100f, BottomCenter),
        };

        // ================================================================== character

        private static readonly Color Body = new Color(0.17f, 0.13f, 0.21f);
        private static readonly Color BodyShade = new Color(0.12f, 0.09f, 0.15f);
        private static readonly Color Cloak = new Color(0.16f, 0.56f, 0.56f);
        private static readonly Color CloakShade = new Color(0.11f, 0.42f, 0.45f);
        private static readonly Color Skin = new Color(0.92f, 0.72f, 0.56f);
        private static readonly Color Accent = new Color(0.96f, 0.76f, 0.36f);

        public struct CharacterSprites
        {
            public Sprite Ride, Jump, Tuck, Land, Crash, Cape;
            public Vector2 RideCape, JumpCape, TuckCape, LandCape;
        }

        /// <summary>Original hooded sandboarder: five pose sprites (pivot = feet on the board) and a cape.</summary>
        public static CharacterSprites Character()
        {
            const float ppu = CharacterPPU;
            Vector2 Anchor(float px, float py, float canvasW) => new Vector2((px - canvasW * 0.5f) / ppu, py / ppu);

            var cs = new CharacterSprites
            {
                Ride = Make("Character/Rider_Ride", 128, 192, c => DrawRider(c, RidePose), ppu, BottomCenter, false),
                Jump = Make("Character/Rider_Jump", 128, 192, c => DrawRider(c, JumpPose), ppu, BottomCenter, false),
                Tuck = Make("Character/Rider_Tuck", 128, 192, DrawTuck, ppu, BottomCenter, false),
                Land = Make("Character/Rider_Land", 128, 192, c => DrawRider(c, LandPose), ppu, BottomCenter, false),
                Crash = Make("Character/Rider_Crash", 192, 96, DrawCrash, ppu, BottomCenter, false),
                Cape = Make("Character/Rider_Cape", 96, 48, DrawCape, ppu, new Vector2(1f, 0.8f), false),
                RideCape = Anchor(RidePose.Shoulder.x - 4, RidePose.Shoulder.y, 128),
                JumpCape = Anchor(JumpPose.Shoulder.x - 4, JumpPose.Shoulder.y, 128),
                TuckCape = Anchor(54, 92, 128),
                LandCape = Anchor(LandPose.Shoulder.x - 4, LandPose.Shoulder.y, 128),
            };
            return cs;
        }

        private struct PoseDef
        {
            public Vector2 BackFoot, BackKnee, FrontFoot, FrontKnee, Hip, Shoulder, Head;
            public Vector2 BackHand, FrontHand;
            public float Lean;   // degrees, cloak tilt
        }

        private static readonly PoseDef RidePose = new PoseDef
        {
            BackFoot = V(46, 8), BackKnee = V(42, 40), FrontFoot = V(84, 8), FrontKnee = V(88, 40),
            Hip = V(64, 66), Shoulder = V(68, 112), Head = V(72, 134),
            BackHand = V(30, 92), FrontHand = V(106, 100), Lean = -8f,
        };

        private static readonly PoseDef JumpPose = new PoseDef
        {
            BackFoot = V(50, 8), BackKnee = V(50, 44), FrontFoot = V(80, 8), FrontKnee = V(80, 44),
            Hip = V(64, 76), Shoulder = V(66, 124), Head = V(68, 148),
            BackHand = V(36, 160), FrontHand = V(100, 150), Lean = -3f,
        };

        private static readonly PoseDef LandPose = new PoseDef
        {
            BackFoot = V(44, 8), BackKnee = V(34, 30), FrontFoot = V(86, 8), FrontKnee = V(98, 32),
            Hip = V(62, 46), Shoulder = V(72, 88), Head = V(80, 108),
            BackHand = V(40, 62), FrontHand = V(112, 64), Lean = -20f,
        };

        private static void DrawRider(Canvas c, PoseDef p)
        {
            // Back limbs first (darker), then body, then front limbs.
            c.Capsule(p.BackFoot, p.BackKnee, 7f, BodyShade);
            c.Capsule(p.BackKnee, p.Hip, 8f, BodyShade);
            c.Capsule(p.Shoulder + V(-6, -4), p.BackHand, 5.5f, BodyShade);

            // Cloak / poncho: a trapezoid from shoulders to below the hips, tilted with the lean.
            Vector2 up = (p.Shoulder - p.Hip).normalized, side = new Vector2(up.y, -up.x);
            Vector2 s = p.Shoulder, h = p.Hip - up * 6f;
            c.Polygon(CloakShade, s - side * 13f, s + side * 13f, h + side * 21f, h - side * 19f);
            c.Polygon(Cloak, s - side * 2f, s + side * 13f, h + side * 21f, h - side * 3f);
            c.Capsule(h - side * 15f, h + side * 17f, 2.2f, Accent);   // sash

            c.Capsule(p.FrontFoot, p.FrontKnee, 7f, Body);
            c.Capsule(p.FrontKnee, p.Hip + side * 4f, 8f, Body);
            c.Capsule(p.Shoulder + V(4, -4), p.FrontHand, 5.5f, Body);
            c.Circle(p.FrontHand, 5f, Body);
            c.Circle(p.BackHand, 5f, BodyShade);

            // Boots
            c.Box(p.BackFoot.x - 9, 2, p.BackFoot.x + 9, 12, BodyShade, 3f);
            c.Box(p.FrontFoot.x - 9, 2, p.FrontFoot.x + 9, 12, Body, 3f);

            DrawHead(c, p.Head, p.Lean);
        }

        private static void DrawHead(Canvas c, Vector2 head, float lean)
        {
            // Hood with a peaked tip trailing back, face opening to the right.
            Vector2 tipDir = new Vector2(-Mathf.Cos((20f + lean) * Mathf.Deg2Rad), Mathf.Sin((20f + lean) * Mathf.Deg2Rad));
            c.Polygon(CloakShade, head + V(-6, 12), head + tipDir * 30f, head + V(-12, -6));
            c.Circle(head, 15f, Cloak);
            c.Ellipse(head + V(6, -1), V(7.5f, 9f), 0f, Skin);
            c.Box(head.x + 2, head.y + 1, head.x + 14, head.y + 4, BodyShade, 1.5f);   // eye band
        }

        private static void DrawTuck(Canvas c)
        {
            // Compact ball: knees to chest, arms wrapped — reads clearly while spinning.
            c.Capsule(V(48, 8), V(44, 34), 7f, BodyShade);
            c.Capsule(V(82, 8), V(86, 34), 7f, Body);
            c.Ellipse(V(62, 58), V(30, 26), -10f, CloakShade);
            c.Ellipse(V(66, 62), V(22, 24), -10f, Cloak);
            c.Capsule(V(44, 34), V(78, 54), 9f, Body);              // thighs
            c.Capsule(V(84, 70), V(86, 44), 6f, Body);              // arm hugging knees
            c.Circle(V(86, 44), 5.5f, Body);
            c.Capsule(V(50, 50), V(78, 52), 2.2f, Accent);
            c.Box(39, 2, 57, 12, BodyShade, 3f);
            c.Box(73, 2, 91, 12, Body, 3f);
            DrawHead(c, V(74, 90), -25f);
        }

        private static void DrawCrash(Canvas c)
        {
            // Sprawled on the sand, head down-slope (to the right), board flung separately by gameplay.
            c.Capsule(V(18, 14), V(52, 20), 7f, BodyShade);
            c.Capsule(V(22, 26), V(56, 18), 7f, Body);
            c.Ellipse(V(86, 22), V(32, 16), 4f, CloakShade);
            c.Ellipse(V(92, 24), V(22, 13), 4f, Cloak);
            c.Capsule(V(108, 30), V(134, 46), 5.5f, Body);
            c.Capsule(V(96, 14), V(126, 8), 5.5f, BodyShade);
            DrawHead(c, V(136, 22), -80f);
        }

        private static void DrawCape(Canvas c)
        {
            // Cloth tail, pinned at the right edge (sprite pivot), flowing left.
            c.Polygon(CloakShade, V(96, 44), V(96, 30), V(62, 16), V(22, 12), V(2, 18), V(30, 28), V(64, 40));
            c.Polygon(Cloak, V(96, 44), V(96, 36), V(60, 28), V(26, 22), V(36, 30), V(66, 41));
        }
    }
}
