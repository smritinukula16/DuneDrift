using System;
using DuneDrift.CameraSystem;
using DuneDrift.Player;
using DuneDrift.Visuals;
using DuneDrift.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using static DuneDrift.EditorTools.GameplaySceneBuilder;

namespace DuneDrift.EditorTools
{
    /// <summary>
    /// Builds the art-directed environment: materials, atmosphere profile, procedural sprites, sky and
    /// celestial bodies, 2D lights, five parallax layers, terrain decorations, ambient particles and the
    /// upgraded rider visuals. Assets are created only when missing; the prefab is upgraded non-destructively.
    ///
    /// Material rule (verified in this project): a material used by SpriteRenderers must never also be used by
    /// MeshRenderers/ParticleSystems. Each renderer type therefore has its own material.
    /// </summary>
    public static class EnvironmentBuilder
    {
        private const string UnlitShader = "Universal Render Pipeline/2D/Sprite-Unlit-Default";
        private const string LitShader = "Universal Render Pipeline/2D/Sprite-Lit-Default";

        public const string SpriteUnlitPath = "Assets/Materials/Sprite_Unlit.mat";               // SpriteRenderers, unlit (background props, sun, moon)
        public const string SpriteLitPath = "Assets/Materials/Sprite_Lit.mat";                   // SpriteRenderers, lit (rider, decorations)
        public const string BackgroundMeshPath = "Assets/Materials/Background_Mesh.mat";         // MeshRenderers, unlit (sky, stars, parallax, haze)
        public const string TerrainLitMaterialPath = "Assets/Materials/Terrain_Sand_Lit.mat";    // terrain meshes, lit
        public const string ParticlesSandPath = "Assets/Materials/Particles_Sand.mat";           // particles, lit
        public const string ParticlesGlowPath = "Assets/Materials/Particles_Glow.mat";           // particles, unlit
        public const string AtmospherePath = "Assets/Settings/Atmosphere/DesertAtmosphere.asset";

        // ================================================================== assets

        public static void EnsureAssets()
        {
            EnsureFolder("Assets/Settings/Atmosphere");
            ProceduralArt.SoftGlow();
            ProceduralArt.SunDisc();
            ProceduralArt.MoonDisc();
            Sprite dot = ProceduralArt.SoftDot();
            ProceduralArt.Rocks();
            ProceduralArt.Cacti();
            ProceduralArt.Plants();
            ProceduralArt.SmallRuins();
            ProceduralArt.DistantStructures();
            ProceduralArt.Formations();
            ProceduralArt.Character();

            GetOrCreateMaterial(SpriteUnlitPath, UnlitShader, null);
            GetOrCreateMaterial(SpriteLitPath, LitShader, null);
            GetOrCreateMaterial(BackgroundMeshPath, UnlitShader, null);
            GetOrCreateMaterial(TerrainLitMaterialPath, LitShader, null);
            GetOrCreateMaterial(ParticlesSandPath, LitShader, dot.texture);
            GetOrCreateMaterial(ParticlesGlowPath, UnlitShader, dot.texture);

            if (AssetDatabase.LoadAssetAtPath<AtmosphereProfile>(AtmospherePath) == null)
            {
                var profile = ScriptableObject.CreateInstance<AtmosphereProfile>();   // OnEnable fills the 4 default keys
                AssetDatabase.CreateAsset(profile, AtmospherePath);
            }
        }

        private static void GetOrCreateMaterial(string path, string shaderName, Texture texture)
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
            Shader shader = Shader.Find(shaderName) ?? throw new InvalidOperationException($"Shader '{shaderName}' not found.");
            var mat = new Material(shader) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            if (texture != null) mat.mainTexture = texture;
            AssetDatabase.CreateAsset(mat, path);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            AssetDatabase.CreateFolder(System.IO.Path.GetDirectoryName(path)!.Replace('\\', '/'), System.IO.Path.GetFileName(path));
        }

        // ================================================================== player prefab upgrade

        /// <summary>
        /// Adds the new rider visuals to an existing Player prefab without touching tuned values:
        /// pose sprites, cape, Player sorting layer, lit material (only where the old default unlit material is
        /// still in use) and PlayerEffects.
        /// </summary>
        public static void UpgradePlayerVisuals(string prefabPath)
        {
            ProceduralArt.CharacterSprites art = ProceduralArt.Character();
            Material unlit = Load<Material>(SpriteUnlitPath);
            Material lit = Load<Material>(SpriteLitPath);
            Sprite placeholder = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.RiderPath);

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            bool changed = false;
            try
            {
                Transform visual = root.transform.Find("Visual") ?? throw new InvalidOperationException("Player prefab has no 'Visual'.");
                Transform rider = visual.Find("Rider");
                Transform board = visual.Find("Sandboard");

                foreach (Transform t in new[] { rider, board })
                {
                    if (t == null) continue;
                    var r = t.GetComponent<SpriteRenderer>();
                    if (r.sortingLayerName != "Player") { r.sortingLayerName = "Player"; changed = true; }
                    if (r.sharedMaterial == unlit) { r.sharedMaterial = lit; changed = true; }
                }

                if (rider != null)
                {
                    var rr = rider.GetComponent<SpriteRenderer>();
                    if (rr.sprite == placeholder) { rr.sprite = art.Ride; changed = true; }

                    Transform cape = rider.Find("Cape");
                    if (cape == null)
                    {
                        var capeGo = new GameObject("Cape") { layer = rider.gameObject.layer };
                        capeGo.transform.SetParent(rider, false);
                        capeGo.transform.localPosition = art.RideCape;
                        var cr = capeGo.AddComponent<SpriteRenderer>();
                        cr.sprite = art.Cape;
                        cr.sharedMaterial = lit;
                        cr.sortingLayerName = "Player";
                        cr.sortingOrder = 9;
                        cape = capeGo.transform;
                        changed = true;
                    }

                    var visuals = visual.GetComponent<PlayerVisuals>();
                    var so = new SerializedObject(visuals);
                    if (so.FindProperty("ride.sprite").objectReferenceValue == null)
                    {
                        SetPose(so, "ride", art.Ride, art.RideCape, false);
                        SetPose(so, "jump", art.Jump, art.JumpCape, false);
                        SetPose(so, "tuck", art.Tuck, art.TuckCape, false);
                        SetPose(so, "land", art.Land, art.LandCape, false);
                        SetPose(so, "crash", art.Crash, Vector2.zero, true);
                        so.FindProperty("cape").objectReferenceValue = cape;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        changed = true;
                    }
                }

                if (root.GetComponent<PlayerEffects>() == null)
                {
                    var fx = root.AddComponent<PlayerEffects>();
                    SetRef(fx, "sandMaterial", Load<Material>(ParticlesSandPath));
                    SetRef(fx, "glowMaterial", Load<Material>(ParticlesGlowPath));
                    changed = true;
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool ok);
                    if (!ok) throw new InvalidOperationException("Failed to save upgraded Player prefab.");
                    Debug.Log("[Dune Drift] Player prefab upgraded with new rider visuals and effects.");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void SetPose(SerializedObject so, string pose, Sprite sprite, Vector2 anchor, bool hideCape)
        {
            so.FindProperty(pose + ".sprite").objectReferenceValue = sprite;
            so.FindProperty(pose + ".capeAnchor").vector2Value = anchor;
            so.FindProperty(pose + ".hideCape").boolValue = hideCape;
        }

        // ================================================================== scene

        public static void BuildEnvironment(Camera cam, GameObject player, TerrainGenerator terrain)
        {
            Material spriteUnlit = Load<Material>(SpriteUnlitPath);
            Material spriteLit = Load<Material>(SpriteLitPath);
            Material bgMesh = Load<Material>(BackgroundMeshPath);
            Material glow = Load<Material>(ParticlesGlowPath);

            // --- Atmosphere + lights + wind
            var atmoGo = new GameObject("Atmosphere");
            var atmo = atmoGo.AddComponent<AtmosphereController>();
            SetRef(atmo, "profile", Load<AtmosphereProfile>(AtmospherePath));
            var atmoSo = new SerializedObject(atmo);
            atmoSo.FindProperty("cycleDuration").floatValue = 150f;   // a 2-minute demo shows sunset → night
            atmoSo.ApplyModifiedPropertiesWithoutUndo();
            Light2D worldLight = CreateGlobalLight(atmoGo.transform, "World Light (Global 2D)", "Default");
            Light2D characterLight = CreateGlobalLight(atmoGo.transform, "Character Light (Global 2D)", "Player");
            SetRef(atmo, "worldLight", worldLight);
            SetRef(atmo, "characterLight", characterLight);
            atmoGo.AddComponent<WindController>();

            // --- Sky (camera-attached, "infinitely" far)
            var skyGo = new GameObject("Sky", typeof(MeshFilter), typeof(MeshRenderer));
            skyGo.transform.SetParent(cam.transform, false);
            skyGo.transform.localPosition = new Vector3(0f, 0f, 60f);
            ConfigureRenderer(skyGo.GetComponent<MeshRenderer>(), bgMesh, "Background", -1000);
            SetRef(skyGo.AddComponent<SkyRenderer>(), "targetCamera", cam);

            var celestialGo = new GameObject("Celestial");
            celestialGo.transform.SetParent(cam.transform, false);
            celestialGo.transform.localPosition = new Vector3(0f, 0f, 55f);
            var celestial = celestialGo.AddComponent<CelestialBodies>();
            SetRef(celestial, "targetCamera", cam);
            var starsGo = new GameObject("Stars", typeof(MeshFilter), typeof(MeshRenderer));
            starsGo.transform.SetParent(celestialGo.transform, false);
            ConfigureRenderer(starsGo.GetComponent<MeshRenderer>(), bgMesh, "Background", -995);
            SetRef(celestial, "stars", starsGo.GetComponent<MeshFilter>());
            SetRef(celestial, "moon", CreateSprite(celestialGo.transform, "Moon", Load<Sprite>(ProceduralArt.Root + "/Sky/MoonDisc.png"), spriteUnlit, "Background", -990));
            SetRef(celestial, "sunGlow", CreateSprite(celestialGo.transform, "SunGlow", Load<Sprite>(ProceduralArt.Root + "/Sky/SoftGlow.png"), spriteUnlit, "Background", -985));
            SetRef(celestial, "sun", CreateSprite(celestialGo.transform, "Sun", Load<Sprite>(ProceduralArt.Root + "/Sky/SunDisc.png"), spriteUnlit, "Background", -980));

            // --- Parallax layers (layer 1 = sky above; 2..5 below)
            var parallaxRoot = new GameObject("Parallax").transform;
            Sprite[] distant = ProceduralArt.DistantStructures();
            Sprite[] formations = ProceduralArt.Formations();
            Sprite[] rocks = ProceduralArt.Rocks(), cacti = ProceduralArt.Cacti(), plants = ProceduralArt.Plants();

            CreateLayer(parallaxRoot, "2 Far Mountains", cam, DepthLayer.Far, ParallaxLayer.SilhouetteStyle.RoundedRidges, 11,
                scroll: 0.05f, vertical: 0.03f, baseline: -1.4f, ridge: 3.4f, feature: 10f, tile: 40f,
                props: new ParallaxLayer.PropSettings { sprites = new[] { distant[0], distant[3], distant[4] }, perTile = 1.3f, heightRange = new Vector2(1.6f, 3.2f), sink = 0.3f, minRidgeFraction = 0.3f },
                hazeHeight: 2.6f, hazeAlpha: 0.5f, bgMesh, spriteUnlit, "Background", -900);

            CreateLayer(parallaxRoot, "3 Mid Mesas", cam, DepthLayer.Mid, ParallaxLayer.SilhouetteStyle.FacetedMesas, 23,
                scroll: 0.14f, vertical: 0.08f, baseline: -2.6f, ridge: 2.6f, feature: 6.5f, tile: 30f,
                props: new ParallaxLayer.PropSettings { sprites = new[] { distant[1], distant[2], distant[0], distant[4] }, perTile = 1.0f, heightRange = new Vector2(1.1f, 2.3f), sink = 0.2f, minRidgeFraction = 0.4f },
                hazeHeight: 2.0f, hazeAlpha: 0.38f, bgMesh, spriteUnlit, "Background", -800);

            CreateLayer(parallaxRoot, "4 Near Formations", cam, DepthLayer.Near, ParallaxLayer.SilhouetteStyle.LowDunes, 37,
                scroll: 0.36f, vertical: 0.22f, baseline: -3.7f, ridge: 2.4f, feature: 9f, tile: 30f,
                props: new ParallaxLayer.PropSettings { sprites = formations, perTile = 0.9f, heightRange = new Vector2(1.6f, 3.2f), sink = 0.3f, minRidgeFraction = 0.2f },
                hazeHeight: 1.4f, hazeAlpha: 0.22f, bgMesh, spriteUnlit, "Background", -700);

            var fgProps = new Sprite[rocks.Length + 2 + 1];
            rocks.CopyTo(fgProps, 0);
            fgProps[rocks.Length] = plants[0];
            fgProps[rocks.Length + 1] = plants[1];
            fgProps[rocks.Length + 2] = cacti[0];
            CreateLayer(parallaxRoot, "5 Foreground", cam, DepthLayer.Foreground, ParallaxLayer.SilhouetteStyle.None, 51,
                scroll: 1.5f, vertical: 0.6f, baseline: -7.9f, ridge: 0f, feature: 10f, tile: 26f,
                props: new ParallaxLayer.PropSettings { sprites = fgProps, perTile = 0.55f, heightRange = new Vector2(1.2f, 2.4f), sink = 0.3f },
                hazeHeight: 0f, hazeAlpha: 0f, bgMesh, spriteUnlit, "Foreground", 0, haze: false);

            // --- Terrain decorations (visual only, no colliders)
            var decorator = terrain.gameObject.AddComponent<TerrainDecorator>();
            SetRef(decorator, "generator", terrain);
            SetRef(decorator, "material", spriteLit);
            var so = new SerializedObject(decorator);
            SerializedProperty kinds = so.FindProperty("kinds");
            kinds.arraySize = 4;
            // Decorations are deliberately lighter and hazier than obstacles, so they read as background.
            SetKind(kinds.GetArrayElementAtIndex(0), "Rocks", rocks, 2.6f, new Vector2(0.3f, 0.7f), 0.3f, 0.8f, 0.8f, new Color(0.90f, 0.66f, 0.52f));
            SetKind(kinds.GetArrayElementAtIndex(1), "Cacti", cacti, 1.0f, new Vector2(1.3f, 2.2f), 0.06f, 0f, 0.35f, new Color(0.74f, 0.74f, 0.58f));
            SetKind(kinds.GetArrayElementAtIndex(2), "Plants", plants, 4.0f, new Vector2(0.3f, 0.6f), 0.1f, 0.35f, 0.6f, new Color(0.86f, 0.70f, 0.50f));
            SetKind(kinds.GetArrayElementAtIndex(3), "Ruins", ProceduralArt.SmallRuins(), 0.8f, new Vector2(1.2f, 2.2f), 0.14f, 0.1f, 0.3f, new Color(0.94f, 0.74f, 0.60f));
            so.ApplyModifiedPropertiesWithoutUndo();

            // --- Ambient particles on the camera
            SetRef(cam.gameObject.AddComponent<AmbientEffects>(), "glowMaterial", glow);
        }

        private static Light2D CreateGlobalLight(Transform parent, string name, string sortingLayer)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var light = go.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Global;
            foreach (SortingLayer layer in SortingLayer.layers) light.RemoveTargetSortingLayer(layer.id);
            if (!light.AddTargetSortingLayer(sortingLayer))
                throw new InvalidOperationException($"Sorting layer '{sortingLayer}' not found for {name}.");
            light.intensity = 1f;
            light.color = Color.white;
            return light;
        }

        private static void CreateLayer(Transform parent, string name, Camera cam, DepthLayer depth, ParallaxLayer.SilhouetteStyle style, int seed,
            float scroll, float vertical, float baseline, float ridge, float feature, float tile, ParallaxLayer.PropSettings props,
            float hazeHeight, float hazeAlpha, Material meshMat, Material spriteMat, string sortingLayer, int order, bool haze = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var layer = go.AddComponent<ParallaxLayer>();
            var so = new SerializedObject(layer);
            so.FindProperty("targetCamera").objectReferenceValue = cam;
            so.FindProperty("depth").enumValueIndex = (int)depth;
            so.FindProperty("style").enumValueIndex = (int)style;
            so.FindProperty("seed").intValue = seed;
            so.FindProperty("scrollFactor").floatValue = scroll;
            so.FindProperty("verticalFactor").floatValue = vertical;
            so.FindProperty("baseline").floatValue = baseline;
            so.FindProperty("ridgeHeight").floatValue = ridge;
            so.FindProperty("featureWidth").floatValue = feature;
            so.FindProperty("tileWidth").floatValue = tile;
            SerializedProperty p = so.FindProperty("props");
            SerializedProperty sprites = p.FindPropertyRelative("sprites");
            sprites.arraySize = props.sprites.Length;
            for (int i = 0; i < props.sprites.Length; i++) sprites.GetArrayElementAtIndex(i).objectReferenceValue = props.sprites[i];
            p.FindPropertyRelative("perTile").floatValue = props.perTile;
            p.FindPropertyRelative("heightRange").vector2Value = props.heightRange;
            p.FindPropertyRelative("sink").floatValue = props.sink;
            p.FindPropertyRelative("minRidgeFraction").floatValue = props.minRidgeFraction;
            so.FindProperty("haze").boolValue = haze;
            so.FindProperty("hazeHeight").floatValue = hazeHeight;
            so.FindProperty("hazeAlpha").floatValue = hazeAlpha;
            so.FindProperty("meshMaterial").objectReferenceValue = meshMat;
            so.FindProperty("spriteMaterial").objectReferenceValue = spriteMat;
            so.FindProperty("sortingLayer").stringValue = sortingLayer;
            so.FindProperty("sortingOrder").intValue = order;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetKind(SerializedProperty k, string name, Sprite[] sprites, float perHundred, Vector2 height,
                                    float sink, float slopeAlign, float maxSlope, Color tint)
        {
            k.FindPropertyRelative("name").stringValue = name;
            SerializedProperty arr = k.FindPropertyRelative("sprites");
            arr.arraySize = sprites.Length;
            for (int i = 0; i < sprites.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
            k.FindPropertyRelative("perHundredUnits").floatValue = perHundred;
            k.FindPropertyRelative("heightRange").vector2Value = height;
            k.FindPropertyRelative("sink").floatValue = sink;
            k.FindPropertyRelative("slopeAlign").floatValue = slopeAlign;
            k.FindPropertyRelative("maxSlope").floatValue = maxSlope;
            k.FindPropertyRelative("tint").colorValue = tint;
        }

        private static SpriteRenderer CreateSprite(Transform parent, string name, Sprite sprite, Material mat, string layer, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = sprite;
            r.sharedMaterial = mat;
            r.sortingLayerName = layer;
            r.sortingOrder = order;
            return r;
        }

        private static void ConfigureRenderer(Renderer r, Material mat, string layer, int order)
        {
            r.sharedMaterial = mat;
            r.sortingLayerName = layer;
            r.sortingOrder = order;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
    }
}
