using System;
using System.Linq;
using ReHand.Core;
using ReHand.Exercises;
using ReHand.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReHand.EditorTools
{
    /// <summary>
    /// Creates the sort station prefab from the kitchenware of the house and puts it on the kitchen island of the open
    /// scene. The pack has no loose spoon or knife, so they are made from the spoon in the cutlery pot and a handle of
    /// the knife block. Safe to run again: it keeps the component values people changed. Save the scene afterwards.
    /// </summary>
    public static class SortStationBuilder
    {
        private const string PrefabFolder = "Assets/ReHand/Prefabs/Sort";
        private const string MeshFolder = "Assets/ReHand/Meshes";
        private const string WareFolder = "Assets/LowPolyInteriorsFree/Prefabs/10_Kitchenware";
        private const string Island = "SM_LPI_Kitchen_Island_01.001";
        private const string SaladBowl = "SM_LPI_Ware_SaladBowl_01.001";
        private const float TimeoutSeconds = 30f;
        private const float SnapRadius = 0.10f;

        // The dinner plate is 27 cm wide: made a small plate, so it leaves room around it.
        private const float PlateScale = 0.75f;

        private static readonly Vector2 PanelSize = new Vector2(0.95f, 0.30f);
        private const float TitleMeters = 0.055f;
        private const float BodyMeters = 0.042f;

        // The models of the fork and the mug point the other way.
        private static readonly Quaternion Turned = Quaternion.Euler(0f, 180f, 0f);

        [MenuItem("ReHand/Build Sort Station")]
        public static void Build()
        {
            Station kitchen = Object.FindObjectsByType<Station>(FindObjectsInactive.Include).FirstOrDefault(s => s.Id == "kitchen");
            GameObject island = GameObject.Find(Island);
            if (kitchen == null || island == null)
            {
                Debug.LogError($"[ReHand] Open house.unity and run 'Build Stations' first: there is no kitchen station or no '{Island}'.");
                return;
            }
            if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder("Assets/ReHand/Prefabs", "Sort");
            if (!AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.CreateFolder("Assets/ReHand", "Meshes");

            var surface = island.GetComponent<Renderer>();
            SortExercise prefab = PrefabParts.BuildPrefab<SortExercise>(PrefabFolder, "SortStation", e => BuildStation(e, kitchen.Seat, surface));
            AssetDatabase.SaveAssets();

            var exercise = kitchen.Content.GetComponentInChildren<SortExercise>(true);
            if (exercise == null)
                exercise = ((GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject, kitchen.Content.transform)).GetComponent<SortExercise>();
            // The seat comes from the station; the island is only in the scene.
            exercise.SetReachPlacement(null, surface);
            PrefabUtility.RecordPrefabInstancePropertyModifications(exercise);

            Transform bowl = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).FirstOrDefault(t => t.name == SaladBowl);
            if (bowl == null) Debug.LogWarning($"[ReHand] '{SaladBowl}' not found: check that nothing else stands on the island.");
            else
            {
                bowl.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(bowl.gameObject);
            }

            EditorSceneManager.MarkSceneDirty(kitchen.gameObject.scene);
            Debug.Log("[ReHand] Sort station built. Save the scene to keep it.");
        }

        private static void BuildStation(SortExercise exercise, SeatAnchor seat, Renderer island)
        {
            Transform root = exercise.transform;
            bool isNew = !exercise.TryGetComponent(out ExerciseFeedback feedback);
            if (isNew)
            {
                feedback = exercise.gameObject.AddComponent<ExerciseFeedback>();
                exercise.GetComponent<AudioSource>().playOnAwake = false;
                exercise.RepetitionTimeoutSeconds = TimeoutSeconds;
                Set(exercise, "_exerciseId", p => p.stringValue = "sort");
                Set(exercise, "_feedback", p => p.objectReferenceValue = feedback);
            }

            Transform places = PrefabParts.Child(root, "Destinations");
            SortDestination rack = PlateRack(places), tray = MugTray(places), pot = CutleryPot(places);

            // The number after the category is how far in front of the seat the object lies at the start, in metres.
            Transform items = PrefabParts.Child(root, "Items");
            var sortItems = new[]
            {
                MakeItem(Ware(items, "Plate", "PlateDinner", Quaternion.identity, PlateScale), "plate", SortCategory.Plate, 0.405f,
                    // Upright on its edge, between the bars. The pivot is in the middle of the plate's underside.
                    rack, new Vector3(-0.0165f * PlateScale, PlateMiddle, 0f), Quaternion.Euler(0f, 0f, -90f)),
                // Handle on the right.
                MakeItem(Ware(items, "Mug", "Mug", Turned), "mug", SortCategory.Mug, 0.38f,
                    tray, new Vector3(0f, TrayHeight, 0f), Quaternion.identity),
                // Standing on their handles, leaning against the rim.
                MakeItem(Ware(items, "Fork", "Fork", Turned), "fork", SortCategory.Cutlery, 0.415f,
                    pot, new Vector3(-0.026f, PotMiddle, 0f), Quaternion.Euler(0f, 0f, 9f) * Upright),
                MakeItem(Knife(items), "knife", SortCategory.Cutlery, 0.415f,
                    pot, new Vector3(0f, PotMiddle, -0.024f), Quaternion.Euler(-9f, 0f, 0f) * Upright),
                MakeItem(Spoon(items), "spoon", SortCategory.Cutlery, 0.415f,
                    pot, new Vector3(0.026f, PotMiddle, 0f), Quaternion.Euler(0f, 0f, -9f) * Upright),
            };
            exercise.SetSceneObjects(sortItems, new[] { rack, tray, pot }, Panel(root));

            // Where everything goes for the default reach, so the prefab looks right in the Editor too.
            exercise.SetReachPlacement(seat, island);
            exercise.PlaceDestinations(Difficulty.Normal, new[] { 0, 1, 2 });
            exercise.SetReachPlacement(null, null);
            foreach (SortItem item in sortItems)
            {
                item.gameObject.SetActive(false);
                item.ShowGhost(false);
            }
        }

        // ---------------------------------------------------------------- items
        // Every item stands on its pivot. Cutlery points along Z, away from its handle.

        private static Transform Ware(Transform parent, string name, string ware, Quaternion turn, float scale = 1f)
        {
            Transform item = PrefabParts.Child(parent, name);
            Transform model = Model(item, ware);
            model.localRotation = turn;
            model.localScale = Vector3.one * scale;
            model.GetComponentInChildren<MeshCollider>(true).convex = true;
            return item;
        }

        private static Transform Spoon(Transform parent)
        {
            Transform item = PrefabParts.Child(parent, "Spoon");
            // In the pot the bowl lies flat on top of its handle.
            Mesh[] parts = MeshParts.Split(WareMesh("CutleryPot", out Material[] materials), 3,
                b => Near(b, -0.085f, 0.274f, -0.030f) ? 1 : Near(b, -0.051f, 0.188f, -0.015f) ? 2 : 0, out Bounds[] bounds);
            if (parts[1] == null || parts[2] == null) throw new InvalidOperationException("The cutlery pot has no spoon.");
            Vector3 along = bounds[1].center - bounds[2].center;
            Part(item, "Handle", parts[2], "SortSpoon", materials, bounds[2].center, along, new Vector3(0f, 0.008f, -0.035f));
            Part(item, "Bowl", parts[1], "SortSpoon", materials, bounds[1].center, Vector3.forward, new Vector3(0f, 0.010f, 0.070f));
            Collider(item, new Vector3(0.05f, 0.025f, 0.22f));
            return item;
        }

        private static Transform Knife(Transform parent)
        {
            Transform item = PrefabParts.Child(parent, "Knife");
            // The blades are hidden in the block, so the model has none.
            Mesh[] parts = MeshParts.Split(WareMesh("KnifeBlock", out Material[] materials), 2,
                b => Near(b, 0f, 0.242f, 0.052f) || Near(b, 0f, 0.300f, 0.076f) ? 1 : 0, out Bounds[] bounds);
            if (parts[1] == null) throw new InvalidOperationException("The knife block has no knife handle.");
            Vector3 toBlade = new Vector3(0f, 0.242f - 0.300f, 0.052f - 0.076f);
            Part(item, "Handle", parts[1], "SortKnife", materials, bounds[1].center, toBlade, new Vector3(0f, 0.012f, -0.045f));

            Material steel = LitMaterial("M_SortSteel", new Color(0.78f, 0.80f, 0.83f), 0.6f, 0.7f);
            Transform blade = LitPrimitive(item, "Blade", PrimitiveType.Cube, steel);
            blade.localPosition = new Vector3(0f, 0.012f, 0.065f);
            blade.localScale = new Vector3(0.020f, 0.003f, 0.10f);
            // A round tip: it is a table knife.
            Transform tip = LitPrimitive(item, "Tip", PrimitiveType.Cylinder, steel);
            tip.localPosition = new Vector3(0f, 0.012f, 0.115f);
            tip.localScale = new Vector3(0.020f, 0.0015f, 0.020f);
            Collider(item, new Vector3(0.035f, 0.025f, 0.24f));
            return item;
        }

        private static SortItem MakeItem(Transform item, string id, SortCategory category, float startForward,
            SortDestination destination, Vector3 restPosition, Quaternion restRotation)
        {
            // Before the factory, which would add a plain GraspObject.
            bool isNew = !item.TryGetComponent(out SortItem sortItem);
            if (isNew) sortItem = item.gameObject.AddComponent<SortItem>();
            sortItem.SetUp(category, Ghost(item, destination.transform, restPosition, restRotation), isNew ? startForward : sortItem.StartForward);
            Set(sortItem, "_itemId", p => p.stringValue = id);
            GrabbableFactory.Make(item.gameObject);
            return sortItem;
        }

        /// <summary>A see-through blue copy of the item, where it has to go.</summary>
        private static Transform Ghost(Transform item, Transform destination, Vector3 position, Quaternion rotation)
        {
            Transform ghost = PrefabParts.Child(destination, "Ghost_" + item.name);
            ghost.localPosition = position;
            ghost.localRotation = rotation;
            Material blue = PrefabParts.TransparentMaterial("M_SortGhost", new Color(0.20f, 0.55f, 1f, 0.40f), 0);
            foreach (MeshFilter source in item.GetComponentsInChildren<MeshFilter>(true))
            {
                Transform part = PrefabParts.Child(ghost, source.name);
                part.localPosition = item.InverseTransformPoint(source.transform.position);
                part.localRotation = Quaternion.Inverse(item.rotation) * source.transform.rotation;
                part.localScale = source.transform.lossyScale;
                PrefabParts.GetOrAdd<MeshFilter>(part.gameObject).sharedMesh = source.sharedMesh;
                var renderer = PrefabParts.GetOrAdd<MeshRenderer>(part.gameObject);
                renderer.sharedMaterials = Enumerable.Repeat(blue, source.sharedMesh.subMeshCount).ToArray();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            return ghost;
        }

        // ---------------------------------------------------------------- destinations

        private const float PlateMiddle = 0.115f, TrayHeight = 0.008f, PotMiddle = 0.150f;
        // Cutlery with the handle down.
        private static readonly Quaternion Upright = Quaternion.Euler(-90f, 0f, 0f);

        private static SortDestination PlateRack(Transform parent)
        {
            Transform rack = PrefabParts.Child(parent, "PlateRack");
            Material wood = LitMaterial("M_SortWood", new Color(0.72f, 0.53f, 0.35f), 0f, 0.2f);
            Box(rack, "Base", new Vector3(0f, 0.0075f, 0f), new Vector3(0.10f, 0.015f, 0.14f), wood);
            foreach (int side in new[] { -1, 1 })
                foreach (int end in new[] { -1, 1 })
                    Box(rack, $"Bar{(side < 0 ? "Left" : "Right")}{(end < 0 ? "Front" : "Back")}",
                        new Vector3(side * 0.028f, 0.07f, end * 0.05f), new Vector3(0.010f, 0.11f, 0.010f), wood);
            return MakeDestination(rack, SortCategory.Plate, "plate_rack", PlateMiddle, 0.15f, 0.016f, 0.085f);
        }

        private static SortDestination MugTray(Transform parent)
        {
            Transform tray = PrefabParts.Child(parent, "MugTray");
            Box(tray, "Base", new Vector3(0f, TrayHeight * 0.5f, 0f), new Vector3(0.16f, TrayHeight, 0.13f),
                LitMaterial("M_SortTray", new Color(0.55f, 0.36f, 0.24f), 0f, 0.3f));
            return MakeDestination(tray, SortCategory.Mug, "mug_tray", TrayHeight, 0.12f, TrayHeight + 0.001f, 0.08f);
        }

        private static SortDestination CutleryPot(Transform parent)
        {
            Transform pot = PrefabParts.Child(parent, "CutleryPot");
            // Only the pot: the utensils in the model would hide the blue cutlery.
            Mesh[] parts = MeshParts.Split(WareMesh("CutleryPot", out Material[] materials), 2,
                b => Near(b, -0.001f, 0.073f, 0.006f) || Near(b, -0.001f, 0.145f, 0.006f) ? 1 : 0, out Bounds[] bounds);
            if (parts[1] == null) throw new InvalidOperationException("The cutlery pot has no pot.");
            Vector3 middle = bounds[1].center;
            Part(pot, "Pot", parts[1], "SortPot", materials, middle, Vector3.forward, new Vector3(0f, middle.y, 0f));
            return MakeDestination(pot, SortCategory.Cutlery, "cutlery_pot", PotMiddle, 0.15f, 0.001f, 0.085f);
        }

        private static SortDestination MakeDestination(Transform root, SortCategory category, string spotId,
            float spotHeight, float snapHeight, float glowHeight, float footprint)
        {
            Transform spotRoot = PrefabParts.Child(root, "Spot");
            spotRoot.localPosition = new Vector3(0f, spotHeight, 0f);

            Transform glow = LitPrimitive(root, "Highlight", PrimitiveType.Cylinder,
                AssetDatabase.LoadAssetAtPath<Material>("Assets/ReHand/Materials/M_SpotHighlight.mat"));
            glow.localPosition = new Vector3(0f, glowHeight, 0f);
            glow.localScale = new Vector3(0.17f, 0.001f, 0.17f);
            glow.gameObject.SetActive(false);

            bool isNew = !spotRoot.TryGetComponent(out PlacementSpot spot);
            if (isNew)
            {
                spot = spotRoot.gameObject.AddComponent<PlacementSpot>();
                spot.SnapRadius = SnapRadius;
                Set(spot, "_snapHeight", p => p.floatValue = snapHeight);
                Set(spot, "_spotId", p => p.stringValue = spotId);
            }
            Set(spot, "_highlight", p => p.objectReferenceValue = glow.gameObject);

            if (root.TryGetComponent(out SortDestination destination)) destination.SetUp(category, spot, destination.Footprint);
            else
            {
                destination = root.gameObject.AddComponent<SortDestination>();
                destination.SetUp(category, spot, footprint);
            }
            return destination;
        }

        // ---------------------------------------------------------------- panel

        private static InfoPanel Panel(Transform root)
        {
            var panel = PrefabParts.GetOrAdd<InfoPanel>(PrefabParts.Child(root, "InfoPanel").gameObject);
            Transform content = PrefabParts.Child(panel.transform, "Content");
            Renderer plate = PrefabParts.Primitive(content, "Background", PrimitiveType.Cube,
                PrefabParts.OpaqueMaterial("M_UiPanel", new Color(0.07f, 0.09f, 0.12f)));
            plate.transform.localScale = new Vector3(PanelSize.x, PanelSize.y, 0.01f);
            TMP_Text title = PanelText(content, "Title", TitleMeters, FontStyles.Bold, 0.095f, 0.08f);
            TMP_Text body = PanelText(content, "Body", BodyMeters, FontStyles.Normal, -0.04f, 0.16f);
            title.text = Texts.SortTitle;
            body.text = Texts.SortInstruction;
            panel.SetParts(content.gameObject, title, body);
            return panel;
        }

        private static TMP_Text PanelText(Transform content, string name, float meters, FontStyles style, float y, float height)
        {
            TMP_Text text = PrefabParts.Text(content, name, meters, TextAlignmentOptions.Center, style);
            text.rectTransform.localPosition = new Vector3(0f, y, -0.006f);
            text.rectTransform.sizeDelta = new Vector2(PanelSize.x - 0.05f, height);
            return text;
        }

        // ---------------------------------------------------------------- parts

        private static GameObject WarePrefab(string ware)
        {
            string path = $"{WareFolder}/SM_LPI_Ware_{ware}_01.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) throw new InvalidOperationException($"{path} is missing.");
            return prefab;
        }

        private static Mesh WareMesh(string ware, out Material[] materials)
        {
            GameObject prefab = WarePrefab(ware);
            materials = prefab.GetComponentInChildren<MeshRenderer>().sharedMaterials;
            return prefab.GetComponentInChildren<MeshFilter>().sharedMesh;
        }

        private static Transform Model(Transform parent, string ware)
        {
            Transform model = parent.Find("Model");
            if (model != null) return model;
            model = ((GameObject)PrefabUtility.InstantiatePrefab(WarePrefab(ware), parent)).transform;
            model.name = "Model";
            model.localPosition = Vector3.zero;
            return model;
        }

        private static bool Near(Bounds piece, float x, float y, float z) =>
            Vector3.Distance(piece.center, new Vector3(x, y, z)) < 0.005f;

        /// <summary>Puts a piece cut out of a model at <paramref name="position"/>, with its direction <paramref name="along"/> on Z.</summary>
        private static void Part(Transform parent, string name, Mesh mesh, string item, Material[] materials, Vector3 center, Vector3 along, Vector3 position)
        {
            Transform part = PrefabParts.Child(parent, name);
            part.localRotation = Quaternion.FromToRotation(along, Vector3.forward);
            part.localPosition = position - part.localRotation * center;
            PrefabParts.GetOrAdd<MeshFilter>(part.gameObject).sharedMesh = MeshParts.Save(mesh, $"{MeshFolder}/{item}_{name}.asset");
            PrefabParts.GetOrAdd<MeshRenderer>(part.gameObject).sharedMaterials = materials;
        }

        private static void Collider(Transform item, Vector3 size)
        {
            var box = PrefabParts.GetOrAdd<BoxCollider>(item.gameObject);
            box.center = new Vector3(0f, size.y * 0.5f, 0f);
            box.size = size;
        }

        private static void Box(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            Transform box = LitPrimitive(parent, name, PrimitiveType.Cube, material);
            box.localPosition = position;
            box.localScale = size;
        }

        /// <summary>A primitive that casts shadows like the furniture around it.</summary>
        private static Transform LitPrimitive(Transform parent, string name, PrimitiveType type, Material material)
        {
            Renderer renderer = PrefabParts.Primitive(parent, name, type, material);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
            return renderer.transform;
        }

        private static Material LitMaterial(string name, Color color, float metallic, float smoothness)
        {
            Material material = PrefabParts.OpaqueMaterial(name, color);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (material.shader == lit) return material;
            material.shader = lit;
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void Set(Object target, string property, Action<SerializedProperty> set)
        {
            var serialized = new SerializedObject(target);
            set(serialized.FindProperty(property));
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
