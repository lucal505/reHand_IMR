using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ReHand.Core;
using ReHand.Exercises;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ReHand.Tests
{
    /// <summary>The reach exercise, on objects built in code: no house.unity and no headset.</summary>
    public class ReachExerciseTests
    {
        private static readonly Vector3 FarAway = new Vector3(0f, 0.3f, -1f);

        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<RepetitionResult> _results = new List<RepetitionResult>();
        private FakeHand _left;
        private FakeHand _right;
        private TargetSpawner _spawner;
        private ReachExercise _exercise;
        private DataLogger _logger;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // There is no camera rig here; the tips are given directly.
            LogAssert.Expect(LogType.Error, new Regex("no OVRCameraRig"));
            LogAssert.Expect(LogType.Warning, new Regex("references were not found"));
            SetParticipant("test", TrainedArm.Both);
            SessionContext.SetCalibration(CalibrationResult.Default);
            SessionContext.SetActiveMode(InputMode.Hands);

            var effectors = NewObject("Effectors").AddComponent<TrackedEffectors>();
            _left = new FakeHand { Tip = FarAway };
            _right = new FakeHand { Tip = FarAway };
            effectors.SetSources(_left, _right, null, null);

            var seat = NewObject("Seat").AddComponent<SeatAnchor>();
            seat.transform.SetPositionAndRotation(new Vector3(1f, 0f, 2f), Quaternion.Euler(0f, 90f, 0f));

            SeatAnchor reachSeat = NewObject("ReachSeat").AddComponent<SeatAnchor>();
            var targets = new ReachTarget[5];
            for (int i = 0; i < targets.Length; i++)
            {
                targets[i] = NewObject("Target" + i).AddComponent<ReachTarget>();
                targets[i].transform.SetPositionAndRotation(new Vector3(3f * i, 0.8f, 4f), Quaternion.Euler(0f, 40f * i, 0f));
                targets[i].SetTouch("item_" + i, null, new Vector3(0.2f, 0.02f, 0.02f));
            }

            GameObject exercise = NewObject("Exercise");
            exercise.SetActive(false);
            _spawner = exercise.AddComponent<TargetSpawner>();
            _exercise = exercise.AddComponent<ReachExercise>();
            _exercise.SetSceneObjects(seat, reachSeat, targets);
            _exercise.AutoStart = false;
            _exercise.Repetitions = 1;
            _exercise.RepetitionTimeoutSeconds = 0f;
            _exercise.DelayBetweenRepetitions = 0f;
            _results.Clear();
            _exercise.RepetitionEnded += _results.Add;
            exercise.SetActive(true);
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            if (_exercise != null) _exercise.StopExercise();
            if (_logger != null)
            {
                _logger.EndSession();
                if (_logger.EventsFilePath != null) File.Delete(_logger.EventsFilePath);
                if (_logger.TrajectoryFilePath != null) File.Delete(_logger.TrajectoryFilePath);
                _logger = null;
            }
            SetParticipant("test", TrainedArm.Both);
            SessionContext.SetActiveMode(InputMode.None);
            foreach (GameObject go in _objects) if (go != null) Object.DestroyImmediate(go);
            _objects.Clear();
        }

        // ---------------------------------------------------------------- touching

        [UnityTest]
        public IEnumerator Touch_IsASuccess()
        {
            yield return StartAndWait();
            _right.Tip = TouchPoint + Vector3.up * 0.04f;
            yield return Frames();
            Assert.IsEmpty(_results, "3 cm away is not a touch");

            // Near the end of the handle, 1 cm above it.
            _right.Tip = TouchPoint + _exercise.CurrentReachTarget.transform.right * 0.09f + Vector3.up * 0.02f;
            yield return Frames();
            Assert.AreEqual(1, _results.Count);
            Assert.IsTrue(_results[0].Success);
            Assert.AreEqual(0.01f, _results[0].FinalDistance, 0.001f);
            StringAssert.StartsWith("item_", _results[0].Item);
            StringAssert.IsMatch(@"^distance=near azimuth=-?\d+ height=0\.80$", _results[0].Reason);
        }

        [UnityTest]
        public IEnumerator Timeout_IsAMissWithTheSmallestDistance()
        {
            _exercise.RepetitionTimeoutSeconds = 0.4f;
            yield return StartAndWait();
            _right.Tip = TouchPoint + Vector3.up * 0.11f;
            yield return Frames();
            _right.Tip = FarAway;
            yield return WaitUntil(() => _results.Count > 0, "the timeout");

            Assert.IsFalse(_results[0].Success);
            Assert.AreEqual(0.10f, _results[0].FinalDistance, 0.001f);
            Assert.AreEqual(1, _exercise.MissCount);
        }

        [UnityTest]
        public IEnumerator UntrainedArm_DoesNotCount()
        {
            SetParticipant("test", TrainedArm.Left);
            yield return StartAndWait();
            _right.Tip = TouchPoint;
            yield return Frames();
            Assert.IsEmpty(_results);

            _left.Tip = TouchPoint;
            yield return Frames();
            Assert.AreEqual(1, _exercise.SuccessCount);
        }

        [UnityTest]
        public IEnumerator HandAlreadyThere_MustLeaveFirst()
        {
            int first = _spawner.BuildList(SessionContext.Config.Seed, SessionContext.Config.difficulty, _exercise.Targets.Count)[0].TargetIndex;
            Vector3 point = _exercise.Targets[first].TouchPose.position;
            _right.Tip = point;
            yield return StartAndWait();
            yield return Frames();
            Assert.IsEmpty(_results, "the hand was there on arrival");

            _right.Tip = FarAway;
            yield return Frames();
            _right.Tip = point;
            yield return Frames();
            Assert.AreEqual(1, _exercise.SuccessCount);
        }

        [UnityTest]
        public IEnumerator Paused_IgnoresTouches()
        {
            yield return StartAndWait();
            _exercise.Pause();
            _right.Tip = TouchPoint;
            yield return Frames();
            Assert.IsEmpty(_results);

            _right.Tip = FarAway;
            _exercise.Resume();
            yield return Frames();
            _right.Tip = TouchPoint;
            yield return Frames();
            Assert.AreEqual(1, _exercise.SuccessCount);
        }

        [UnityTest]
        public IEnumerator OnlyTheCurrentTargetIsActive()
        {
            _exercise.Repetitions = 6;
            yield return StartAndWait();
            for (int rep = 0; rep < 6; rep++)
            {
                yield return WaitUntil(() => _exercise.IsRepetitionActive && _exercise.RepIndex == rep, "repetition " + rep);
                ReachTarget[] shown = _exercise.Targets.Where(t => t.IsActiveTarget).ToArray();
                Assert.AreEqual(1, shown.Length);
                Assert.AreSame(_exercise.CurrentReachTarget, shown[0]);
                _right.Tip = TouchPoint;
                yield return WaitUntil(() => _results.Count > rep, "the touch");
                _right.Tip = FarAway;
            }
            yield return WaitUntil(() => !_exercise.IsRunning, "the end");
            Assert.AreEqual(6, _exercise.SuccessCount);
            Assert.IsFalse(_exercise.Targets.Any(t => t.IsActiveTarget), "nothing stays lit");
        }

        [UnityTest]
        public IEnumerator Csv_HasOneCorrectRowPerRepetition()
        {
            SessionContext.SetParticipant("playmode-test", TrainedArm.Both);
            _logger = NewObject("Logger").AddComponent<DataLogger>();
            _logger.StartSession();
            yield return StartAndWait();
            Vector3 point = TouchPoint;
            string item = _exercise.CurrentReachTarget.ItemId;
            _right.Tip = point;
            yield return Frames();
            _logger.EndSession();

            string[] lines = File.ReadAllLines(_logger.EventsFilePath);
            List<string> header = lines[0].Split(',').ToList();
            string[] row = lines.Select(l => l.Split(',')).Single(l => l[header.IndexOf("event")] == "repetition");
            Assert.AreEqual(20, row.Length);
            Assert.AreEqual(item, row[header.IndexOf("item")]);
            Assert.AreEqual("1", row[header.IndexOf("success")]);
            Assert.AreEqual(point.x, float.Parse(row[header.IndexOf("target_x")], System.Globalization.CultureInfo.InvariantCulture), 0.001f);
            StringAssert.StartsWith("distance=near azimuth=", row[header.IndexOf("details")]);
        }

        // ---------------------------------------------------------------- the list

        [Test]
        public void List_CoversEverythingEvenly()
        {
            List<ReachPlacement> list = _spawner.BuildList(1, Difficulty.Normal, 5);
            Assert.AreEqual(30, list.Count);
            Assert.That(list.GroupBy(p => (p.Distance, p.Azimuth)).Select(g => g.Count()), Is.All.EqualTo(2));
            Assert.That(list.GroupBy(p => (p.Distance, p.TargetIndex)).Select(g => g.Count()), Is.All.EqualTo(2));
            for (int i = 0; i < list.Count; i++)
            {
                Assert.AreEqual((ReachDistance)(i % 3), list[i].Distance);
                Assert.AreEqual(new[] { 0.50f, 0.75f, 0.95f }[i % 3], list[i].ReachFraction, 0.0001f);
                Assert.AreEqual(list[i / 2 * 2].TargetIndex, list[i].TargetIndex, "two in a row at the same object");
            }
            Assert.AreEqual(5, list.Take(10).Select(p => p.TargetIndex).Distinct().Count(), "ten repetitions use all five objects");
        }

        [Test]
        public void SeatPose_PutsTheObjectAtTheWantedDistanceAndDirection()
        {
            var touch = new Pose(new Vector3(2f, 0.9f, -1f), Quaternion.Euler(0f, 70f, 0f));
            foreach (ReachPlacement placement in _spawner.BuildList(1, Difficulty.Normal, 5))
            {
                Pose seat = TargetSpawner.SeatPoseFor(touch, 0.1f, placement);
                Vector3 toObject = Vector3.ProjectOnPlane(touch.position - seat.position, Vector3.up);
                Assert.AreEqual(0.1f, seat.position.y, 0.0001f);
                Assert.AreEqual(placement.ReachFraction * SessionContext.Calibration.armReach, toObject.magnitude, 0.001f);
                Assert.AreEqual(placement.Azimuth, Vector3.SignedAngle(seat.rotation * Vector3.forward, toObject, Vector3.up), 0.1f);
                Assert.AreEqual(0f, Vector3.Angle(touch.rotation * Vector3.back, toObject), 0.1f, "in front of the object");
            }
        }

        [Test]
        public void List_DependsOnlyOnTheSeed()
        {
            int first = new SessionConfig { participantId = "1" }.Seed;
            int second = new SessionConfig { participantId = "2" }.Seed;
            CollectionAssert.AreEqual(_spawner.BuildList(first, Difficulty.Normal, 5), _spawner.BuildList(first, Difficulty.Normal, 5));
            CollectionAssert.AreNotEqual(_spawner.BuildList(first, Difficulty.Normal, 5), _spawner.BuildList(second, Difficulty.Normal, 5));
        }

        [TestCase(Difficulty.Easy, 0.45f, 0.75f)]
        [TestCase(Difficulty.Hard, 0.60f, 1.00f)]
        public void List_FollowsTheDifficulty(Difficulty difficulty, float near, float far)
        {
            List<ReachPlacement> list = _spawner.BuildList(1, difficulty, 5);
            Assert.AreEqual(near, list.Min(p => p.ReachFraction), 0.0001f);
            Assert.AreEqual(far, list.Max(p => p.ReachFraction), 0.0001f);
        }

        // ---------------------------------------------------------------- helpers

        private Vector3 TouchPoint => _exercise.CurrentReachTarget.TouchPose.position;

        private static void SetParticipant(string id, TrainedArm arm) =>
            SessionContext.SetConfig(new SessionConfig { participantId = id, trainedArm = arm });

        private GameObject NewObject(string name)
        {
            var go = new GameObject(name);
            _objects.Add(go);
            return go;
        }

        private IEnumerator StartAndWait()
        {
            _exercise.StartExercise();
            yield return WaitUntil(() => _exercise.IsRepetitionActive, "the first repetition");
            yield return Frames();
        }

        // The test resumes before Update in some frames, so give the objects one full frame.
        private static IEnumerator Frames()
        {
            yield return null;
            yield return null;
        }

        private static IEnumerator WaitUntil(Func<bool> condition, string what)
        {
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"Gave up waiting for {what}.");
                yield return null;
            }
        }
    }
}
