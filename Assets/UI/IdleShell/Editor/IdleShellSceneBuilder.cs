using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell.Editor
{
    /// <summary>
    /// Menu: CTRL-ZED ▸ Idle Shell ▸ Create Scene. Builds a new scene for the UI Toolkit shell
    /// (camera + UIDocument + ShellController) and its PanelSettings. Existing scenes are not touched.
    /// </summary>
    public static class IdleShellSceneBuilder
    {
        private const string Root = "Assets/UI/IdleShell";
        private const string ShellUxml = Root + "/Layouts/Shell.uxml";
        private const string ThemePath = Root + "/IdleShellTheme.tss";
        private const string PanelSettingsPath = Root + "/IdleShellPanelSettings.asset";
        private const string SceneFolder = "Assets/Scenes/IdleShell";
        private const string ScenePath = SceneFolder + "/IdleShell.unity";

        [MenuItem("CTRL-ZED/Idle Shell/Create Scene", priority = 0)]
        public static void CreateScene()
        {
            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Idle Shell", $"{ScenePath} already exists. Replace it?", "Replace", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            if (AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(ShellUxml) == null)
            {
                Debug.LogError($"Idle Shell: {ShellUxml} not found.");
                return;
            }
            GetOrCreatePanelSettings();
            AssetDatabase.SaveAssets();

            // NewScene unloads unused assets, so load the references only after it.
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(ShellUxml);

            var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraGo.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(0x08, 0x0C, 0x26, 0xFF);
            cameraGo.transform.position = new Vector3(0f, 0f, -10f);

            var uiGo = new GameObject("Idle Shell UI");
            var doc = uiGo.AddComponent<UIDocument>();
            doc.panelSettings = panel;
            doc.visualTreeAsset = uxml;
            uiGo.AddComponent<ShellController>();

            if (!AssetDatabase.IsValidFolder(SceneFolder))
                AssetDatabase.CreateFolder("Assets/Scenes", "IdleShell");
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"Idle Shell: created {ScenePath}. Press Play to try it. (Not added to Build Settings.)");
        }

        [MenuItem("CTRL-ZED/Idle Shell/Open Scene", priority = 1)]
        public static void OpenScene()
        {
            if (!File.Exists(ScenePath))
            {
                CreateScene();
                return;
            }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("CTRL-ZED/Idle Shell/Reset Stub Saves", priority = 20)]
        public static void ResetStubSaves()
        {
            for (int i = 0; i < 3; i++)
            {
                PlayerPrefs.DeleteKey("CtrlZed.IdleShell.v2.Slot" + i);
                PlayerPrefs.DeleteKey("CtrlZed.IdleShell.Slot" + i);   // pre-10-stage saves
            }
            PlayerPrefs.Save();
            Debug.Log("Idle Shell: stub save slots cleared (slot 1 returns to the sample save).");
        }

        private static PanelSettings GetOrCreatePanelSettings()
        {
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (panel != null) return panel;

            panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1600, 900);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0.5f;
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            AssetDatabase.CreateAsset(panel, PanelSettingsPath);
            return panel;
        }
    }
}
