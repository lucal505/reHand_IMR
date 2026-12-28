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
    /// <summary>The six grasp scenarios in the house scene, with a simulated grab.</summary>
    public class GraspHouseTests
    {
        private static readonly string[] PlaceScenarios = { "spoon_to_pot", "apple_to_bowl", "teabox_to_tray", "toothpaste_to_cup" };

        private readonly List<RepetitionResult> _results = new List<RepetitionResult>();
        private GraspExercise _exercise;
        private SeatAligner _aligner;
        private SeatAnchor _home;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Without a headset the Meta SDK logs errors that have nothing to do with the exercise.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("house", LoadSceneMode.Single);
            Object.FindAnyObjectByType<SessionManager>().StopSession();
            foreach (ExerciseBase exercise in Object.FindObjectsByType<ExerciseBase>(FindObjectsInactive.Include)) exercise.AutoStart = false;
            _exercise = Object.FindAnyObjectByType<GraspExercise>(FindObjectsInactive.Include);
            _aligner = Object.FindAnyObjectByType<SeatAligner>();
            SessionContext.SetConfig(new SessionConfig { participantId = "test", travel = TravelMode.Automatic });
            yield return null;
            var stations = Object.FindAnyObjectByType<StationManager>();
            yield return stations.GoTo("dining_table");
            _home = stations.Current.Seat;
            _results.Clear();
            _exercise.RepetitionEnded += _results.Add;
            // Long enough for the simulated hand to let go of the tap: unlike a real one it isn't cut off by the exercise.
            _exercise.DelayBetweenRepetitions = 0.2f;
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
            SessionContext.SetActiveMode(InputMode.None);
            // The other tests expect a scene without the camera rig.
            Scene house = SceneManager.GetSceneByName("house");
            SceneManager.SetActiveScene(SceneManager.CreateScene("AfterGraspTests" + Guid.NewGuid()));
            yield return SceneManager.UnloadSceneAsync(house);
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest]
        public IEnumerator AllSixScenarios_ThreeTimesEach()
        {
            _exercise.StartExercise();
            Assert.AreEqual("grasp", SessionContext.Exercise);
            Assert.AreEqual(18, _exercise.Repetitions);
            var label = Object.FindAnyObjectByType<FloatingLabel>(FindObjectsInactive.Include);
            var seats = new List<string>();
            float deadline = Time.realtimeSinceStartup + 60f;
            while (_exercise.IsRunning)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"Stuck at repetition {_exercise.RepIndex} ({_exercise.Current.Id}).");
                yield return null;
                if (!_exercise.IsRepetitionActive) continue;
                yield return null;
                yield return null;
                GraspScenario scenario = _exercise.Current;
                Assert.AreSame(scenario.Seat, _aligner.CurrentSeat, scenario.Id + ": in the right room");
                Assert.AreEqual(scenario.Seat.StationId, SessionContext.Station);
                Assert.AreEqual(scenario.Instruction, label.Text);
                Assert.IsTrue(label.IsShown);
                foreach (GraspScenario other in _exercise.Scenarios)
                    if (other.Goal != GraspScenario.GoalType.Turn)
                        Assert.AreEqual(other == scenario, other.Object.gameObject.activeInHierarchy, $"{other.Object.name} during {scenario.Id}");
                if (seats.Count == 0 || seats[seats.Count - 1] != scenario.Seat.StationId) seats.Add(scenario.Seat.StationId);
                yield return Perform(scenario);
            }
            Assert.AreEqual(18, _exercise.SuccessCount, string.Join("\n", _results.Where(r => !r.Success).Select(r => $"{r.RepIndex} {r.Item}: {r.Reason}")));
            foreach (GraspScenario s in _exercise.Scenarios)
            {
                Assert.AreEqual(3, _results.Count(r => r.Item == s.Id), s.Id);
                foreach (RepetitionResult r in _results.Where(r => r.Item == s.Id)) StringAssert.StartsWith("grip=" + s.Grip, r.Reason);
            }
            CollectionAssert.AreEquivalent(new[] { "dining_table", "bathroom" }, seats, "each room once");

            yield return new WaitForSecondsRealtime(1f);
            Assert.AreSame(_home, _aligner.CurrentSeat, "back at the dining table");
            Assert.AreEqual(0f, Object.FindAnyObjectByType<ScreenFader>().Alpha, "the view is clear");
            Assert.IsFalse(label.IsShown);
        }

        [UnityTest]
        public IEnumerator DroppedObjects_ReturnAndTheRepetitionContinues()
        {
            foreach (string id in PlaceScenarios)
            {
                _results.Clear();
                _exercise.StartScenario(id, 1);
                yield return WaitForRepetition();
                GraspScenario scenario = _exercise.Current;
                Vector3 start = scenario.StartSpot.transform.position;
                var hand = new FakeGrab(scenario.Object.GetComponent<Grabbable>());
                hand.Grab();
                hand.MoveTo(start + Vector3.up * 0.3f);
                yield return null;
                hand.Release();
                Assert.IsTrue(_exercise.IsRepetitionActive, id);
                yield return new WaitForSeconds(0.8f);
                Assert.That(Vector3.Distance(scenario.Object.transform.position, start), Is.LessThan(0.001f), id + " returns");

                yield return Perform(scenario);
                Assert.AreEqual(1, _exercise.SuccessCount, id);
                StringAssert.EndsWith("grabs=2 drops=1", _results[0].Reason);
                yield return new WaitForSeconds(0.8f);
                Assert.That(Vector3.Distance(scenario.Object.transform.position, scenario.RestPose.position), Is.LessThan(0.001f), id + " is in its place");
            }
        }

        [UnityTest]
        public IEnumerator StoppedInTheBathroom_ReturnsToTheTable()
        {
            _exercise.StartScenario("turn_tap", 2);
            yield return new WaitForSecondsRealtime(0.1f);
            _exercise.StopExercise();
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreEqual(0f, Object.FindAnyObjectByType<ScreenFader>().Alpha, "stopped during the move");

            _exercise.StartScenario("turn_tap", 2);
            yield return WaitForRepetition();
            // Started again while the participant is on the way back.
            _exercise.StopExercise();
            yield return new WaitForSecondsRealtime(0.1f);
            _exercise.StartScenario("toothpaste_to_cup", 1);
            yield return WaitForRepetition();
            Assert.AreEqual("bathroom", _aligner.CurrentSeat.StationId);
            Assert.AreEqual(0f, Object.FindAnyObjectByType<ScreenFader>().Alpha);
            yield return Object.FindAnyObjectByType<StationManager>().GoTo("kitchen");
            yield return new WaitForSecondsRealtime(1f);
            Assert.IsFalse(_exercise.IsRunning, "leaving ends the exercise");
            Assert.AreEqual("kitchen", _aligner.CurrentSeat.StationId);
            Assert.AreEqual(0f, Object.FindAnyObjectByType<ScreenFader>().Alpha);
        }

        [UnityTest]
        public IEnumerator EveryLayout_FitsAndIsWithinReach()
        {
            var problems = new List<string>();
            Bounds table = GameObject.Find("SM_LPI_Table_Dining_01.001").GetComponentInChildren<Renderer>().bounds;
            float[] distances = { 0.20f, 0.30f, 0.40f }, sizes = { 1.2f, 1f, 0.8f };
            foreach (float reach in new[] { CalibrationResult.Default.armReach, 0.70f, 0.85f })
            foreach (Difficulty difficulty in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
            foreach (GraspScenario s in _exercise.Scenarios)
            {
                SessionContext.SetCalibration(new CalibrationResult { armReach = reach, headHeight = 1.2f, shoulderHeight = 0.95f });
                foreach (GraspScenario other in _exercise.Scenarios) other.Show(other == s);
                s.Arrange(difficulty);
                string what = $"{s.Id}, reach {reach}, {difficulty}";
                Vector3 seat = s.Seat.FloorPose.position;
                void Reach(Vector3 point, string name)
                {
                    float d = Vector3.ProjectOnPlane(point - seat, Vector3.up).magnitude;
                    if (d > 0.9f * reach + 0.001f) problems.Add($"{what}: {name} is {d:F2} m away");
                }
                Physics.SyncTransforms();
                Reach(s.Object.transform.position, "object");
                Reach(s.Object.GetComponentInChildren<Collider>().bounds.center, "middle of the object");
                if (s.Goal == GraspScenario.GoalType.Turn) continue;
                Reach(s.GoalSpot.transform.position, "goal");
                if (Mathf.Abs(s.Object.transform.localScale.x - sizes[(int)difficulty]) > 0.001f) problems.Add($"{what}: size");
                if (s.Goal == GraspScenario.GoalType.Place)
                {
                    float d = Vector3.ProjectOnPlane(s.StartSpot.transform.position - s.GoalSpot.transform.position, Vector3.up).magnitude;
                    if (Mathf.Abs(d - distances[(int)difficulty]) > 0.001f) problems.Add($"{what}: {d:F3} m to the goal");
                }
                if (s.Seat != _home) continue;
                foreach (Renderer r in s.Object.GetComponentsInChildren<Renderer>().Concat(s.GoalSpot.transform.root.GetComponentsInChildren<Renderer>().Where(r => r.GetComponentInParent<GraspScenario>() == s)))
                    if (r.bounds.min.x < table.min.x || r.bounds.max.x > table.max.x || r.bounds.min.z < table.min.z || r.bounds.max.z > table.max.z)
                        problems.Add($"{what}: {r.name} sticks out over the table");
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
            yield return null;
        }

        [Test]
        public void ThinObjects_AreThickEnoughToPinch()
        {
            foreach (GraspScenario s in _exercise.Scenarios)
                foreach (BoxCollider box in s.Object.GetComponents<BoxCollider>())
                    Assert.GreaterOrEqual(Mathf.Min(box.size.x, box.size.y, box.size.z), 0.0299f, s.Id);
        }

        // ---------------------------------------------------------------- helpers

        private IEnumerator Perform(GraspScenario scenario)
        {
            var hand = new FakeGrab(scenario.Object.GetComponent<Grabbable>());
            if (scenario.Goal == GraspScenario.GoalType.Turn)
            {
                Transform lever = scenario.Object.transform;
                Vector3 End(float angle) => lever.position + lever.parent.rotation * Quaternion.Euler(0f, angle, 0f) * Vector3.forward * 0.09f;
                hand.GrabAt(End(0f));
                foreach (float angle in new[] { 35f, 75f, 40f, 4f })
                {
                    hand.MoveTo(End(angle));
                    yield return null;
                    yield return null;
                }
                hand.Release();
                yield break;
            }
            hand.Grab();
            if (scenario.Goal == GraspScenario.GoalType.DrinkThenPlace)
            {
                var mouth = Object.FindAnyObjectByType<MouthZone>();
                float deadline = Time.realtimeSinceStartup + 4f;
                while (!scenario.HasDrunk && Time.realtimeSinceStartup < deadline)
                {
                    hand.MoveTo(mouth.Position - (scenario.Object.UsePoint - scenario.Object.transform.position));
                    yield return null;
                }
            }
            hand.MoveTo(scenario.GoalSpot.transform.position + Vector3.up * 0.03f);
            yield return null;
            hand.Release();
        }

        private IEnumerator WaitForRepetition()
        {
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!_exercise.IsRepetitionActive)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail("The repetition never started.");
                yield return null;
            }
            yield return null;
            yield return null;
        }
    }
}
