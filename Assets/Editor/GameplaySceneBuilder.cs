using System;
using System.Collections.Generic;
using System.Linq;
using DuneDrift.CameraSystem;
using DuneDrift.Core;
using DuneDrift.Debugging;
using DuneDrift.Player;
using DuneDrift.UI;
using DuneDrift.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DuneDrift.EditorTools
{
    /// <summary>
    /// Generates the playable Gameplay scene and its supporting assets entirely through Unity APIs.
    ///
    /// Asset policy (to protect user work):
    /// - Supporting assets (sprites, materials, physics material, terrain profile, Player prefab) are
    ///   created only when missing. Edit or replace them freely; delete one to have it regenerated.
    /// - The scene itself is rebuilt from scratch. If it already exists you are asked to confirm in the
    ///   Editor; in batch mode you must pass -overwriteScene.
    ///
    /// Batch usage:
    ///   Unity -batchmode -quit -projectPath &lt;path&gt; -executeMethod DuneDrift.EditorTools.GameplaySceneBuilder.BuildFromCommandLine [-overwriteScene]
    /// </summary>
    public static class GameplaySceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/Gameplay.unity";
        public const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";
        public const string SpriteMaterialPath = "Assets/Materials/Sprite_Unlit.mat";
        public const string TerrainMaterialPath = "Assets/Materials/Terrain_Sand.mat";
        // Must stay separate from Sprite_Unlit: a material shared with SpriteRenderers does not draw on MeshRenderers.
        public const string DebugMaterialPath = "Assets/Materials/Debug_Lines.mat";
        public const string PhysicsMaterialPath = "Assets/Materials/Player_Frictionless.physicsMaterial2D";
        public const string TerrainProfilePath = "Assets/Settings/Terrain/BasicRollingSlope.asset";
        public const string DuneProfilePath = "Assets/Settings/Terrain/DesertDunes.asset";
        private const string UnlitSpriteShader = "Universal Render Pipeline/2D/Sprite-Unlit-Default";

        // Player dimensions (world units)
        private const float ColliderRadius = 0.3f;

        private static readonly string[] Folders =
        {
            "Assets/Art", "Assets/Art/Sprites", "Assets/Animations", "Assets/Audio", "Assets/Materials",
            "Assets/Prefabs", "Assets/Scenes", "Assets/Scripts", "Assets/Settings", "Assets/Settings/Terrain",
            "Assets/Editor",
        };

        [MenuItem("Dune Drift/2. Build Gameplay Scene", priority = 2)]
        public static void BuildFromMenu()
        {
            if (AssetExists(ScenePath) &&
                !EditorUtility.DisplayDialog("Rebuild Gameplay scene?",
                    $"{ScenePath} already exists and will be regenerated. Manual changes made in that scene will be lost.\n\n" +
                    "Prefabs, sprites, materials and the terrain profile are kept.", "Rebuild", "Cancel"))
            {
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
            EditorSceneManager.OpenScene(ScenePath);
        }

        /// <summary>Entry point for -executeMethod. Throws (non-zero exit) on failure.</summary>
        public static void BuildFromCommandLine()
        {
            bool overwrite = Environment.GetCommandLineArgs().Contains("-overwriteScene");
            if (AssetExists(ScenePath) && !overwrite)
            {
                throw new InvalidOperationException(
                    $"{ScenePath} already exists. Pass -overwriteScene to regenerate it.");
            }
            Build();
        }

        public static void Build()
        {
            DuneDriftProjectSetup.ConfigureProject();
            EnsureFolders();

            int groundLayer = LayerMask.NameToLayer(DuneDriftProjectSetup.GroundLayer);
            int playerLayer = LayerMask.NameToLayer(DuneDriftProjectSetup.PlayerLayer);
            if (groundLayer < 0 || playerLayer < 0) throw new InvalidOperationException("Ground/Player layers missing.");

            // Supporting assets. Phase 1: create anything missing (imports may run in between).
            GetOrCreateMaterial(SpriteMaterialPath);
            GetOrCreateMaterial(TerrainMaterialPath);
            GetOrCreateMaterial(DebugMaterialPath);
            GetOrCreatePhysicsMaterial();
            GetOrCreateProfile();
            GetOrCreateDuneProfile();
            PlaceholderArtGenerator.GetOrCreateRider();
            PlaceholderArtGenerator.GetOrCreateBoard();
            PlaceholderArtGenerator.GetOrCreateSky();
            EnvironmentBuilder.EnsureAssets();
            DemoBuilder.EnsureAssets();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            GetOrCreatePlayerPrefab(
                Load<Sprite>(PlaceholderArtGenerator.RiderPath),
                Load<Sprite>(PlaceholderArtGenerator.BoardPath),
                Load<Material>(SpriteMaterialPath),
                Load<PhysicsMaterial2D>(PhysicsMaterialPath),
                groundLayer, playerLayer);
            UpgradePlayerPrefab();
            EnvironmentBuilder.UpgradePlayerVisuals(PlayerPrefabPath);
            DemoBuilder.UpgradePlayerPickup(PlayerPrefabPath);

            // Scene. NewScene(Single) unloads unreferenced assets, so it must happen BEFORE the
            // assets used below are loaded — otherwise e.g. the terrain profile is destroyed under us.
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Phase 2: (re)load everything from disk for wiring.
            Material terrainMat = Load<Material>(EnvironmentBuilder.TerrainLitMaterialPath);
            TerrainProfile profile = Load<TerrainProfile>(DuneProfilePath);
            GameObject playerPrefab = Load<GameObject>(PlayerPrefabPath);

            // --- Player
            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
            float spawnX = 0f;
            float spawnY = profile.GetHeight(spawnX) + ColliderRadius + 0.02f;
            player.transform.position = new Vector3(spawnX, spawnY, 0f);

            // --- Terrain
            var terrainGo = new GameObject("Terrain") { layer = groundLayer };
            var terrain = terrainGo.AddComponent<TerrainGenerator>();
            SetRef(terrain, "profile", profile);
            SetRef(terrain, "target", player.transform);
            SetRef(terrain, "material", terrainMat);

            // --- Camera
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.42f, 0.36f, 0.62f);
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 100f;
            camGo.AddComponent<AudioListener>();
            var follow = camGo.AddComponent<CameraFollow>();
            SetRef(follow, "target", player.transform);
            camGo.transform.position = new Vector3(spawnX + 4f, spawnY + 1f, -10f);

            // --- Sky, atmosphere, lighting, parallax, decorations, ambient particles
            EnvironmentBuilder.BuildEnvironment(cam, player, terrain);

            // --- Game manager + HUD
            var gmGo = new GameObject("GameManager");
            var gm = gmGo.AddComponent<GameManager>();
            SetRef(gm, "player", player.GetComponent<PlayerController>());
            SetRef(gm, "input", player.GetComponent<PlayerInputHandler>());
            SetRef(gm, "terrain", terrain);
            var score = gmGo.AddComponent<ScoreSystem>();
            SetRef(score, "gameManager", gm);
            SetRef(score, "player", player.GetComponent<PlayerController>());
            SetRef(gm, "score", score);
            var debug = gmGo.AddComponent<DebugOverlay>();
            SetRef(debug, "gameManager", gm);
            SetRef(debug, "player", player.GetComponent<PlayerController>());
            SetRef(debug, "terrain", terrain);
            SetRef(debug, "score", score);
            SetRef(debug, "lineMaterial", Load<Material>(DebugMaterialPath));

            // --- Course content, difficulty, audio and UI
            DemoBuilder.Build(cam, player, terrain, gm, score);
            DemoBuilder.ValidateScene(scene);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException($"Failed to save {ScenePath}");

            RegisterInBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Dune Drift] Gameplay scene generated at {ScenePath}.");
        }

        // ------------------------------------------------------------------ player prefab

        private static GameObject GetOrCreatePlayerPrefab(Sprite rider, Sprite board, Material spriteMat,
                                                          PhysicsMaterial2D physicsMat, int groundLayer, int playerLayer)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (existing != null) return existing;

            var root = new GameObject("Player") { tag = "Player", layer = playerLayer };
            try
            {
                var body = root.AddComponent<Rigidbody2D>();
                body.bodyType = RigidbodyType2D.Dynamic;
                body.mass = 1f;
                body.gravityScale = 2.5f;
                body.linearDamping = 0f;
                body.angularDamping = 0f;
                body.interpolation = RigidbodyInterpolation2D.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
                body.sleepMode = RigidbodySleepMode2D.NeverSleep;
                body.freezeRotation = true;

                var circle = root.AddComponent<CircleCollider2D>();
                circle.radius = ColliderRadius;
                circle.sharedMaterial = physicsMat;

                var sensor = root.AddComponent<GroundSensor>();
                SetLayerMask(sensor, "groundMask", 1 << groundLayer);
                var input = root.AddComponent<PlayerInputHandler>();
                var controller = root.AddComponent<PlayerController>();

                // Visual root pivots at the board/ground contact point so tilting looks natural.
                var visual = new GameObject("Visual") { layer = playerLayer };
                visual.transform.SetParent(root.transform, false);
                visual.transform.localPosition = new Vector3(0f, -ColliderRadius, 0f);

                var boardGo = new GameObject("Sandboard") { layer = playerLayer };
                boardGo.transform.SetParent(visual.transform, false);
                boardGo.transform.localPosition = new Vector3(0f, board.bounds.extents.y, 0f);
                var boardRenderer = boardGo.AddComponent<SpriteRenderer>();
                boardRenderer.sprite = board;
                boardRenderer.sharedMaterial = spriteMat;
                boardRenderer.sortingOrder = 11;

                var riderGo = new GameObject("Rider") { layer = playerLayer };
                riderGo.transform.SetParent(visual.transform, false);
                riderGo.transform.localPosition = new Vector3(0f, board.bounds.size.y * 0.8f, 0f);
                var riderRenderer = riderGo.AddComponent<SpriteRenderer>();
                riderRenderer.sprite = rider;
                riderRenderer.sharedMaterial = spriteMat;
                riderRenderer.sortingOrder = 10;

                SetRef(controller, "visualRoot", visual.transform);
                SetRef(controller, "input", input);

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath, out bool success);
                if (!success || prefab == null) throw new InvalidOperationException("Failed to save Player prefab.");
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        // ------------------------------------------------------------------ assets

        private static Material GetOrCreateMaterial(string path)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            Shader shader = Shader.Find(UnlitSpriteShader);
            if (shader == null) throw new InvalidOperationException($"Shader '{UnlitSpriteShader}' not found. Is URP installed?");
            mat = new Material(shader) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static PhysicsMaterial2D GetOrCreatePhysicsMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(PhysicsMaterialPath);
            if (mat != null) return mat;
            mat = new PhysicsMaterial2D("Player_Frictionless") { friction = 0f, bounciness = 0f };
            AssetDatabase.CreateAsset(mat, PhysicsMaterialPath);
            return mat;
        }

        private static TerrainProfile GetOrCreateProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<TerrainProfile>(TerrainProfilePath);
            if (profile != null) return profile;
            profile = ScriptableObject.CreateInstance<RollingSlopeProfile>();
            AssetDatabase.CreateAsset(profile, TerrainProfilePath);
            return profile;
        }

        private static TerrainProfile GetOrCreateDuneProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<TerrainProfile>(DuneProfilePath);
            if (profile != null) return profile;
            profile = ScriptableObject.CreateInstance<DuneProfile>();
            AssetDatabase.CreateAsset(profile, DuneProfilePath);
            return profile;
        }

        /// <summary>
        /// Non-destructively adds components introduced after the prefab was first generated
        /// (currently PlayerVisuals). Existing components and tuned values are left untouched.
        /// </summary>
        private static void UpgradePlayerPrefab()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                bool changed = false;
                Transform visual = root.transform.Find("Visual");
                if (visual == null) throw new InvalidOperationException("Player prefab has no 'Visual' child.");

                if (visual.GetComponent<PlayerVisuals>() == null)
                {
                    var visuals = visual.gameObject.AddComponent<PlayerVisuals>();
                    SetRef(visuals, "controller", root.GetComponent<PlayerController>());
                    Transform rider = visual.Find("Rider"), board = visual.Find("Sandboard");
                    if (rider != null) SetRef(visuals, "rider", rider);
                    if (board != null) SetRef(visuals, "board", board);
                    changed = true;
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath, out bool ok);
                    if (!ok) throw new InvalidOperationException("Failed to upgrade Player prefab.");
                    Debug.Log("[Dune Drift] Player prefab upgraded (added PlayerVisuals).");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void EnsureFolders()
        {
            foreach (string folder in Folders)
            {
                if (AssetDatabase.IsValidFolder(folder)) continue;
                string parent = System.IO.Path.GetDirectoryName(folder)?.Replace('\\', '/');
                AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(folder));
            }
        }

        private static void RegisterInBuildSettings(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == path);
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        internal static T Load<T>(string path) where T : UnityEngine.Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new InvalidOperationException($"Expected {typeof(T).Name} at {path} but none was found.");
            return asset;
        }

        private static bool AssetExists(string path) => !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets));

        // ------------------------------------------------------------------ serialized field helpers

        /// <summary>Assigns a private [SerializeField] object reference, failing loudly if the field was renamed.</summary>
        internal static void SetRef(UnityEngine.Object component, string field, UnityEngine.Object value)
        {
            var so = new SerializedObject(component);
            SerializedProperty prop = so.FindProperty(field)
                ?? throw new InvalidOperationException($"{component.GetType().Name} has no serialized field '{field}'.");
            if (value == null) throw new InvalidOperationException($"Refusing to assign null to {component.GetType().Name}.{field}.");
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (prop.objectReferenceValue != value)
                throw new InvalidOperationException($"{component.GetType().Name}.{field} did not accept the assigned {value.GetType().Name}.");
        }

        internal static void SetLayerMask(UnityEngine.Object component, string field, int mask)
        {
            var so = new SerializedObject(component);
            SerializedProperty prop = so.FindProperty(field)
                ?? throw new InvalidOperationException($"{component.GetType().Name} has no serialized field '{field}'.");
            prop.intValue = mask;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
