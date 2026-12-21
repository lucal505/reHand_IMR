using System.Linq;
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
    /// Creates the calibration prefab, puts it into the open house scene and tells the drinking exercise
    /// where to place its coaster. Safe to run again. Save the scene afterwards.
    /// </summary>
    public static class CalibrationBuilder
    {
        private const string PrefabFolder = "Assets/ReHand/Prefabs/Calibration";
        private const string PanelPrefab = "Assets/ReHand/Prefabs/UI/VrPanel.prefab";
        private const string DiningTable = "SM_LPI_Table_Dining_01.001";
        private const string Vase = "SM_LPI_Decor_Vase_01.001";
        // The vase stood straight ahead, where the glass goes for someone with a long reach. It moves to the side.
        private static readonly Vector2 OldVaseXZ = new Vector2(-0.85f, 5.70f);
        private static readonly Vector2 NewVaseXZ = new Vector2(-1.10f, 5.15f);

        [MenuItem("ReHand/Build Calibration")]
        public static void Build()
        {
            var panelPrefab = AssetDatabase.LoadAssetAtPath<VrPanel>(PanelPrefab);
            GameObject table = GameObject.Find(DiningTable);
            var exercise = Object.FindAnyObjectByType<GraspDrinkExercise>(FindObjectsInactive.Include);
            Station dining = Object.FindObjectsByType<Station>(FindObjectsInactive.Include).FirstOrDefault(s => s.Id == "dining_table");
            if (panelPrefab == null || table == null || exercise == null || dining == null)
            {
                Debug.LogError("[ReHand] Open house.unity and run 'Build UI Prefabs' and 'Build Stations' first.");
                return;
            }
            if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder("Assets/ReHand/Prefabs", "Calibration");

            CalibrationManager prefab = PrefabParts.BuildPrefab<CalibrationManager>(PrefabFolder, "CalibrationManager", m => BuildManager(m, panelPrefab));
            AssetDatabase.SaveAssets();

            if (Object.FindAnyObjectByType<CalibrationManager>(FindObjectsInactive.Include) == null)
                PrefabUtility.InstantiatePrefab(prefab.gameObject);

            exercise.SetReachPlacement(dining.Seat, table.GetComponentInChildren<Renderer>());
            EditorUtility.SetDirty(exercise);

            GameObject vase = GameObject.Find(Vase);
            Vector3 position = vase != null ? vase.transform.position : Vector3.zero;
            // Only from its old place, so that moving it by hand is not undone.
            if (vase != null && Vector2.Distance(new Vector2(position.x, position.z), OldVaseXZ) < 0.05f)
            {
                vase.transform.position = new Vector3(NewVaseXZ.x, position.y, NewVaseXZ.y);
                PrefabUtility.RecordPrefabInstancePropertyModifications(vase.transform);
            }
            EditorSceneManager.MarkSceneDirty(exercise.gameObject.scene);
            Debug.Log("[ReHand] Calibration built. Save the scene to keep it.");
        }

        private static void BuildManager(CalibrationManager manager, VrPanel panelPrefab)
        {
            var panel = manager.GetComponentInChildren<VrPanel>(true);
            if (panel == null)
                panel = ((GameObject)PrefabUtility.InstantiatePrefab(panelPrefab.gameObject, manager.transform)).GetComponent<VrPanel>();
            manager.SetParts(panel, BuildGhostArm(manager.transform));
        }

        /// <summary>1 m from the shoulder to the fingertip, along +Z. CalibrationManager scales it.</summary>
        private static Transform BuildGhostArm(Transform parent)
        {
            Transform arm = PrefabParts.Child(parent, "GhostArm");
            Material material = PrefabParts.TransparentMaterial("M_GhostArm", new Color(0.45f, 0.85f, 1f, 0.4f), 0);
            Segment(arm, "UpperArm", 0f, 0.42f, 0.14f, material);
            Segment(arm, "Forearm", 0.38f, 0.76f, 0.11f, material);
            Segment(arm, "Hand", 0.72f, 0.90f, 0.12f, material);
            Segment(arm, "Finger", 0.86f, 1f, 0.035f, material);
            arm.gameObject.SetActive(false);
            return arm;
        }

        private static void Segment(Transform arm, string name, float from, float to, float thickness, Material material)
        {
            Transform segment = PrefabParts.Primitive(arm, name, PrimitiveType.Capsule, material).transform;
            // A capsule is 2 units long along Y and 1 unit thick.
            segment.localPosition = new Vector3(0f, 0f, (from + to) * 0.5f);
            segment.localRotation = Quaternion.Euler(90f, 0f, 0f);
            segment.localScale = new Vector3(thickness, (to - from) * 0.5f, thickness);
        }
    }
}
