using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Oculus.Interaction;
using ReHand.Core;
using ReHand.Exercises;
using ReHand.Session;
using ReHand.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ReHand.Tests
{
    /// <summary>The sorting exercise on the kitchen island of the house scene, with a simulated grab.</summary>
    public class SortHouseTests
    {
        private SortExercise _exercise;
        private SeatAnchor _seat;
        private Bounds _island;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Without a headset the Meta SDK logs errors that have nothing to do with the exercise.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("house", LoadSceneMode.Single);
            Object.FindAnyObjectByType<SessionManager>().StopSession();
            foreach (ExerciseBase exercise in Object.FindObjectsByType<ExerciseBase>(FindObjectsInactive.Include)) exercise.AutoStart = false;
            _exercise = Object.FindAnyObjectByType<SortExercise>(FindObjectsInactive.Include);
            SessionContext.SetConfig(new SessionConfig { participantId = "test", travel = TravelMode.Automatic });
            yield return null;
            var stations = Object.FindAnyObjectByType<StationManager>();
            yield return stations.GoTo("kitchen");
            _seat = stations.Current.Seat;
            _island = GameObject.Find("SM_LPI_Kitchen_Island_01.001").GetComponent<Renderer>().bounds;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _exercise.StopExercise();
            DataLogger logger = DataLogger.Instance;
            if (logger != null)
            {
                logger.EndSession();
                if (logger.EventsFilePath != null) File.Delete(logger.EventsFilePath);
                if (logger.TrajectoryFilePath != null) File.Delete(logger.TrajectoryFilePath);
            }
            SessionContext.SetConfig(new SessionConfig { participantId = "test" });
            SessionContext.SetCalibration(CalibrationResult.Default);
            // The other tests expect a scene without the camera rig.
            Scene house = SceneManager.GetSceneByName("house");
            SceneManager.SetActiveScene(SceneManager.CreateScene("AfterSortTests" + Guid.NewGuid()));
            yield return SceneManager.UnloadSceneAsync(house);
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest]
        public IEnumerator TenRepetitions_PutEverythingAway()
        {
            var results = new List<RepetitionResult>();
            _exercise.RepetitionEnded += results.Add;
            _exercise.RoundPause = 0.8f;
            _exercise.StartExercise();
            Assert.AreEqual("sort", SessionContext.Exercise);
            Assert.AreEqual(30f, _exercise.RepetitionTimeoutSeconds);
            var panel = _exercise.GetComponentInChildren<InfoPanel>();
            Assert.IsTrue(panel.IsShown);
            Assert.AreEqual(3, _exercise.Waiting.Count, "one of each lies ready");
            var arrangements = new HashSet<string>();
            string text = panel.Title + panel.Body;
            foreach (SortItem item in _exercise.Items) StringAssert.DoesNotContain(item.ItemId, text.ToLowerInvariant(), "the panel doesn't say what goes where");

            float deadline = Time.realtimeSinceStartup + 40f;
            while (_exercise.IsRunning)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"Stuck at repetition {_exercise.RepIndex}.");
                yield return null;
                if (!_exercise.IsRepetitionActive) continue;
                // Two more frames, so that new objects have started.
                yield return null;
                yield return null;

                SortItem item = _exercise.Waiting[0];
                arrangements.Add(string.Join(" ", _exercise.Destinations.Select(d => d.transform.position.ToString("F2"))));
                Assert.IsTrue(item.IsGhostShown);
                Assert.That(Vector3.Distance(item.transform.position, item.StartPose.position), Is.LessThan(0.001f));
                var hand = new FakeGrab(item.GetComponent<Grabbable>());
                hand.Grab();
                hand.MoveTo(item.RestPose.position + Vector3.up * 0.03f);
                hand.Release();
                yield return new WaitForSecondsRealtime(0.65f);
                Assert.That(Vector3.Distance(item.transform.position, item.RestPose.position), Is.LessThan(0.001f), item.name + ": snapped");
            }

            Assert.AreEqual(10, results.Count);
            Assert.IsTrue(results.All(r => r.Success));
            foreach (string category in new[] { "plate", "mug", "cutlery" }) Assert.That(results.Count(r => r.Item == category), Is.InRange(3, 4), category);
            Assert.That(arrangements.Count, Is.GreaterThanOrEqualTo(2), "the places are shuffled");
            Assert.IsFalse(_exercise.Items.Any(i => i.gameObject.activeSelf || i.IsGhostShown));
            Assert.IsFalse(panel.IsShown);
        }

        [UnityTest]
        public IEnumerator EveryLayout_FitsOnTheIslandAndIsWithinReach()
        {
            var problems = new HashSet<string>();
            var positions = new HashSet<string>();
            foreach (float reach in new[] { CalibrationResult.Default.armReach, 0.70f, 0.85f })
            foreach (Difficulty difficulty in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
            // Other participants get other arrangements.
            for (int participant = 0; participant < 25; participant++)
            {
                SessionContext.SetConfig(new SessionConfig { participantId = participant.ToString(), difficulty = difficulty });
                SessionContext.SetCalibration(new CalibrationResult { armReach = reach, headHeight = 1.2f, shoulderHeight = 0.95f });
                _exercise.StartExercise();
                CheckLayout($"reach {reach}, {difficulty}", reach, problems);
                if (reach == 0.85f && difficulty == Difficulty.Easy)
                    foreach (SortItem item in _exercise.Waiting) positions.Add($"{item.Category} {item.StartPose.position:F2}");
                _exercise.StopExercise();
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
            Assert.AreEqual(9, positions.Count, "every kind of object starts at every position");
            yield return null;
        }

        private void CheckLayout(string layout, float reach, HashSet<string> problems)
        {
            foreach (SortItem item in _exercise.Waiting)
            {
                string what = $"{layout}: {item.name}";
                CheckOnIsland(item.StartPose.position, 0.05f, what, problems);
                CheckReach(item.StartPose.position, reach, what, problems);
                CheckReach(item.RestPose.position, reach, what + "'s place", problems);
                foreach (SortItem other in _exercise.Waiting)
                    if (other != item && Vector3.Distance(item.StartPose.position, other.StartPose.position) < 0.2f) problems.Add($"{what}: close to {other.name}");
                foreach (SortDestination d in _exercise.Destinations)
                {
                    if (Vector3.Distance(item.StartPose.position, d.transform.position) < 0.18f) problems.Add($"{what}: close to {d.name}");
                    if (d.Spot.CanSnap(item.RestPose.position) != (d.Category == item.Category)) problems.Add($"{what}: its place doesn't match {d.name}");
                }
            }
            foreach (SortDestination d in _exercise.Destinations)
            {
                CheckOnIsland(d.transform.position, 0.05f + d.Footprint, $"{layout}: {d.name}", problems);
                foreach (SortDestination other in _exercise.Destinations)
                    if (other != d && Vector3.Distance(d.transform.position, other.transform.position) < 0.4f) problems.Add($"{layout}: {d.name} close to {other.name}");
            }
        }

        private void CheckReach(Vector3 position, float reach, string what, HashSet<string> problems)
        {
            float distance = Vector3.ProjectOnPlane(position - _seat.FloorPose.position, Vector3.up).magnitude;
            // Objects snap from 10 cm away, so the middle of a place may be a little further than the fingertip gets.
            if (distance > reach + 0.02f) problems.Add($"{what}: {distance:F2} m away");
        }

        [Test]
        public void Island_IsClearAndEveryItemCanBeGrabbed()
        {
            Assert.IsNull(GameObject.Find("SM_LPI_Ware_SaladBowl_01.001"), "the salad bowl is hidden");
            foreach (SortItem item in _exercise.Items)
            {
                Assert.IsNotNull(item.GetComponent<Oculus.Interaction.HandGrab.HandGrabInteractable>(), item.name);
                Assert.IsNotNull(item.GetComponent<GrabInteractable>(), item.name);
                foreach (MeshCollider mesh in item.GetComponentsInChildren<MeshCollider>(true)) Assert.IsTrue(mesh.convex, item.name);
                Assert.IsNotEmpty(item.GetComponentsInChildren<Collider>(true), item.name);
            }
        }

        private void CheckOnIsland(Vector3 position, float margin, string what, HashSet<string> problems)
        {
            const float tolerance = 0.0005f;
            if (Mathf.Abs(position.y - 0.9f) > 0.001f) problems.Add($"{what}: at height {position.y:F3}");
            float edge = Mathf.Min(position.x - _island.min.x, _island.max.x - position.x, position.z - _island.min.z, _island.max.z - position.z);
            if (edge < margin - tolerance) problems.Add($"{what}: {edge:F3} m from the edge");
        }
    }
}
