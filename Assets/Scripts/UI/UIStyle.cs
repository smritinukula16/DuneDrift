using UnityEngine;

namespace DuneDrift.UI
{
    /// <summary>The DUNE DRIFT UI palette and type scale (reference resolution 1920×1080, landscape).</summary>
    public static class UIStyle
    {
        public static readonly Color SandBeige = new Color(0.953f, 0.886f, 0.780f);
        public static readonly Color WarmOrange = new Color(0.910f, 0.514f, 0.227f);
        public static readonly Color DeepBrown = new Color(0.227f, 0.141f, 0.125f);
        public static readonly Color MutedPurple = new Color(0.482f, 0.392f, 0.533f);
        public static readonly Color White = Color.white;

        public static Color WithAlpha(Color c, float a) { c.a = a; return c; }

        public const int TitleSize = 118;
        public const int HeadingSize = 60;
        public const int ScoreSize = 66;
        public const int BodySize = 36;
        public const int ButtonSize = 40;
        public const int SmallSize = 28;

        public static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);
        public const float ScreenPadding = 48f;
    }
}
