using System.IO;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using ReHand.Core;
using ReHand.Exercises;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReHand.EditorTools
{
    /// <summary>
    /// Menu: ReHand > Build Glass Exercise.
    /// (Re)creates Assets/ReHand/Prefabs/GlassExercise.prefab (glass of water + coaster + GlassDrinkExercise)
    /// and places one instance on the table in front of the dining-table seat.
    /// Safe to run again: it rebuilds the prefab and moves the existing instance.
    /// </summary>
    public static class GlassExerciseBuilder
    {
        private const string Root = "Assets/ReHand";
        private const string PrefabPath = Root + "/Prefabs/GlassExercise.prefab";
        private const string MaterialsFolder = Root + "/Materials";
        private const string ScenePath = "Assets/Scenes/house.unity";
        private const string InstanceName = "GlassExercise";

        // Glass: 7 cm wide, 12 cm tall tumbler.
        private const float GlassRadius = 0.035f;
        private const float GlassHeight = 0.12f;
        private const float CoasterRadius = 0.05f;
        private const float CoasterThickness = 0.006f;

        /// <summary>Distance from the seat (head position, seen from above) to the coaster, in metres.</summary>
        private const float CoasterDistanceFromSeat = 0.45f;

        [MenuItem("ReHand/Build Glass Exercise", priority = 10)]
        public static void BuildMenu()
        {
            var instance = Build();
            if (instance != null)
            {
                Selection.activeGameObject = instance;
                EditorGUIUtility.PingObject(instance);
            }
        }

        /// <summary>
        /// Batch-mode entry point: opens the house scene, builds the exercise and saves.
        /// Unity.exe -batchmode -quit -projectPath . -executeMethod ReHand.EditorTools.GlassExerciseBuilder.BuildFromCommandLine
        /// </summary>
        public static void BuildFromCommandLine()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var instance = Build();
            if (instance == null) throw new System.Exception("[ReHand] Glass exercise build failed.");
            EditorSceneManager.SaveScene(instance.scene);
            AssetDatabase.SaveAssets();
        }

        public static GameObject Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[ReHand] Exit Play Mode before building the glass exercise.");
                return null;
            }

            var prefab = BuildPrefab();
            return PlaceInScene(prefab);
        }

        private static GameObject BuildPrefab()
        {
            EnsureFolder(MaterialsFolder);
            EnsureFolder(Root + "/Prefabs");

            var glassMat = TransparentMaterial("M_Glass", new Color(0.85f, 0.95f, 1f, 0.28f), 0.9f);
            var waterMat = TransparentMaterial("M_Water", new Color(0.35f, 0.65f, 0.95f, 0.55f), 0.8f);
            var coasterMat = OpaqueMaterial("M_Coaster", new Color(0.62f, 0.45f, 0.30f));
            var ringMat = OpaqueMaterial("M_CoasterRing", new Color(0.55f, 0.55f, 0.55f), emission: true);

            var root = new GameObject(InstanceName);
            try
            {
                var audio = root.AddComponent<AudioSource>();
                audio.playOnAwake = false;
                audio.spatialBlend = 1f;
                audio.minDistance = 0.5f;

                // --- Coaster (its top surface is where the glass bottom sits) ---
                var coaster = new GameObject("Coaster");
                coaster.transform.SetParent(root.transform, false);

                var ring = Primitive(PrimitiveType.Cylinder, "HighlightRing", coaster.transform, ringMat);
                ring.transform.localScale = new Vector3((CoasterRadius + 0.012f) * 2f, 0.0015f, (CoasterRadius + 0.012f) * 2f);
                ring.transform.localPosition = new Vector3(0f, 0.0015f, 0f);

                var disc = Primitive(PrimitiveType.Cylinder, "Disc", coaster.transform, coasterMat);
                disc.transform.localScale = new Vector3(CoasterRadius * 2f, CoasterThickness * 0.5f, CoasterRadius * 2f);
                disc.transform.localPosition = new Vector3(0f, CoasterThickness * 0.5f, 0f);

                var coasterTop = new GameObject("CoasterTop");
                coasterTop.transform.SetParent(coaster.transform, false);
                coasterTop.transform.localPosition = new Vector3(0f, CoasterThickness, 0f);

                // --- Glass (pivot at the bottom centre) ---
                var glass = new GameObject("Glass");
                glass.transform.SetParent(root.transform, false);
                glass.transform.localPosition = coasterTop.transform.localPosition;

                var rb = glass.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;
                rb.interpolation = RigidbodyInterpolation.None;

                var col = glass.AddComponent<CapsuleCollider>();
                col.direction = 1;
                col.radius = GlassRadius;
                col.height = GlassHeight;
                col.center = new Vector3(0f, GlassHeight * 0.5f, 0f);

                var body = Primitive(PrimitiveType.Cylinder, "Body", glass.transform, glassMat);
                body.transform.localScale = new Vector3(GlassRadius * 2f, GlassHeight * 0.5f, GlassRadius * 2f);
                body.transform.localPosition = new Vector3(0f, GlassHeight * 0.5f, 0f);
                body.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

                var waterPivot = new GameObject("WaterLevel");
                waterPivot.transform.SetParent(glass.transform, false);
                waterPivot.transform.localPosition = new Vector3(0f, 0.006f, 0f);
                float waterHeight = GlassHeight * 0.75f;
                var water = Primitive(PrimitiveType.Cylinder, "Water", waterPivot.transform, waterMat);
                water.transform.localScale = new Vector3((GlassRadius - 0.004f) * 2f, waterHeight * 0.5f, (GlassRadius - 0.004f) * 2f);
                water.transform.localPosition = new Vector3(0f, waterHeight * 0.5f, 0f);
                water.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

                var rim = new GameObject("Rim");
                rim.transform.SetParent(glass.transform, false);
                rim.transform.localPosition = new Vector3(0f, GlassHeight, 0f);

                // Interaction SDK: Grabbable + one interactable per interactor family on the rig.
                var transformer = glass.AddComponent<GrabFreeTransformer>();
                var grabbable = glass.AddComponent<Grabbable>();
                grabbable.InjectOptionalOneGrabTransformer(transformer);
                grabbable.InjectOptionalTwoGrabTransformer(transformer);
                grabbable.InjectOptionalRigidbody(rb);
                grabbable.InjectOptionalThrowWhenUnselected(false);
                grabbable.InjectOptionalKinematicWhileSelected(true);

                // Hands (pinch or palm), and controllers driving the synthetic hand ("Controller and Hand").
                var handGrab = glass.AddComponent<HandGrabInteractable>();
                handGrab.InjectRigidbody(rb);
                handGrab.InjectOptionalPointableElement(grabbable);

                // Controllers without hands ("Controller and No Hand": grip button).
                var grab = glass.AddComponent<GrabInteractable>();
                grab.InjectRigidbody(rb);
                grab.InjectOptionalPointableElement(grabbable);
                // No DistanceGrab interactables on purpose: the patient has to actually reach for the glass.

                // --- Exercise ---
                var exercise = root.AddComponent<GlassDrinkExercise>();
                var so = new SerializedObject(exercise);
                so.FindProperty("_exerciseId").stringValue = "grasp_drink";
                so.FindProperty("_itemId").stringValue = "glass_water";
                so.FindProperty("_glass").objectReferenceValue = grabbable;
                so.FindProperty("_coaster").objectReferenceValue = coasterTop.transform;
                so.FindProperty("_rim").objectReferenceValue = rim.transform;
                so.FindProperty("_water").objectReferenceValue = waterPivot.transform;
                so.FindProperty("_audio").objectReferenceValue = audio;
                so.FindProperty("_coasterHighlight").objectReferenceValue = ring.GetComponent<Renderer>();
                so.ApplyModifiedPropertiesWithoutUndo();

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok) Debug.LogError("[ReHand] Could not save " + PrefabPath);
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject PlaceInScene(GameObject prefab)
        {
            if (prefab == null) return null;

            var scene = EditorSceneManager.GetActiveScene();
            GameObject instance = null;
            foreach (var ex in Object.FindObjectsByType<GlassDrinkExercise>(FindObjectsInactive.Include))
            {
                if (ex.gameObject.scene == scene && PrefabUtility.GetCorrespondingObjectFromSource(ex.gameObject) == prefab)
                {
                    instance = ex.gameObject;
                    break;
                }
            }

            if (instance == null)
            {
                instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Undo.RegisterCreatedObjectUndo(instance, "Build Glass Exercise");
                var stations = GameObject.Find("Stations");
                if (stations != null) Undo.SetTransformParent(instance.transform, stations.transform, "Build Glass Exercise");
            }

            var seat = FindDiningSeat();
            if (seat != null)
            {
                Pose p = seat.FloorPose;
                Vector3 forward = p.rotation * Vector3.forward;
                Vector3 above = p.position + forward * CoasterDistanceFromSeat + Vector3.up * 2f;

                // RaycastAll is unordered: take the highest surface below the start point (the table top).
                Physics.SyncTransforms();
                float tableY = 0.75f;
                float best = float.NegativeInfinity;
                foreach (var hit in Physics.RaycastAll(above, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
                    if (!hit.collider.transform.IsChildOf(instance.transform)) best = Mathf.Max(best, hit.point.y);
                if (!float.IsNegativeInfinity(best)) tableY = best;

                Undo.RecordObject(instance.transform, "Build Glass Exercise");
                instance.transform.SetPositionAndRotation(
                    new Vector3(above.x, tableY, above.z),
                    // Coaster forward points away from the seat.
                    Quaternion.LookRotation(forward, Vector3.up));
            }
            else
            {
                Debug.LogWarning("[ReHand] No SeatAnchor 'dining_table' found; place GlassExercise on the table by hand.");
            }

            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[ReHand] Glass exercise built at {instance.transform.position}. Save the scene to keep it.", instance);
            return instance;
        }

        private static SeatAnchor FindDiningSeat()
        {
            SeatAnchor any = null;
            foreach (var s in Object.FindObjectsByType<SeatAnchor>(FindObjectsInactive.Include))
            {
                if (s.StationId == "dining_table" || s.name == "Seat_DiningTable") return s;
                any ??= s;
            }
            return any;
        }

        private static GameObject Primitive(PrimitiveType type, string name, Transform parent, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static Material OpaqueMaterial(string name, Color color, bool emission = false)
        {
            var mat = LoadOrCreate(name);
            mat.SetFloat("_Surface", 0f);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", 0.2f);
            if (emission)
            {
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                mat.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material TransparentMaterial(string name, Color color, float smoothness)
        {
            var mat = LoadOrCreate(name);
            mat.SetFloat("_Surface", 1f);   // Transparent
            mat.SetFloat("_Blend", 0f);     // Alpha
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetShaderPassEnabled("DepthOnly", false);
            mat.SetShaderPassEnabled("ShadowCaster", false);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material LoadOrCreate(string name)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)!.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
