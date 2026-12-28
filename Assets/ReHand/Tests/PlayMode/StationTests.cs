using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Oculus.Interaction;
using Oculus.Interaction.Locomotion;
using ReHand.Core;
using ReHand.Session;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ReHand.Tests
{
    /// <summary>Travelling between the stations of the real house scene, without a headset.</summary>
    public class StationTests
    {
        private StationManager _manager;
        private TrackedEffectors _effectors;
        private FakeHand _hand;
        private bool _arrived;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Without a headset the Meta SDK logs errors that have nothing to do with the stations.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("house", LoadSceneMode.Single);
            Object.FindAnyObjectByType<SessionManager>().StopSession();
            _manager = Object.FindAnyObjectByType<StationManager>();
            _effectors = Object.FindAnyObjectByType<TrackedEffectors>();
            _hand = new FakeHand();
            _effectors.SetSources(null, _hand, null, null);
            _arrived = false;
            // The Locomotor moves the player at the end of the frame, which Unity never reaches in batch mode.
            // SeatAligner then moves the rig itself. Run the tests from the Test Runner window to cover the Locomotor.
            if (Application.isBatchMode) Object.FindAnyObjectByType<FirstPersonLocomotor>().enabled = false;
            yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            DataLogger logger = DataLogger.Instance;
            if (logger != null)
            {
                logger.EndSession();
                if (logger.EventsFilePath != null) File.Delete(logger.EventsFilePath);
                if (logger.TrajectoryFilePath != null) File.Delete(logger.TrajectoryFilePath);
            }
            SessionContext.SetConfig(new SessionConfig { participantId = "test" });
            SessionContext.SetActiveMode(InputMode.None);
            // The other tests expect a scene without the camera rig.
            Scene house = SceneManager.GetSceneByName("house");
            SceneManager.SetActiveScene(SceneManager.CreateScene("AfterStationTests" + Guid.NewGuid()));
            yield return SceneManager.UnloadSceneAsync(house);
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest]
        public IEnumerator Automatic_VisitsEveryStationFacingTheRightWay()
        {
            Travel(TravelMode.Automatic);
            foreach (string id in new[] { "hallway", "bathroom", "kitchen", "dining_table" })
            {
                yield return _manager.GoTo(id);

                Assert.AreEqual(id, SessionContext.Station);
                Assert.AreEqual(id, _manager.Current.Id);
                Pose seat = _manager.Current.Seat.FloorPose;
                Transform head = _effectors.Head;
                Assert.That(Vector3.Angle(Vector3.ProjectOnPlane(head.forward, Vector3.up), seat.rotation * Vector3.forward), Is.LessThan(2f), id + ": facing");
                // The Locomotor puts the middle of the head on the seat; the eyes are 10 cm in front of it.
                Assert.That(Vector3.ProjectOnPlane(head.position - seat.position, Vector3.up).magnitude, Is.LessThan(0.11f), id + ": position");
                foreach (Station station in AllStations())
                    Assert.AreEqual(station == _manager.Current, station.Content.activeSelf, $"at {id}: content of {station.Id}");
            }
        }

        [UnityTest]
        public IEnumerator Teleport_WaitsUntilTheMarkerIsSelected()
        {
            // Wherever the scene starts.
            yield return _manager.GoTo("dining_table", automatic: true);
            Travel(TravelMode.Teleport);
            yield return _manager.GoTo("dining_table");
            StationMarker marker = Object.FindAnyObjectByType<StationMarker>(FindObjectsInactive.Include);
            Assert.IsFalse(marker.IsShown, "already there: no marker");

            _manager.StartCoroutine(GoTo("kitchen"));
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.IsTrue(marker.IsShown);
            Assert.AreEqual("Go to the kitchen", marker.GetComponentInChildren<TMPro.TMP_Text>().text);
            Assert.AreEqual("dining_table", _manager.Current.Id);

            var pointable = marker.GetComponent<PointableElement>();
            pointable.ProcessPointerEvent(new PointerEvent(7, PointerEventType.Hover, Pose.identity));
            Assert.IsTrue(marker.IsHovered);
            pointable.ProcessPointerEvent(new PointerEvent(7, PointerEventType.Select, Pose.identity));
            yield return WaitForArrival();
            Assert.AreEqual("kitchen", SessionContext.Station);
            Assert.IsFalse(marker.IsShown);
        }

        /// <summary>The rig's rays find the marker through its collider, wherever it stands.</summary>
        [UnityTest]
        public IEnumerator Teleport_ARayCanSelectTheMarkerAtEveryStation()
        {
            // Wherever the scene starts.
            yield return _manager.GoTo("dining_table", automatic: true);
            Travel(TravelMode.Teleport);
            StationMarker marker = Object.FindAnyObjectByType<StationMarker>(FindObjectsInactive.Include);
            var origin = new GameObject("Ray");
            origin.SetActive(false);
            var selector = origin.AddComponent<VirtualSelector>();
            var ray = origin.AddComponent<RayInteractor>();
            ray.InjectAllRayInteractor(selector, origin.transform);
            origin.SetActive(true);

            foreach (string id in new[] { "hallway", "bathroom", "kitchen", "dining_table" })
            {
                _arrived = false;
                _manager.StartCoroutine(GoTo(id));
                yield return null;
                origin.transform.position = _manager.Current.Seat.FloorPose.position + Vector3.up;
                origin.transform.LookAt(marker.transform.position);
                yield return null;
                yield return null;
                Assert.IsTrue(marker.IsHovered, "on the way to " + id);
                selector.Select();
                yield return null;
                yield return null;
                selector.Unselect();
                yield return WaitForArrival();
                Assert.AreEqual(id, SessionContext.Station);
            }
        }

        [UnityTest]
        public IEnumerator NewTrip_ReplacesTheOneThatIsWaiting()
        {
            Travel(TravelMode.Teleport);
            _manager.StartCoroutine(GoTo("kitchen"));
            yield return null;
            Travel(TravelMode.Automatic);
            yield return _manager.GoTo("hallway");
            yield return null;
            Assert.AreEqual("hallway", _manager.Current.Id);
            Assert.IsFalse(Object.FindAnyObjectByType<StationMarker>(FindObjectsInactive.Include).IsShown);
        }

        [Test]
        public void RigLocomotion_IsOff()
        {
            Transform[] rig = _effectors.CameraRig.GetComponentsInChildren<Transform>(true);
            foreach (string name in new[] { "MicroGesturesLocomotionHandInteractorGroup", "LocomotionControllerInteractorGroup" })
            {
                Transform[] groups = rig.Where(t => t.name == name).ToArray();
                Assert.IsNotEmpty(groups, name);
                foreach (Transform t in groups) Assert.IsFalse(t.gameObject.activeInHierarchy, name);
            }
            Assert.IsTrue(rig.Any(t => t.name == "Locomotor" && t.gameObject.activeInHierarchy), "SeatAligner needs the Locomotor");
        }

        // ---------------------------------------------------------------- helpers

        private static void Travel(TravelMode mode) =>
            SessionContext.SetConfig(new SessionConfig { participantId = "test", travel = mode });

        private static IEnumerable<Station> AllStations()
        {
            Station[] stations = Object.FindObjectsByType<Station>(FindObjectsInactive.Include);
            Assert.AreEqual(4, stations.Length);
            return stations;
        }

        private IEnumerator GoTo(string id)
        {
            yield return _manager.GoTo(id);
            _arrived = true;
        }

        private IEnumerator WaitForArrival()
        {
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!_arrived)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail("Never arrived.");
                yield return null;
            }
        }
    }
}
