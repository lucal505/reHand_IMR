using System;
using System.Collections.Generic;
using System.Linq;
using Oculus.Interaction;
using ReHand.Core;
using ReHand.Exercises;
using ReHand.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static ReHand.EditorTools.PrefabParts;
using GoalType = ReHand.Exercises.GraspScenario.GoalType;
using Object = UnityEngine.Object;

namespace ReHand.EditorTools
{
    /// <summary>
    /// Creates the grasp scenarios and connects them to the grasp exercise of the open house scene: a prefab for the
    /// dining table and one for the washbasin, which also gets a tap within reach and is cleared of other things.
    /// The glass and its coaster stay the ones in the scene. Safe to run again. Save the scene afterwards.
    /// </summary>
    public static class GraspStationBuilder
    {
        private const string PrefabFolder = "Assets/ReHand/Prefabs/Grasp";
        private const string MeshFolder = "Assets/ReHand/Meshes";
        private const string LpiFolder = "Assets/LowPolyInteriorsFree/Prefabs/";
        private const string DiningTable = "SM_LPI_Table_Dining_01.001";
        private const string Vanity = "SM_LPI_Bath_Vanity_01.001";
        private const string Mug = "SM_LPI_Bath_Mug_01.001";
        private const string Glass = "Glass_Water";
        private const string Coaster = "Coaster_DiningTable";

        // Switched off, not deleted: they fill the washbasin.
        private static readonly string[] Clutter =
        {
            "SM_LPI_Plant_Cactus_01.001", "SM_LPI_Bath_Dispenser_01.002", "SM_LPI_Decor_Tray_01.003", "SM_LPI_Ware_StorageJar_01.003",
        };

        // Details on the surface of an object.
        private static readonly string[] NoOutline = { "Outline", "Label", "Band", "Stem" };

        private const float SnapRadius = 0.10f;
        private const float OutlineWidth = 0.004f;
        private const float BowlScale = 0.75f;
        private static readonly Vector2 LabelSize = new Vector2(0.27f, 0.085f);

        [MenuItem("ReHand/Build Grasp Station")]
        public static void Build()
        {
            Station[] stations = Object.FindObjectsByType<Station>(FindObjectsInactive.Include);
            Station dining = stations.FirstOrDefault(s => s.Id == "dining_table"), bathroom = stations.FirstOrDefault(s => s.Id == "bathroom");
            var exercise = Object.FindAnyObjectByType<GraspExercise>(FindObjectsInactive.Include);
            GameObject table = GameObject.Find(DiningTable), vanity = GameObject.Find(Vanity), mug = GameObject.Find(Mug);
            GraspObject glass = Object.FindObjectsByType<GraspObject>(FindObjectsInactive.Include).FirstOrDefault(g => g.name == Glass);
            PlacementSpot coaster = Object.FindObjectsByType<PlacementSpot>(FindObjectsInactive.Include).FirstOrDefault(p => p.name == Coaster);
            if (dining == null || bathroom == null || exercise == null || table == null || vanity == null || mug == null || glass == null || coaster == null)
            {
                Debug.LogError("[ReHand] Open house.unity and run 'Build Stations' first: a station, the glass, the grasp exercise, the dining table or the washbasin is missing.");
                return;
            }
            if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder("Assets/ReHand/Prefabs", "Grasp");
            if (!AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.CreateFolder("Assets/ReHand", "Meshes");

            Transform tablePrefab = BuildPrefab<GraspSet>(PrefabFolder, "GraspDiningTable", s => BuildDining(s.transform)).transform;
            Vector3 mugInVanity = vanity.transform.InverseTransformPoint(mug.transform.position);
            Transform sinkPrefab = BuildPrefab<GraspSet>(PrefabFolder, "GraspWashbasin", s => BuildBathroom(s.transform, vanity, mugInVanity)).transform;
            AssetDatabase.SaveAssets();

            Transform tableSet = Instance(tablePrefab, dining.Content.transform);
            // Not in the content of the station: the tap is part of the house, whoever is there.
            Transform sinkSet = Instance(sinkPrefab, bathroom.transform);
            sinkSet.SetPositionAndRotation(vanity.transform.position, vanity.transform.rotation);
            PrefabUtility.RecordPrefabInstancePropertyModifications(sinkSet);

            BuildDrinking(tableSet, glass, coaster, exercise);
            var surface = table.GetComponentInChildren<Renderer>();
            foreach (GraspScenario s in tableSet.GetComponentsInChildren<GraspScenario>(true)) Connect(s, dining.Seat, surface);
            foreach (GraspScenario s in sinkSet.GetComponentsInChildren<GraspScenario>(true)) Connect(s, bathroom.Seat, null);

            string[] order = { "drink_water", "spoon_to_pot", "apple_to_bowl", "teabox_to_tray", "toothpaste_to_cup", "turn_tap" };
            GraspScenario[] scenarios = tableSet.GetComponentsInChildren<GraspScenario>(true)
                .Concat(sinkSet.GetComponentsInChildren<GraspScenario>(true)).OrderBy(s => Array.IndexOf(order, s.Id)).ToArray();
            exercise.SetScenarios(scenarios, tableSet.GetComponentInChildren<FloatingLabel>(true));
            exercise.Repetitions = scenarios.Length * exercise.RepetitionsPerScenario;
            exercise.name = "GraspExercise";
            EditorUtility.SetDirty(exercise);

            // The tap at the back is out of reach; the new model has none.
            vanity.GetComponent<MeshRenderer>().enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(vanity.GetComponent<MeshRenderer>());
            foreach (string name in Clutter)
            {
                Transform thing = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).FirstOrDefault(t => t.name == name);
                if (thing == null) continue;
                thing.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(thing.gameObject);
            }

            EditorSceneManager.MarkSceneDirty(exercise.gameObject.scene);
            Debug.Log("[ReHand] Grasp scenarios built. Save the scene to keep them.");
        }

        private static Transform Instance(Transform prefab, Transform parent)
        {
            Transform instance = parent.Find(prefab.name);
            return instance != null ? instance : ((GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject, parent)).transform;
        }

        /// <summary>The seat and the table are only in the scene. The rest of the layout comes from the prefab.</summary>
        private static void Connect(GraspScenario scenario, SeatAnchor seat, Renderer table)
        {
            Set(scenario, "_seat", p => p.objectReferenceValue = seat);
            Set(scenario, "_table", p => p.objectReferenceValue = table);
            PrefabUtility.RecordPrefabInstancePropertyModifications(scenario);
        }

        // ---------------------------------------------------------------- dining table

        /// <summary>The scenario is in the prefab, the glass and its coaster are in the scene.</summary>
        private static void BuildDrinking(Transform set, GraspObject glass, PlacementSpot coaster, GraspExercise exercise)
        {
            var scenario = set.Find("DrinkWater").GetComponent<GraspScenario>();
            scenario.SetObjects(glass, coaster, coaster, null, glass.gameObject, coaster.gameObject);
            scenario.SetDrinking(exercise.GetComponent<MouthZone>(), glass.transform.Find("WaterLevel"));
            Set(scenario, "_goalRoot", p => p.objectReferenceValue = coaster.transform);
            AddOutline(glass, glass.transform.Find("Body"));
            PrefabUtility.RecordPrefabInstancePropertyModifications(scenario);
        }

        private static void BuildDining(Transform root)
        {
            Scenario(root, "DrinkWater", "drink_water", "cylinder", GoalType.DrinkThenPlace, Texts.GraspDrink);

            GraspScenario spoonScenario = Scenario(root, "SpoonToPot", "spoon_to_pot", "pinch", GoalType.Place, Texts.GraspSpoon);
            Transform spoon = SortStationBuilder.Spoon(spoonScenario.transform);
            // At least 3 cm thick, so it can be pinched.
            Collider(spoon, new Vector3(0.05f, 0.03f, 0.22f));
            Transform pot = Child(spoonScenario.transform, "Pot");
            SortStationBuilder.PotModel(pot);
            Place(spoonScenario, spoon, "spoon", pot, "cutlery_pot", SortStationBuilder.PotMiddle, 0.15f, 0.001f, 0.115f,
                new Vector3(0.026f, SortStationBuilder.PotMiddle, 0f), Quaternion.Euler(0f, 0f, -9f) * SortStationBuilder.Upright);

            GraspScenario appleScenario = Scenario(root, "AppleToBowl", "apple_to_bowl", "sphere", GoalType.Place, Texts.GraspApple);
            Transform apple = Apple(appleScenario.transform);
            Transform bowl = Child(appleScenario.transform, "Bowl");
            Transform bowlModel = Model(bowl, "14_Decor/SM_LPI_Decor_Bowl_01");
            bowlModel.localScale = Vector3.one * BowlScale;
            float bottom = 0.014f * BowlScale;
            Place(appleScenario, apple, "apple", bowl, "fruit_bowl", bottom, 0.12f, bottom + 0.012f, 0.125f, new Vector3(0f, bottom, 0f), Quaternion.identity);

            GraspScenario boxScenario = Scenario(root, "TeaBoxToTray", "teabox_to_tray", "box", GoalType.Place, Texts.GraspTeaBox);
            Transform box = TeaBox(boxScenario.transform);
            Transform tray = Child(boxScenario.transform, "Tray");
            Tray(tray);
            Place(boxScenario, box, "tea_box", tray, "tea_tray", 0.008f, 0.12f, 0.0095f, 0.09f, new Vector3(0f, 0.008f, 0f), Quaternion.identity);

            Label(root);
        }

        private static Transform Apple(Transform parent)
        {
            Transform apple = Child(parent, "Apple");
            Transform body = LitPrimitive(apple, "Body", PrimitiveType.Sphere, LitMaterial("M_GraspApple", new Color(0.80f, 0.10f, 0.09f), 0f, 0.45f));
            body.localPosition = new Vector3(0f, 0.0375f, 0f);
            body.localScale = Vector3.one * 0.075f;
            Transform stem = LitPrimitive(apple, "Stem", PrimitiveType.Cylinder, LitMaterial("M_SortTray", new Color(0.55f, 0.36f, 0.24f), 0f, 0.3f));
            stem.localPosition = new Vector3(0.002f, 0.080f, 0f);
            stem.localRotation = Quaternion.Euler(0f, 0f, -12f);
            stem.localScale = new Vector3(0.005f, 0.009f, 0.005f);
            var collider = GetOrAdd<SphereCollider>(apple.gameObject);
            collider.center = body.localPosition;
            collider.radius = 0.0375f;
            return apple;
        }

        private static Transform TeaBox(Transform parent)
        {
            Transform box = Child(parent, "TeaBox");
            Box(box, "Body", new Vector3(0f, 0.045f, 0f), new Vector3(0.06f, 0.09f, 0.06f), LitMaterial("M_GraspTeaBox", new Color(0.16f, 0.45f, 0.30f), 0f, 0.25f));
            Box(box, "Label", new Vector3(0f, 0.050f, 0f), new Vector3(0.0608f, 0.036f, 0.0608f), LitMaterial("M_GraspTeaLabel", new Color(0.95f, 0.88f, 0.70f), 0f, 0.2f));
            var collider = GetOrAdd<BoxCollider>(box.gameObject);
            collider.center = new Vector3(0f, 0.045f, 0f);
            collider.size = new Vector3(0.06f, 0.09f, 0.06f);
            return box;
        }

        private static void Tray(Transform tray)
        {
            Box(tray, "Base", new Vector3(0f, 0.004f, 0f), new Vector3(0.17f, 0.008f, 0.17f), LitMaterial("M_SortTray", new Color(0.55f, 0.36f, 0.24f), 0f, 0.3f));
            // The mark: a light square where the box goes.
            Box(tray, "Mark", new Vector3(0f, 0.0083f, 0f), new Vector3(0.085f, 0.0006f, 0.085f), LitMaterial("M_GraspTeaLabel", new Color(0.95f, 0.88f, 0.70f), 0f, 0.2f));
        }

        // ---------------------------------------------------------------- washbasin
        // In the space of the washbasin model: X is the participant's right, Z points at the wall.

        private const float RimHeight = 0.85f;

        private static void BuildBathroom(Transform root, GameObject vanity, Vector3 mug)
        {
            Mesh[] parts = MeshParts.Split(vanity.GetComponent<MeshFilter>().sharedMesh, 2, b => b.center.y > 0.86f ? 1 : 0, out _);
            Transform model = Child(root, "Vanity");
            GetOrAdd<MeshFilter>(model.gameObject).sharedMesh = MeshParts.Save(parts[0], $"{MeshFolder}/GraspWashbasin_Vanity.asset");
            GetOrAdd<MeshRenderer>(model.gameObject).sharedMaterials = vanity.GetComponent<MeshRenderer>().sharedMaterials;

            GraspScenario paste = Scenario(root, "ToothpasteToCup", "toothpaste_to_cup", "lateral", GoalType.Place, Texts.GraspToothpaste);
            Transform tube = Tube(paste.transform);
            Transform cup = Child(paste.transform, "Cup");
            cup.localPosition = mug;
            // Cap down, against the side of the cup that the toothbrushes leave free.
            Place(paste, tube, "toothpaste", cup, "bathroom_cup", 0.088f, 0.14f, -0.002f, 0f,
                new Vector3(0f, 0.088f, 0.020f), Quaternion.Euler(6f, 0f, 0f) * Quaternion.Euler(90f, 0f, 0f));
            // Lying on the front edge.
            paste.StartSpot.transform.localPosition = new Vector3(0.08f, RimHeight, -0.168f);
            paste.StartSpot.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            tube.SetPositionAndRotation(paste.StartSpot.transform.position, paste.StartSpot.transform.rotation);

            Tap(root);
        }

        /// <summary>Lies on its pivot along Z, with the cap in front.</summary>
        private static Transform Tube(Transform parent)
        {
            Transform tube = Child(parent, "Toothpaste");
            Transform body = Child(tube, "Body");
            GetOrAdd<MeshFilter>(body.gameObject).sharedMesh = MeshParts.Save(TubeMesh(), $"{MeshFolder}/GraspToothpaste_Body.asset");
            GetOrAdd<MeshRenderer>(body.gameObject).sharedMaterial = LitMaterial("M_GraspToothpaste", new Color(0.93f, 0.95f, 0.97f), 0f, 0.5f);
            Transform cap = LitPrimitive(tube, "Cap", PrimitiveType.Cylinder, LitMaterial("M_GraspToothpasteCap", new Color(0.10f, 0.42f, 0.78f), 0f, 0.5f));
            cap.localPosition = new Vector3(0f, 0.015f, 0.060f);
            cap.localRotation = Quaternion.Euler(90f, 0f, 0f);
            cap.localScale = new Vector3(0.022f, 0.010f, 0.022f);
            Transform band = LitPrimitive(tube, "Band", PrimitiveType.Cylinder, cap.GetComponent<Renderer>().sharedMaterial);
            band.localPosition = new Vector3(0f, 0.015f, 0.012f);
            band.localRotation = Quaternion.Euler(90f, 0f, 0f);
            band.localScale = new Vector3(0.0405f, 0.012f, 0.0290f);
            Collider(tube, new Vector3(0.04f, 0.03f, 0.14f));
            return tube;
        }

        /// <summary>Round at the cap, flat at the other end.</summary>
        private static Mesh TubeMesh()
        {
            const int sides = 16;
            // Position along the tube, half width and half height.
            var rings = new[]
            {
                new Vector3(0.050f, 0.009f, 0.009f), new Vector3(0.044f, 0.0185f, 0.015f), new Vector3(0.010f, 0.0195f, 0.0128f),
                new Vector3(-0.060f, 0.020f, 0.003f), new Vector3(-0.070f, 0.020f, 0.0015f),
            };
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            Vector3 Point(Vector3 ring, int side)
            {
                float angle = side * 2f * Mathf.PI / sides;
                return new Vector3(Mathf.Cos(angle) * ring.y, 0.015f + Mathf.Sin(angle) * ring.z, ring.x);
            }
            void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                foreach (Vector3 v in new[] { a, b, c })
                {
                    triangles.Add(vertices.Count);
                    vertices.Add(v);
                }
            }
            for (int s = 0; s < sides; s++)
            {
                for (int r = 0; r < rings.Length - 1; r++)
                {
                    Vector3 a = Point(rings[r], s), b = Point(rings[r], s + 1), c = Point(rings[r + 1], s), d = Point(rings[r + 1], s + 1);
                    Triangle(a, c, b);
                    Triangle(b, c, d);
                }
                Vector3 front = new Vector3(0f, 0.015f, rings[0].x), back = new Vector3(0f, 0.015f, rings[rings.Length - 1].x);
                Triangle(front, Point(rings[0], s), Point(rings[0], s + 1));
                Triangle(back, Point(rings[rings.Length - 1], s + 1), Point(rings[rings.Length - 1], s));
            }
            var mesh = new Mesh { vertices = vertices.ToArray(), triangles = triangles.ToArray() };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void Tap(Transform root)
        {
            GraspScenario scenario = Scenario(root, "TurnTap", "turn_tap", "twist", GoalType.Turn, Texts.GraspTap);
            Material steel = LitMaterial("M_SortSteel", new Color(0.78f, 0.80f, 0.83f), 0.6f, 0.7f);

            // On the right edge, with the spout over the basin.
            Transform tap = Child(scenario.transform, "Tap");
            Model(tap, "08_Kitchen/SM_LPI_Kitchen_Tap_01");
            tap.localPosition = new Vector3(0.292f, RimHeight, 0.050f);
            tap.localRotation = Quaternion.Euler(0f, 90f, 0f);

            Transform water = LitPrimitive(scenario.transform, "Water", PrimitiveType.Cylinder, AssetDatabase.LoadAssetAtPath<Material>("Assets/ReHand/Materials/M_Water.mat"));
            water.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            water.localPosition = new Vector3(0.230f, 0.910f, 0.050f);
            water.localScale = new Vector3(0.014f, 0.158f, 0.014f);

            // The lever stands in front of it: 0 degrees points at the participant, 90 at the middle of the basin.
            Transform stand = Child(scenario.transform, "LeverStand");
            stand.localPosition = new Vector3(0.340f, RimHeight, -0.085f);
            stand.localRotation = Quaternion.Euler(0f, 180f, 0f);
            Transform foot = LitPrimitive(stand, "Foot", PrimitiveType.Cylinder, steel);
            foot.localPosition = new Vector3(0f, 0.004f, 0f);
            foot.localScale = new Vector3(0.055f, 0.004f, 0.055f);
            Transform post = LitPrimitive(stand, "Post", PrimitiveType.Cylinder, steel);
            post.localPosition = new Vector3(0f, 0.030f, 0f);
            post.localScale = new Vector3(0.030f, 0.030f, 0.030f);

            Transform lever = Child(stand, "Lever");
            lever.localPosition = new Vector3(0f, 0.075f, 0f);
            Transform bar = LitPrimitive(lever, "Bar", PrimitiveType.Cube, LitMaterial("M_GraspToothpasteCap", new Color(0.10f, 0.42f, 0.78f), 0f, 0.5f));
            bar.localPosition = new Vector3(0f, 0f, 0.045f);
            bar.localScale = new Vector3(0.03f, 0.03f, 0.12f);
            var collider = GetOrAdd<BoxCollider>(lever.gameObject);
            collider.center = bar.localPosition;
            collider.size = bar.localScale;

            GraspObject handle = GrabbableFactory.MakeTurning(lever.gameObject);
            Set(handle, "_itemId", p => p.stringValue = "tap_lever");
            var sound = GetOrAdd<AudioSource>(tap.gameObject);
            sound.playOnAwake = false;
            sound.loop = true;
            sound.spatialBlend = 1f;
            sound.minDistance = 0.5f;
            sound.volume = 0.5f;
            GetOrAdd<TurnHandle>(lever.gameObject).SetParts(water.gameObject, sound);
            water.gameObject.SetActive(false);
            AddOutline(handle, bar);
            // The tap belongs to the house, so nothing is hidden.
            scenario.SetObjects(handle, null, null, null);
        }

        // ---------------------------------------------------------------- scenarios

        private static GraspScenario Scenario(Transform root, string name, string id, string grip, GoalType goal, string instruction)
        {
            var scenario = GetOrAdd<GraspScenario>(Child(root, name).gameObject);
            scenario.SetTask(id, grip, goal, instruction);
            return scenario;
        }

        /// <summary>Makes the item graspable and adds the start and goal spots of a Place scenario.</summary>
        /// <param name="footprint">Half the depth of the largest thing, to keep it on the table.</param>
        /// <param name="restPosition">Where the item ends up, from the goal root.</param>
        private static void Place(GraspScenario scenario, Transform item, string itemId, Transform goalRoot, string spotId,
            float spotHeight, float snapHeight, float glowHeight, float footprint, Vector3 restPosition, Quaternion restRotation)
        {
            GraspObject grasp = GrabbableFactory.Make(item.gameObject);
            Set(grasp, "_itemId", p => p.stringValue = itemId);
            AddOutline(grasp, item);

            PlacementSpot start = Spot(Child(scenario.transform, "Start"), itemId + "_start", 0.12f);
            PlacementSpot goal = Spot(Child(goalRoot, "Spot"), spotId, snapHeight);
            goal.transform.localPosition = new Vector3(0f, spotHeight, 0f);
            Transform glow = LitPrimitive(goalRoot, "Highlight", PrimitiveType.Cylinder, AssetDatabase.LoadAssetAtPath<Material>("Assets/ReHand/Materials/M_SpotHighlight.mat"));
            glow.localPosition = new Vector3(0f, glowHeight, 0f);
            glow.localScale = new Vector3(0.17f, 0.001f, 0.17f);
            glow.gameObject.SetActive(false);
            Set(goal, "_highlight", p => p.objectReferenceValue = glow.gameObject);

            Transform rest = Child(goalRoot, "Rest");
            rest.localPosition = restPosition;
            rest.localRotation = restRotation;
            scenario.SetObjects(grasp, start, goal, rest, item.gameObject, goalRoot.gameObject);
            // The edge margin of the table is 3 cm.
            scenario.SetLayout(null, null, goalRoot, footprint + 0.03f);
            item.gameObject.SetActive(false);
            goalRoot.gameObject.SetActive(false);
        }

        private static PlacementSpot Spot(Transform at, string id, float snapHeight)
        {
            if (at.TryGetComponent(out PlacementSpot spot)) return spot;
            spot = at.gameObject.AddComponent<PlacementSpot>();
            spot.SnapRadius = SnapRadius;
            Set(spot, "_snapHeight", p => p.floatValue = snapHeight);
            Set(spot, "_spotId", p => p.stringValue = id);
            return spot;
        }

        /// <summary>Slightly larger copies of the parts, seen only from the inside: what sticks out is the outline.</summary>
        private static void AddOutline(GraspObject item, Transform partsRoot)
        {
            Material material = TransparentMaterial("M_GraspOutline", new Color(0.20f, 0.45f, 0.70f, 0.35f), -10);
            material.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Front);
            var outlines = new List<Renderer>();
            foreach (MeshFilter part in partsRoot.GetComponentsInChildren<MeshFilter>(true).Where(f => Array.IndexOf(NoOutline, f.name) < 0))
            {
                Transform outline = Child(part.transform, "Outline");
                Bounds bounds = part.sharedMesh.bounds;
                Vector3 scale = part.transform.lossyScale, grown = Vector3.one;
                for (int axis = 0; axis < 3; axis++)
                    {
                    float growth = 2f * OutlineWidth / Mathf.Max(0.001f, bounds.size[axis] * Mathf.Abs(scale[axis]));
                    // Rounded, so building again gives the same prefab.
                    grown[axis] = 1f + Mathf.Round(growth * 1000f) / 1000f;
                }
                outline.localScale = grown;
                outline.localPosition = bounds.center - Vector3.Scale(grown, bounds.center);
                GetOrAdd<MeshFilter>(outline.gameObject).sharedMesh = part.sharedMesh;
                var renderer = GetOrAdd<MeshRenderer>(outline.gameObject);
                renderer.sharedMaterials = Enumerable.Repeat(material, part.sharedMesh.subMeshCount).ToArray();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                outlines.Add(renderer);
            }
            var proximity = GetOrAdd<ProximityOutline>(item.gameObject);
            proximity.SetParts(outlines.ToArray(), item.GetComponentInChildren<Collider>(true));
            EditorUtility.SetDirty(proximity);
            if (PrefabUtility.IsPartOfPrefabInstance(proximity)) PrefabUtility.RecordPrefabInstancePropertyModifications(proximity);
        }

        private static void Label(Transform root)
        {
            var label = GetOrAdd<FloatingLabel>(Child(root, "Label").gameObject);
            Transform content = Child(label.transform, "Content");
            Renderer plate = Primitive(content, "Background", PrimitiveType.Cube, OpaqueMaterial("M_UiPanel", new Color(0.07f, 0.09f, 0.12f)));
            plate.transform.localScale = new Vector3(LabelSize.x, LabelSize.y, 0.006f);
            TMP_Text text = Text(content, "Text", 0.024f, TextAlignmentOptions.Center, FontStyles.Normal);
            text.rectTransform.localPosition = new Vector3(0f, 0f, -0.004f);
            text.rectTransform.sizeDelta = LabelSize - new Vector2(0.01f, 0.01f);
            label.SetParts(content.gameObject, text);
            content.gameObject.SetActive(false);
        }

        // ---------------------------------------------------------------- parts

        private static Transform Model(Transform parent, string prefabName)
        {
            Transform model = parent.Find("Model");
            if (model != null) return model;
            string path = LpiFolder + prefabName + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) throw new InvalidOperationException($"{path} is missing.");
            model = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, parent)).transform;
            model.name = "Model";
            model.localPosition = Vector3.zero;
            return model;
        }

        private static void Collider(Transform item, Vector3 size)
        {
            var box = GetOrAdd<BoxCollider>(item.gameObject);
            box.center = new Vector3(0f, size.y * 0.5f, 0f);
            box.size = size;
        }

        private static void Box(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            Transform box = LitPrimitive(parent, name, PrimitiveType.Cube, material);
            box.localPosition = position;
            box.localScale = size;
        }
    }
}
