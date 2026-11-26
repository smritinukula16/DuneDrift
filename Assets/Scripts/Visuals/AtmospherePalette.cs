using System;
using UnityEngine;

namespace DuneDrift.Visuals
{
    /// <summary>
    /// Every colour and celestial parameter for one moment of the day/night cycle. Colours are authored in
    /// sRGB (as shown in the Inspector). Blended by <see cref="AtmosphereProfile"/>.
    /// </summary>
    [Serializable]
    public struct AtmospherePalette
    {
        [Header("Sky")]
        public Color skyTop;
        public Color skyUpper;
        public Color skyHorizon;

        [Header("Sun & Moon (viewport height; < 0 = below the horizon)")]
        public Color sunColor;
        public Color sunGlow;
        [Range(-0.6f, 1.2f)] public float sunHeight;
        [Range(-0.6f, 1.2f)] public float moonHeight;
        [Range(0f, 1f)] public float moonAlpha;
        [Range(0f, 1f)] public float starAlpha;

        [Header("Depth layers (atmospheric perspective: far = closer to the haze)")]
        public Color haze;
        public Color farLayer;
        public Color midLayer;
        public Color nearLayer;
        public Color foregroundLayer;

        [Header("2D lighting")]
        public Color worldLight;
        [Range(0f, 2f)] public float worldLightIntensity;
        public Color characterLight;
        [Range(0f, 2f)] public float characterLightIntensity;

        [Header("Particles")]
        public Color motes;

        /// <summary>Blends two palettes into <paramref name="result"/> without allocating.</summary>
        public static void Lerp(in AtmospherePalette a, in AtmospherePalette b, float t, ref AtmospherePalette result)
        {
            result.skyTop = Color.Lerp(a.skyTop, b.skyTop, t);
            result.skyUpper = Color.Lerp(a.skyUpper, b.skyUpper, t);
            result.skyHorizon = Color.Lerp(a.skyHorizon, b.skyHorizon, t);
            result.sunColor = Color.Lerp(a.sunColor, b.sunColor, t);
            result.sunGlow = Color.Lerp(a.sunGlow, b.sunGlow, t);
            result.sunHeight = Mathf.Lerp(a.sunHeight, b.sunHeight, t);
            result.moonHeight = Mathf.Lerp(a.moonHeight, b.moonHeight, t);
            result.moonAlpha = Mathf.Lerp(a.moonAlpha, b.moonAlpha, t);
            result.starAlpha = Mathf.Lerp(a.starAlpha, b.starAlpha, t);
            result.haze = Color.Lerp(a.haze, b.haze, t);
            result.farLayer = Color.Lerp(a.farLayer, b.farLayer, t);
            result.midLayer = Color.Lerp(a.midLayer, b.midLayer, t);
            result.nearLayer = Color.Lerp(a.nearLayer, b.nearLayer, t);
            result.foregroundLayer = Color.Lerp(a.foregroundLayer, b.foregroundLayer, t);
            result.worldLight = Color.Lerp(a.worldLight, b.worldLight, t);
            result.worldLightIntensity = Mathf.Lerp(a.worldLightIntensity, b.worldLightIntensity, t);
            result.characterLight = Color.Lerp(a.characterLight, b.characterLight, t);
            result.characterLightIntensity = Mathf.Lerp(a.characterLightIntensity, b.characterLightIntensity, t);
            result.motes = Color.Lerp(a.motes, b.motes, t);
        }

        public Color LayerColor(DepthLayer layer) => layer switch
        {
            DepthLayer.Far => farLayer,
            DepthLayer.Mid => midLayer,
            DepthLayer.Near => nearLayer,
            DepthLayer.Foreground => foregroundLayer,
            _ => haze,
        };
    }

    public enum DepthLayer { Far, Mid, Near, Foreground }
}
