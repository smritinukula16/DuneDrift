using System.Collections;
using System.Linq;
using DuneDrift.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DuneDrift.Tests
{
    public class TerrainTests
    {
        private static DuneProfile MakeProfile(int seed)
        {
            var p = ScriptableObject.CreateInstance<DuneProfile>();
            p.PrepareForRun(seed);
            return p;
        }

        [Test]
        public void DuneProfile_SameSeed_IsDeterministic_DifferentSeed_Differs()
        {
            DuneProfile a = MakeProfile(77), b = MakeProfile(77), c = MakeProfile(78);
            float maxDiffSame = 0f, maxDiffOther = 0f;
            for (float x = 0f; x < 2000f; x += 1.37f)
            {
                maxDiffSame = Mathf.Max(maxDiffSame, Mathf.Abs(a.GetHeight(x) - b.GetHeight(x)));
                maxDiffOther = Mathf.Max(maxDiffOther, Mathf.Abs(a.GetHeight(x) - c.GetHeight(x)));
            }
            Assert.AreEqual(0f, maxDiffSame, "Same seed must give identical terrain");
            Assert.Greater(maxDiffOther, 0.5f, "Different seeds must give different terrain");
            Object.DestroyImmediate(a); Object.DestroyImmediate(b); Object.DestroyImmediate(c);
        }

        [Test]
        public void DuneProfile_IsSmooth_NoSharpPeaks_AndBoundedSlope([Values(1, 2, 3, 99, 123456)] int seed)
        {
            DuneProfile p = MakeProfile(seed);
            const float dx = 0.05f;
            float maxSlope = 0f, maxSlopeJump = 0f, minH = float.MaxValue, maxH = float.MinValue;
            float prevSlope = p.GetSlope(0f);
            for (float x = dx; x < 3000f; x += dx)
            {
                float s = p.GetSlope(x);
                maxSlope = Mathf.Max(maxSlope, Mathf.Abs(s));
                maxSlopeJump = Mathf.Max(maxSlopeJump, Mathf.Abs(s - prevSlope));
                prevSlope = s;
                float rel = p.GetHeight(x) + 0.16f * x;   // remove the overall gradient
                minH = Mathf.Min(minH, rel); maxH = Mathf.Max(maxH, rel);
            }
            // C1 continuity: over 5 cm the slope may only change a little (a kink would jump by ~slope).
            Assert.Less(maxSlopeJump, 0.03f, "Slope changes abruptly: sharp peak or kink");
            Assert.LessOrEqual(maxSlope, p.MaxSlopeBound() + 0.01f, "Slope exceeds the configured cap");
            Assert.Greater(maxH - minH, 3f, "Should actually produce dunes, not a flat slope");
            Object.DestroyImmediate(p);
        }

        [UnityTest]
        public IEnumerator Generator_ChunksAreContinuous_AndRecycled()
        {
            yield return TestScene.Load(5);
            TestScene.Game.StartRun();
            float t = 0f;
            int maxChunks = 0;
            while (t < 6f)
            {
                yield return null;
                t += Time.deltaTime;
                var chunks = TestScene.Terrain.ActiveChunks.OrderBy(c => c.Index).ToList();
                maxChunks = Mathf.Max(maxChunks, chunks.Count);
                for (int i = 1; i < chunks.Count; i++)
                {
                    Assert.AreEqual(chunks[i - 1].Index + 1, chunks[i].Index, "Gap in chunk indices");
                    Vector2[] a = chunks[i - 1].Edge.points, b = chunks[i].Edge.points;
                    Vector2 end = chunks[i - 1].transform.TransformPoint(a[a.Length - 1]);
                    Vector2 start = chunks[i].transform.TransformPoint(b[0]);
                    Assert.Less((end - start).magnitude, 1e-3f, $"Seam gap between chunk {chunks[i - 1].Index} and {chunks[i].Index}");
                }
                float px = TestScene.Player.transform.position.x;
                Assert.IsTrue(chunks.First().StartX < px - 5f && chunks.Last().EndX > px + 60f, "Terrain must exist behind and well ahead of the player");
            }
            Assert.LessOrEqual(maxChunks, 6, "Chunks behind the player must be recycled");
        }
    }
}
