using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectC.Client.Editor
{
    public sealed class BattleSelectionPreviewWindow : EditorWindow
    {
        private const string ScenePath = "Assets/Scenes/Previews/BattleSelectionPreview.unity";

        [MenuItem("ProjectC/UI/Selection and Defense Preview")]
        public static void Open() => GetWindow<BattleSelectionPreviewWindow>("Selection Preview");

        private void OnGUI()
        {
            EditorGUILayout.HelpBox("UI-only fixture. No server connection or game commands.\nPlay the preview scene. Keys 1–5 also change modes.", MessageType.Info);
            if (!EditorApplication.isPlaying && GUILayout.Button("Open preview scene"))
            {
                EditorSceneManager.OpenScene(ScenePath);
            }
            using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
            {
                foreach (BattleSelectionPreviewDriver.PreviewMode mode in System.Enum.GetValues(typeof(BattleSelectionPreviewDriver.PreviewMode)))
                {
                    if (GUILayout.Button(mode.ToString()))
                    {
                        var driver = Object.FindFirstObjectByType<BattleSelectionPreviewDriver>();
                        if (driver != null)
                        {
                            driver.ShowMode(mode);
                        }
                    }
                }
            }
        }
    }
}
