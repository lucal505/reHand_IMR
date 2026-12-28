using System.Linq;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using ReHand.Core;
using ReHand.Exercises;
using ReHand.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ReHand.EditorTools
{
    /// <summary>
    /// Creates the station prefabs and puts the four stations into the open house scene. Safe to run again:
    /// it adds what is missing and puts the seats back on the positions below. Save the scene afterwards.
    /// </summary>
    public static class StationBuilder
    {
        private const string PrefabFolder = "Assets/ReHand/Prefabs/Stations";
        private const string KitchenIsland = "SM_LPI_Kitchen_Island_01.001";
        private const float KitchenSeatGap = 0.3f;
        // As close to the washbasin as the knees allow, so that everything on it is within reach.
        private static readonly Vector3 BathroomSeat = new Vector3(-6.10f, 0f, -0.87f);

        private const float MarkerWidth = 0.5f;
        private const float MarkerThickness = 0.01f;
        private const float LabelMeters = 0.06f;
        private static readonly Vector2 LabelSize = new Vector2(0.8f, 0.12f);

        // Room a seated person needs, used to look for furniture in the way.
        private const float BodyRadius = 0.2f;
        private const float BodyTop = 1.3f;

        [MenuItem("ReHand/Build Stations")]
        public static void Build()
        {
            GameObject stationsRoot = GameObject.Find("Stations");
            GameObject island = GameObject.Find(KitchenIsland);
            if (stationsRoot == null || island == null)
            {
                Debug.LogError($"[ReHand] Open house.unity first: 'Stations' or '{KitchenIsland}' is missing in the open scene.");
                return;
            }
            if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder("Assets/ReHand/Prefabs", "Stations");

            StationMarker marker = PrefabParts.BuildPrefab<StationMarker>(PrefabFolder, "StationMarker", BuildMarker);
            Station station = PrefabParts.BuildPrefab<Station>(PrefabFolder, "Station", s =>
                s.SetUp(s.DisplayName, null, PrefabParts.Child(s.transform, "Content").gameObject));
            StationManager manager = PrefabParts.BuildPrefab<StationManager>(PrefabFolder, "StationManager", m => BuildManager(m, marker));
            AssetDatabase.SaveAssets();

            Transform root = stationsRoot.transform;
            Station dining = PlaceStation(station, root, "DiningTable", "dining_table", Texts.DiningTable, new Vector3(-0.12f, 0f, 5.70f), 270f);
            PlaceStation(station, root, "Hallway", "hallway", Texts.Hallway, Vector3.zero, 90f);
            PlaceStation(station, root, "Bathroom", "bathroom", Texts.Bathroom, BathroomSeat, 180f);

            Bounds bounds = island.GetComponentInChildren<Renderer>().bounds;
            PlaceStation(station, root, "Kitchen", "kitchen", Texts.Kitchen, new Vector3(bounds.max.x + KitchenSeatGap, 0f, bounds.center.z), 270f);

            MoveGraspExercise(dining);
            if (Object.FindAnyObjectByType<StationManager>(FindObjectsInactive.Include) == null)
                PrefabUtility.InstantiatePrefab(manager.gameObject, root);

            Physics.SyncTransforms();
            foreach (Station s in root.GetComponentsInChildren<Station>(true)) CheckSeat(s);

            EditorSceneManager.MarkSceneDirty(stationsRoot.scene);
            Debug.Log("[ReHand] Stations built. Save the scene to keep them.");
        }

        // ---------------------------------------------------------------- prefabs

        private static void BuildMarker(StationMarker marker)
        {
            Transform root = marker.transform;
            Renderer disc = PrefabParts.Primitive(root, "Disc", PrimitiveType.Cylinder,
                PrefabParts.OpaqueMaterial("M_StationMarker", new Color(0.10f, 0.65f, 0.85f)));
            // A cylinder is 2 units tall and 1 unit wide.
            disc.transform.localPosition = new Vector3(0f, MarkerThickness * 0.5f, 0f);
            disc.transform.localScale = new Vector3(MarkerWidth, MarkerThickness * 0.5f, MarkerWidth);

            // A trigger, so it never bumps into the glass or the player.
            var collider = PrefabParts.GetOrAdd<MeshCollider>(disc.gameObject);
            collider.sharedMesh = disc.GetComponent<MeshFilter>().sharedMesh;
            collider.convex = true;
            collider.isTrigger = true;

            Transform sign = PrefabParts.Child(root, "Sign");
            Renderer plate = PrefabParts.Primitive(sign, "LabelPlate", PrimitiveType.Cube,
                PrefabParts.OpaqueMaterial("M_UiPanel", new Color(0.07f, 0.09f, 0.12f)));
            plate.transform.localScale = new Vector3(LabelSize.x, LabelSize.y, 0.01f);

            TMP_Text label = PrefabParts.Text(sign, "Label", LabelMeters, TextAlignmentOptions.Center, FontStyles.Bold);
            label.rectTransform.localPosition = new Vector3(0f, 0f, -0.006f);
            label.rectTransform.sizeDelta = LabelSize - new Vector2(0.04f, 0.02f);

            var surface = PrefabParts.GetOrAdd<ColliderSurface>(marker.gameObject);
            surface.InjectAllColliderSurface(collider);
            var pointable = PrefabParts.GetOrAdd<PointableElement>(marker.gameObject);
            var ray = PrefabParts.GetOrAdd<RayInteractable>(marker.gameObject);
            ray.InjectAllRayInteractable(surface);
            ray.InjectOptionalPointableElement(pointable);

            marker.SetParts(pointable, disc, sign, label);
        }

        private static void BuildManager(StationManager manager, StationMarker markerPrefab)
        {
            var marker = manager.GetComponentInChildren<StationMarker>(true);
            if (marker == null)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(markerPrefab.gameObject, manager.transform);
                marker = instance.GetComponent<StationMarker>();
            }
            // Hidden until it is needed.
            marker.gameObject.SetActive(false);
            manager.SetMarker(marker);
            manager.AddDefaultDisabledRigGroups();
        }

        // ---------------------------------------------------------------- scene

        private static Station PlaceStation(Station prefab, Transform root, string name, string id, string displayName, Vector3 position, float yaw)
        {
            Transform existing = root.Find("Station_" + name);
            GameObject go = existing != null ? existing.gameObject : (GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject, root);
            go.name = "Station_" + name;
            var station = go.GetComponent<Station>();

            // Seat_DiningTable already exists directly under Stations; keep it, SeatAligner starts there.
            string seatName = "Seat_" + name;
            SeatAnchor seat = root.GetComponentsInChildren<SeatAnchor>(true).FirstOrDefault(s => s.name == seatName);
            if (seat == null) seat = new GameObject(seatName).AddComponent<SeatAnchor>();
            seat.StationId = id;
            seat.transform.SetParent(go.transform, false);
            seat.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

            station.SetUp(displayName, seat, PrefabParts.Child(go.transform, "Content").gameObject);
            EditorUtility.SetDirty(seat);
            PrefabUtility.RecordPrefabInstancePropertyModifications(station);
            return station;
        }

        private static void MoveGraspExercise(Station dining)
        {
            Transform content = dining.Content.transform;
            var exercise = Object.FindAnyObjectByType<GraspExercise>(FindObjectsInactive.Include);
            GraspObject glass = Object.FindObjectsByType<GraspObject>(FindObjectsInactive.Include).FirstOrDefault(g => g.name == "Glass_Water");
            PlacementSpot coaster = Object.FindObjectsByType<PlacementSpot>(FindObjectsInactive.Include).FirstOrDefault(p => p.name == "Coaster_DiningTable");
            foreach (Component c in new Component[] { exercise, glass, coaster })
            {
                if (c == null) Debug.LogWarning("[ReHand] The glass, its coaster or the grasp exercise is missing in the scene.");
                else if (c.transform.parent != content) c.transform.SetParent(content, true);
            }
        }

        private static void CheckSeat(Station station)
        {
            Vector3 feet = station.Seat.FloorPose.position;
            Collider[] hits = Physics.OverlapCapsule(feet + Vector3.up * (BodyRadius + 0.05f), feet + Vector3.up * (BodyTop - BodyRadius), BodyRadius,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            string[] names = hits.Where(h => h.GetComponentInParent<OVRCameraRig>() == null).Select(h => h.name).Distinct().ToArray();
            if (names.Length > 0) Debug.LogWarning($"[ReHand] Furniture overlaps the seat of '{station.Id}': {string.Join(", ", names)}", station);
            else Debug.Log($"[ReHand] Seat of '{station.Id}' at {feet.ToString("F2")} is free.");
        }
    }
}
