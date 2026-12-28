using System;
using System.Linq;
using ReHand.Core;
using ReHand.Exercises;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReHand.EditorTools
{
    /// <summary>
    /// Creates the reach station, and turns five real objects of the open house scene into reach targets: the hallway
    /// door, a kitchen drawer, a kitchen cabinet, the bathroom cup and the desk lamp.
    /// Each target prefab is a copy of the house model cut into parts, so it can open. It is put on the original, whose
    /// own renderer is switched off. Safe to run again: it keeps the component values people changed. Save the scene afterwards.
    /// </summary>
    public static class ReachStationBuilder
    {
        private const string PrefabFolder = "Assets/ReHand/Prefabs/Reach";
        private const string MeshFolder = "Assets/ReHand/Meshes";
        private const float TimeoutSeconds = 10f;
        private const float DelaySeconds = 1f;

        // The parts a model is cut into.
        private const int Body = 0, Moving = 1, Glowing = 2;

        // The object's own direction towards the participant.
        private static readonly Quaternion FrontIsForward = Quaternion.identity;
        private static readonly Quaternion FrontIsBack = Quaternion.Euler(0f, 180f, 0f);

        [MenuItem("ReHand/Build Reach Station")]
        public static void Build()
        {
            Station hallway = Object.FindObjectsByType<Station>(FindObjectsInactive.Include).FirstOrDefault(s => s.Id == "hallway");
            if (hallway == null)
            {
                Debug.LogError("[ReHand] Open house.unity and run 'Build Stations' first: there is no hallway station.");
                return;
            }
            if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder("Assets/ReHand/Prefabs", "Reach");
            if (!AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.CreateFolder("Assets/ReHand", "Meshes");

            // The numbers are positions in the models, in metres.
            AddTarget("ReachDoor", "hallway_door", "SM_LPI_Open_DoorSet_01.003", FrontIsForward,
                b => b.size.x > 0.85f || Mathf.Abs(b.center.x) > 0.43f ? Body // frame, hinges, strike plate
                    : b.center.z > 0.02f && Mathf.Abs(b.center.y - 1.048f) < 0.02f ? Glowing : Moving,
                // Ajar, away from the participant.
                new Vector3(0.445f, 0f, 0f), Vector3.zero, new Vector3(0f, -12f, 0f));

            AddTarget("ReachDrawer", "kitchen_drawer", "SM_LPI_Kitchen_Island_01.001", FrontIsBack,
                b => b.size.x > 0.65f || b.center.x < 0.3f || Mathf.Abs(b.center.y - 0.736f) > 0.02f ? Body
                    : b.center.z < -0.44f ? Glowing : Moving,
                Vector3.zero, new Vector3(0f, 0f, -0.05f), Vector3.zero,
                // The sides of the drawer. Inside the island until it slides out.
                (target, moving) => Box(moving, "Box", new Vector3(0.6f, 0.736f, -0.375f), new Vector3(0.54f, 0.18f, 0.066f), "M_ReachWood", new Color(0.78f, 0.60f, 0.42f)));

            AddTarget("ReachCabinet", "kitchen_cabinet", "SM_LPI_Kitchen_Base_01.001", FrontIsBack,
                b => b.center.z > -0.25f ? Body : b.center.z < -0.28f ? Glowing : Moving,
                new Vector3(0.147f, 0f, -0.28f), Vector3.zero, new Vector3(0f, -30f, 0f),
                // The model is solid; this makes it look open. Inside the door until it swings.
                (target, moving) => Box(target.transform, "Inside", new Vector3(0f, 0.49f, -0.252f), new Vector3(0.26f, 0.69f, 0.004f), "M_ReachInside", new Color(0.16f, 0.13f, 0.11f)));

            AddTarget("ReachCup", "bathroom_cup", "SM_LPI_Bath_Mug_01.001", FrontIsBack,
                b => Glowing,
                Vector3.zero, new Vector3(0f, 0.03f, 0f), Vector3.zero,
                // The cup, not the toothbrushes.
                (target, moving) => SetTouch(target, FrontIsBack, new Bounds(new Vector3(0f, 0.053f, 0f), new Vector3(0.088f, 0.105f, 0.088f))),
                ReachTarget.Hop());

            AddTarget("ReachLamp", "desk_lamp", "SM_LPI_Light_Desk_01.001", FrontIsBack,
                b => b.size.x > 0.13f && b.center.y > 0.2f ? Glowing : Body,
                Vector3.zero, Vector3.zero, Vector3.zero, AddLampLight);

            ReachExercise station = PrefabParts.BuildPrefab<ReachExercise>(PrefabFolder, "ReachStation", BuildStation);
            AssetDatabase.SaveAssets();

            if (hallway.Content.GetComponentInChildren<ReachExercise>(true) == null)
                PrefabUtility.InstantiatePrefab(station.gameObject, hallway.Content.transform);
            EditorSceneManager.MarkSceneDirty(hallway.gameObject.scene);
            Debug.Log("[ReHand] Reach station and its five house objects built. Save the scene to keep them.");
        }

        private static void BuildStation(ReachExercise exercise)
        {
            SeatAnchor seat = PrefabParts.GetOrAdd<SeatAnchor>(PrefabParts.Child(exercise.transform, "ReachSeat").gameObject);
            // The home seat comes from the station it is placed in, the targets from the scene.
            exercise.SetSceneObjects(null, seat, Array.Empty<ReachTarget>());

            if (exercise.TryGetComponent(out ExerciseFeedback feedback)) return;
            feedback = exercise.gameObject.AddComponent<ExerciseFeedback>();
            exercise.GetComponent<AudioSource>().playOnAwake = false;
            exercise.RepetitionTimeoutSeconds = TimeoutSeconds;
            exercise.DelayBetweenRepetitions = DelaySeconds;
            var serialized = new SerializedObject(exercise);
            serialized.FindProperty("_exerciseId").stringValue = "reach";
            serialized.FindProperty("_feedback").objectReferenceValue = feedback;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------------------------------------------------------- targets

        /// <summary>Builds the prefab from the house object and puts it in the object's place.</summary>
        /// <param name="partOf">Says for each loose piece of the model whether it is Body, Moving or Glowing.</param>
        /// <param name="pivot">What the moving part turns around.</param>
        private static void AddTarget(string name, string id, string houseObject, Quaternion front, Func<Bounds, int> partOf,
            Vector3 pivot, Vector3 move, Vector3 turn, Action<ReachTarget, Transform> addExtras = null, AnimationCurve curve = null)
        {
            GameObject original = GameObject.Find(houseObject);
            if (original == null || !original.TryGetComponent(out MeshFilter filter))
            {
                Debug.LogError($"[ReHand] The house has no '{houseObject}', so there is no {id} to reach for.");
                return;
            }
            var originalRenderer = original.GetComponent<MeshRenderer>();
            Mesh[] meshes = MeshParts.Split(filter.sharedMesh, 3, partOf, out Bounds[] bounds);

            ReachTarget prefab = PrefabParts.BuildPrefab<ReachTarget>(PrefabFolder, name, target =>
            {
                bool isNew = string.IsNullOrEmpty(target.ItemId);
                Transform moving = PrefabParts.Child(target.transform, "Moving");
                moving.localPosition = pivot;
                Part(target.transform, "Body", meshes[Body], name, Vector3.zero, originalRenderer);
                Part(moving, "Front", meshes[Moving], name, -pivot, originalRenderer);
                Renderer glowing = Part(moving, "Handle", meshes[Glowing], name, -pivot, originalRenderer);

                bool moves = move != Vector3.zero || turn != Vector3.zero;
                target.SetParts(glowing, GlowMaterial(), moves ? moving : null, target.GetComponentInChildren<Light>(true));
                SetTouch(target, front, bounds[Glowing], id);
                if (isNew) target.SetReaction(move, turn, curve ?? ReachTarget.ThereAndBack());
                addExtras?.Invoke(target, moving);
            });

            if (original.GetComponentInChildren<ReachTarget>(true) == null)
                PrefabUtility.InstantiatePrefab(prefab.gameObject, original.transform);
            // The collider of the original stays.
            originalRenderer.enabled = false;
        }

        private static void SetTouch(ReachTarget target, Quaternion front, Bounds part, string id = null)
        {
            Transform point = PrefabParts.Child(target.transform, "TouchPoint");
            point.localPosition = part.center;
            point.localRotation = front;
            target.SetTouch(id ?? target.ItemId, point, part.size);
        }

        private static void AddLampLight(ReachTarget target, Transform moving)
        {
            Transform bulb = PrefabParts.Child(target.transform, "Light");
            bulb.localPosition = target.transform.Find("TouchPoint").localPosition + Vector3.down * 0.08f;
            if (!bulb.TryGetComponent(out Light light))
            {
                light = bulb.gameObject.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.90f, 0.70f);
                light.range = 2f;
                light.intensity = 0.3f;
                light.shadows = LightShadows.None;
            }
            light.enabled = false;
            target.SetParts(target.transform.Find("Moving/Handle").GetComponent<Renderer>(), GlowMaterial(), null, light);
        }

        // ---------------------------------------------------------------- parts

        /// <summary>One part of the model, looking like the original. Null if the model has no such part.</summary>
        private static Renderer Part(Transform parent, string name, Mesh mesh, string target, Vector3 position, MeshRenderer original)
        {
            if (mesh == null) return null;
            Transform part = PrefabParts.Child(parent, name);
            part.localPosition = position;
            PrefabParts.GetOrAdd<MeshFilter>(part.gameObject).sharedMesh = MeshParts.Save(mesh, $"{MeshFolder}/{target}_{name}.asset");
            var renderer = PrefabParts.GetOrAdd<MeshRenderer>(part.gameObject);
            renderer.sharedMaterials = original.sharedMaterials;
            renderer.shadowCastingMode = original.shadowCastingMode;
            renderer.receiveShadows = original.receiveShadows;
            return renderer;
        }

        private static void Box(Transform parent, string name, Vector3 position, Vector3 size, string material, Color color)
        {
            Transform box = PrefabParts.Primitive(parent, name, PrimitiveType.Cube, PrefabParts.OpaqueMaterial(material, color)).transform;
            box.localPosition = position;
            box.localScale = size;
        }

        /// <summary>Lit, so the shape of the part stays visible, with its own light on top.</summary>
        private static Material GlowMaterial()
        {
            Material material = PrefabParts.OpaqueMaterial("M_ReachGlow", Color.white);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (material.shader == lit) return material;
            material.shader = lit;
            material.SetColor("_EmissionColor", Color.white);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
