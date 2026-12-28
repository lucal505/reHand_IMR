using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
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
    /// <summary>The reach exercise with the real objects of the house scene and a simulated hand.</summary>
    public class ReachHouseTests
    {
        private ReachExercise _exercise;
        private FakeHand _hand;
        private SeatAnchor _seat;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Without a headset the Meta SDK logs errors that have nothing to do with the exercise.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("house", LoadSceneMode.Single);
            Object.FindAnyObjectByType<SessionManager>().StopSession();
            _exercise = Object.FindAnyObjectByType<ReachExercise>(FindObjectsInactive.Include);
            foreach (ExerciseBase other in Object.FindObjectsByType<ExerciseBase>(FindObjectsInactive.Include)) other.AutoStart = false;
            _hand = new FakeHand();
            Object.FindAnyObjectByType<TrackedEffectors>().SetSources(null, _hand, null, null);
            SessionContext.SetConfig(new SessionConfig { participantId = "test", travel = TravelMode.Automatic });
            // The simulator may report controllers, which would switch the mode away from the simulated hand.
            Object.FindAnyObjectByType<InputModeManager>().enabled = false;
            SessionContext.SetActiveMode(InputMode.Hands);
            yield return null;
            var stations = Object.FindAnyObjectByType<StationManager>();
            yield return stations.GoTo("hallway");
            _seat = stations.Current.Seat;
            _hand.Tip = _seat.FloorPose.position;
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
            SceneManager.SetActiveScene(SceneManager.CreateScene("AfterReachTests" + Guid.NewGuid()));
            yield return SceneManager.UnloadSceneAsync(house);
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest]
        public IEnumerator TenRepetitions_WithTheFiveObjects()
        {
            var items = new List<string>();
            _exercise.RepetitionEnded += r => items.Add(r.Item);
            _exercise.DelayBetweenRepetitions = 0.05f;
            _exercise.StartExercise();
            Assert.AreEqual("reach", SessionContext.Exercise);

            float deadline = Time.realtimeSinceStartup + 25f;
            while (_exercise.IsRunning)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"Stuck at repetition {_exercise.RepIndex}.");
                bool waiting = _exercise.IsRepetitionActive && _exercise.RepetitionElapsed > 0f;
                _hand.Tip = waiting ? _exercise.CurrentReachTarget.TouchPose.position : _seat.FloorPose.position;
                yield return null;
            }

            Assert.AreEqual(10, _exercise.SuccessCount);
            CollectionAssert.AreEquivalent(new[] { "hallway_door", "kitchen_drawer", "kitchen_cabinet", "bathroom_cup", "desk_lamp" }, items.Distinct());

            yield return new WaitForSecondsRealtime(1f);
            Assert.AreSame(_seat, Object.FindAnyObjectByType<SeatAligner>().CurrentSeat, "back in the hallway");
            Assert.AreEqual(0f, Object.FindAnyObjectByType<ScreenFader>().Alpha, "the view is clear");
        }

        [UnityTest]
        public IEnumerator StoppedDuringAMove_ClearsTheView()
        {
            _exercise.StartExercise();
            yield return new WaitForSecondsRealtime(0.1f);
            _exercise.StopExercise();
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreEqual(0f, Object.FindAnyObjectByType<ScreenFader>().Alpha);
        }

        /// <summary>The locomotion of the rig has a body that furniture could push away, so this moves the real rig.</summary>
        [UnityTest]
        public IEnumerator EverySeat_IsReachedAndSeesTheObject()
        {
            var aligner = Object.FindAnyObjectByType<SeatAligner>();
            Transform head = Object.FindAnyObjectByType<OVRCameraRig>().centerEyeAnchor;
            var spawner = _exercise.GetComponent<TargetSpawner>();
            var problems = new List<string>();
            foreach (float reach in new[] { ReachHold.ShortestReach, CalibrationResult.Default.armReach, ReachHold.LongestReach })
            {
                SessionContext.SetCalibration(new CalibrationResult { armReach = reach, headHeight = 1.2f, shoulderHeight = 0.95f });
                foreach (ReachTarget target in _exercise.Targets)
                {
                    // The closest, the usual and the furthest seat.
                    foreach (float fraction in new[] { 0.45f, 0.75f, 1f })
                    {
                        string where = $"{target.ItemId}, reach {reach}, fraction {fraction}";
                        Pose touch = target.TouchPose;
                        Pose seat = TargetSpawner.SeatPoseFor(touch, _seat.FloorPose.position.y, new ReachPlacement { ReachFraction = fraction, Azimuth = 30f });
                        _exercise.ReachSeat.transform.SetPositionAndRotation(seat.position, seat.rotation);
                        aligner.AlignTo(_exercise.ReachSeat);
                        for (int i = 0; i < 4; i++) yield return null;
                        // The locomotor puts the middle of the head on the seat; the eyes are 10 cm in front of it.
                        Vector3 middle = head.position - Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized * 0.1f;
                        float off = Vector3.ProjectOnPlane(middle - seat.position, Vector3.up).magnitude;
                        if (off > 0.03f) problems.Add($"{where}: seated {off:F2} m away from the seat");

                        var eye = new Vector3(head.position.x, seat.position.y + 1.2f, head.position.z);
                        foreach (RaycastHit hit in Physics.RaycastAll(eye, touch.position - eye, Vector3.Distance(eye, touch.position), Physics.AllLayers, QueryTriggerInteraction.Ignore))
                        {
                            Transform t = hit.collider.transform;
                            if (t == target.transform.parent || t.GetComponentInParent<OVRCameraRig>() != null) continue;
                            problems.Add($"{where}: hidden by {t.name}");
                        }
                    }
                }
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }
    }
}
