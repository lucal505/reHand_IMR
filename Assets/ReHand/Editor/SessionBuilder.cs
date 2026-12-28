using ReHand.Core;
using ReHand.Exercises;
using ReHand.Session;
using ReHand.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ReHand.EditorTools
{
    /// <summary>
    /// Creates the session prefab, puts it into the open house scene, and turns off everything that used to start by
    /// itself. Safe to run again: it keeps the steps and settings of the prefab. Save the scene afterwards.
    /// </summary>
    public static class SessionBuilder
    {
        private const string PrefabFolder = "Assets/ReHand/Prefabs/Session";
        private const string PanelPrefab = "Assets/ReHand/Prefabs/UI/VrPanel.prefab";

        [MenuItem("ReHand/Build Session")]
        public static void Build()
        {
            var panelPrefab = AssetDatabase.LoadAssetAtPath<VrPanel>(PanelPrefab);
            if (panelPrefab == null || Object.FindAnyObjectByType<StationManager>(FindObjectsInactive.Include) == null)
            {
                Debug.LogError("[ReHand] Open house.unity and run 'Build UI Prefabs' and 'Build Stations' first.");
                return;
            }
            if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder("Assets/ReHand/Prefabs", "Session");

            SessionManager prefab = PrefabParts.BuildPrefab<SessionManager>(PrefabFolder, "SessionManager", manager =>
            {
                var panel = manager.GetComponentInChildren<VrPanel>(true);
                if (panel == null)
                    panel = ((GameObject)PrefabUtility.InstantiatePrefab(panelPrefab.gameObject, manager.transform)).GetComponent<VrPanel>();
                manager.SetPanel(panel);
            });
            if (Object.FindAnyObjectByType<SessionManager>(FindObjectsInactive.Include) == null)
                PrefabUtility.InstantiatePrefab(prefab.gameObject);

            foreach (ExerciseBase exercise in Object.FindObjectsByType<ExerciseBase>(FindObjectsInactive.Include))
                TurnOff(exercise, "_autoStart");
            foreach (DataLogger logger in Object.FindObjectsByType<DataLogger>(FindObjectsInactive.Include))
                TurnOff(logger, "_autoStartSession");
            AssetDatabase.SaveAssets();

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[ReHand] Session built. Save the scene to keep it.");
        }

        /// <summary>In the prefab if there is one, and in the scene only if that isn't enough.</summary>
        private static void TurnOff(Component component, string property)
        {
            Component source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(component);
            foreach (Component c in new[] { source, component })
            {
                if (c == null) continue;
                if (!new SerializedObject(c).FindProperty(property).boolValue) continue;
                PrefabParts.Set(c, property, p => p.boolValue = false);
                if (c == source) PrefabUtility.SavePrefabAsset(c.transform.root.gameObject);
            }
        }
    }
}
