using System;
using System.Collections.Generic;
using DuneDrift.Audio;
using DuneDrift.Core;
using DuneDrift.Gameplay;
using DuneDrift.Player;
using DuneDrift.UI;
using DuneDrift.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static DuneDrift.EditorTools.GameplaySceneBuilder;

namespace DuneDrift.EditorTools
{
    /// <summary>
    /// Builds the vertical-slice layer on top of the gameplay and environment: course content (coins and
    /// obstacles), difficulty, audio, the uGUI interface and EventSystem. Also validates the finished scene
    /// for missing references.
    /// </summary>
    public static class DemoBuilder
    {
        public const string TitleFontPath = "Assets/Art/Fonts/JosefinSans-Variable.ttf";   // display (thin, tracked)
        public const string UiFontPath = "Assets/Art/Fonts/Poppins-SemiBold.ttf";          // UI text and numbers

        public static void EnsureAssets()
        {
            AudioSynthesizer.EnsureLibrary();
            ProceduralArt.Coin();
            ProceduralArt.Bramble();
            ProceduralArt.UiRounded();
            ProceduralArt.UiCircle();
            ProceduralArt.UiPauseIcon();
            ProceduralArt.UiVignette();
        }

        /// <summary>Adds a body-sized trigger so coins are collected by the whole rider, not just the board.</summary>
        public static void UpgradePlayerPickup(string prefabPath)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                if (root.transform.Find("PickupZone") != null) return;
                var zone = new GameObject("PickupZone") { layer = root.layer };
                zone.transform.SetParent(root.transform, false);
                var capsule = zone.AddComponent<CapsuleCollider2D>();
                capsule.isTrigger = true;
                capsule.direction = CapsuleDirection2D.Vertical;
                capsule.size = new Vector2(0.7f, 1.5f);
                capsule.offset = new Vector2(0f, 0.45f);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool ok);
                if (!ok) throw new InvalidOperationException("Failed to add PickupZone to the Player prefab.");
                Debug.Log("[Dune Drift] Player prefab upgraded with a coin pickup zone.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        public static void Build(Camera cam, GameObject player, TerrainGenerator terrain, GameManager gm, ScoreSystem score)
        {
            var controller = player.GetComponent<PlayerController>();
            var input = player.GetComponent<PlayerInputHandler>();
            Material spriteUnlit = Load<Material>(EnvironmentBuilder.SpriteUnlitPath);
            Material spriteLit = Load<Material>(EnvironmentBuilder.SpriteLitPath);
            Material glow = Load<Material>(EnvironmentBuilder.ParticlesGlowPath);

            // --- Difficulty + course content
            var courseGo = new GameObject("Course");
            var difficulty = courseGo.AddComponent<DifficultyDirector>();
            SetRef(difficulty, "gameManager", gm);
            SetRef(difficulty, "player", controller);
            var course = courseGo.AddComponent<CourseDirector>();
            SetRef(course, "terrain", terrain);
            SetRef(course, "difficulty", difficulty);
            SetRef(course, "score", score);
            SetRef(course, "coinSprite", ProceduralArt.Coin());
            SetRef(course, "coinGlowSprite", Load<Sprite>(ProceduralArt.Root + "/Sky/SoftGlow.png"));
            SetRef(course, "coinMaterial", spriteUnlit);
            SetRef(course, "obstacleMaterial", spriteLit);
            SetRef(course, "sparkleMaterial", glow);

            Sprite[] rocks = ProceduralArt.Rocks(), cacti = ProceduralArt.Cacti();
            var so = new SerializedObject(course);
            SerializedProperty types = so.FindProperty("obstacleTypes");
            types.arraySize = 3;
            SetType(types.GetArrayElementAtIndex(0), "Rock", ObstacleKind.Rock, new[] { rocks[0], rocks[1] }, new Vector2(0.6f, 0.85f),
                    new Vector2(0.72f, 0.78f), 0.08f, 0.5f, new Color(0.40f, 0.24f, 0.21f), 0f, 1f);
            SetType(types.GetArrayElementAtIndex(1), "Small cactus", ObstacleKind.Cactus, new[] { cacti[1], cacti[0] }, new Vector2(0.75f, 1.05f),
                    new Vector2(0.55f, 0.85f), 0.04f, 0f, new Color(0.26f, 0.42f, 0.27f), 210f, 0.9f);
            SetType(types.GetArrayElementAtIndex(2), "Thorn bramble", ObstacleKind.Bramble, new[] { ProceduralArt.Bramble() }, new Vector2(0.5f, 0.6f),
                    new Vector2(0.8f, 0.7f), 0.05f, 0.8f, new Color(0.33f, 0.20f, 0.17f), 330f, 0.7f);
            so.ApplyModifiedPropertiesWithoutUndo();

            // --- Audio
            var audioGo = new GameObject("Audio");
            var audio = audioGo.AddComponent<AudioManager>();
            SetRef(audio, "library", AudioSynthesizer.EnsureLibrary());
            SetRef(audio, "gameManager", gm);
            SetRef(audio, "player", controller);
            SetRef(audio, "course", course);

            // --- UI (screen-space camera: renders with the 2D pipeline, so captures include it)
            var uiGo = new GameObject("UI", typeof(RectTransform)) { layer = 5 };
            var canvas = uiGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;
            canvas.sortingLayerName = "Foreground";
            canvas.sortingOrder = 500;
            var scaler = uiGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = UIStyle.ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;   // landscape: scale by height, layouts designed to fit 4:3 → 21:9 widths
            uiGo.AddComponent<GraphicRaycaster>();
            var ui = uiGo.AddComponent<GameUIController>();
            ui.BuildLayout(gm, score, course, controller, input, canvas, Load<Font>(TitleFontPath), Load<Font>(UiFontPath), ProceduralArt.UiRounded(), ProceduralArt.UiCircle(),
                           ProceduralArt.Coin(), ProceduralArt.UiPauseIcon(), ProceduralArt.UiVignette());

            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();
        }

        private static void SetType(SerializedProperty t, string name, ObstacleKind kind, Sprite[] sprites, Vector2 height, Vector2 hitbox,
                                    float sink, float slopeAlign, Color tint, float unlock, float weight)
        {
            t.FindPropertyRelative("name").stringValue = name;
            t.FindPropertyRelative("kind").enumValueIndex = (int)kind;
            SerializedProperty arr = t.FindPropertyRelative("sprites");
            arr.arraySize = sprites.Length;
            for (int i = 0; i < sprites.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
            t.FindPropertyRelative("heightRange").vector2Value = height;
            t.FindPropertyRelative("hitbox").vector2Value = hitbox;
            t.FindPropertyRelative("sink").floatValue = sink;
            t.FindPropertyRelative("slopeAlign").floatValue = slopeAlign;
            t.FindPropertyRelative("tint").colorValue = tint;
            t.FindPropertyRelative("unlockDistance").floatValue = unlock;
            t.FindPropertyRelative("weight").floatValue = weight;
        }

        /// <summary>Throws if any serialized object reference in the scene points at a missing object.</summary>
        public static void ValidateScene(Scene scene)
        {
            var problems = new List<string>();
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Component c in root.GetComponentsInChildren<Component>(true))
            {
                if (c == null) { problems.Add($"Missing script on {root.name}"); continue; }
                var so = new SerializedObject(c);
                SerializedProperty p = so.GetIterator();
                while (p.NextVisible(true))
                {
                    if (p.propertyType == SerializedPropertyType.ObjectReference && p.objectReferenceValue == null && p.objectReferenceInstanceIDValue != 0)
                        problems.Add($"{c.gameObject.name}/{c.GetType().Name}.{p.propertyPath}");
                }
            }
            if (problems.Count > 0) throw new InvalidOperationException("Missing references:\n" + string.Join("\n", problems));
            Debug.Log("[Dune Drift] Scene validation passed: no missing scripts or references.");
        }
    }
}
