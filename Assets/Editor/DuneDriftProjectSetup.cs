using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;

namespace DuneDrift.EditorTools
{
    /// <summary>
    /// Idempotent project configuration: layers, player/orientation settings and render pipeline.
    /// Safe to run repeatedly; it only adds or sets what DUNE DRIFT needs and leaves everything else alone.
    /// </summary>
    public static class DuneDriftProjectSetup
    {
        public const string GroundLayer = "Ground";
        public const string PlayerLayer = "Player";
        public const string CollectibleLayer = "Collectible";
        public const string HazardLayer = "Hazard";
        public const string ProductName = "Dune Drift";
        public const string BundleId = "com.dunedrift.game";
        private const string UrpAssetPath = "Assets/Settings/UniversalRP.asset";

        [MenuItem("Dune Drift/1. Configure Project Settings", priority = 1)]
        public static void ConfigureProject()
        {
            EnsureLayer(GroundLayer);
            EnsureLayer(PlayerLayer);
            ConfigureContentLayers();
            // Render order: Background (sky, parallax) < Default (terrain, props) < Player < Foreground.
            EnsureSortingLayer("Background", beforeDefault: true);
            EnsureSortingLayer("Player", beforeDefault: false);
            EnsureSortingLayer("Foreground", beforeDefault: false);
            ConfigurePlayerSettings();
            EnsureRenderPipeline();
            AssetDatabase.SaveAssets();
            Debug.Log("[Dune Drift] Project settings configured.");
        }

        /// <summary>Returns the index of a layer, creating it in the first free user slot if missing.</summary>
        public static int EnsureLayer(string layerName)
        {
            int existing = LayerMask.NameToLayer(layerName);
            if (existing >= 0) return existing;

            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            // Slots 0-5 are reserved/built-in in Unity 6 (3 is user but kept free for the user).
            for (int i = 6; i < layers.arraySize; i++)
            {
                SerializedProperty slot = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(slot.stringValue)) continue;
                slot.stringValue = layerName;
                tagManager.ApplyModifiedPropertiesWithoutUndo();
                Debug.Log($"[Dune Drift] Created layer '{layerName}' at index {i}.");
                return i;
            }

            throw new System.InvalidOperationException($"No free layer slot available for '{layerName}'.");
        }

        /// <summary>Coins and hazards are triggers that only ever interact with the player.</summary>
        private static void ConfigureContentLayers()
        {
            int player = EnsureLayer(PlayerLayer);
            foreach (string name in new[] { CollectibleLayer, HazardLayer })
            {
                int layer = EnsureLayer(name);
                for (int other = 0; other < 32; other++)
                    Physics2D.IgnoreLayerCollision(layer, other, other != player);
            }
        }

        /// <summary>Adds a sorting layer if missing, either just before "Default" or at the end.</summary>
        public static void EnsureSortingLayer(string layerName, bool beforeDefault)
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tagManager.FindProperty("m_SortingLayers");
            int defaultIndex = 0;
            var usedIds = new System.Collections.Generic.HashSet<long>();
            for (int i = 0; i < layers.arraySize; i++)
            {
                SerializedProperty el = layers.GetArrayElementAtIndex(i);
                string n = el.FindPropertyRelative("name").stringValue;
                if (n == layerName) return;
                if (n == "Default") defaultIndex = i;
                usedIds.Add(el.FindPropertyRelative("uniqueID").longValue);
            }

            int insertAt = beforeDefault ? defaultIndex : layers.arraySize;
            layers.InsertArrayElementAtIndex(insertAt);
            SerializedProperty added = layers.GetArrayElementAtIndex(insertAt);
            added.FindPropertyRelative("name").stringValue = layerName;
            long id;
            var rnd = new System.Random(layerName.GetHashCode());
            do { id = rnd.Next(1, int.MaxValue); } while (usedIds.Contains(id));
            added.FindPropertyRelative("uniqueID").longValue = id;
            SerializedProperty locked = added.FindPropertyRelative("locked");
            if (locked != null) locked.boolValue = false;
            tagManager.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[Dune Drift] Created sorting layer '{layerName}'.");
        }

        private static void ConfigurePlayerSettings()
        {
            PlayerSettings.productName = ProductName;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, BundleId);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, BundleId);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, BundleId);

            // Landscape only, either way up.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            // Desktop: windowed 16:9 by default, resizable.
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = false;
        }

        private static void EnsureRenderPipeline()
        {
            var urp = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(UrpAssetPath);
            if (urp == null)
            {
                Debug.LogWarning($"[Dune Drift] URP asset not found at {UrpAssetPath}; render pipeline left unchanged.");
                return;
            }
            if (GraphicsSettings.defaultRenderPipeline == null)
                GraphicsSettings.defaultRenderPipeline = urp;
        }
    }
}
