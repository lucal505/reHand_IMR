using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Oculus.Interaction;
using ReHand.Core;
using ReHand.Exercises;
using UnityEngine;
using UnityEngine.TestTools;

namespace ReHand.Tests
{
    /// <summary>The Turn scenario, the outline and the order of the scenarios, on objects built in code.</summary>
    public class GraspScenarioTests
    {
        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<RepetitionResult> _results = new List<RepetitionResult>();
        private GraspExercise _exercise;
        private TurnHandle _handle;
        private GameObject _water;
        private FakeGrab _hand;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _water = NewObject("Water");
            GameObject lever = NewObject("Lever");
            lever.SetActive(false);
            // Not lined up with the world, like the one at the washbasin.
            GameObject stand = NewObject("Stand");
            stand.transform.SetPositionAndRotation(new Vector3(0.3f, 0.9f, 0.4f), Quaternion.Euler(0f, 130f, 0f));
            lever.transform.SetParent(stand.transform, false);
            var transformer = lever.AddComponent<OneGrabRotateTransformer>();
            var grabbable = lever.AddComponent<Grabbable>();
            grabbable.InjectOptionalOneGrabTransformer(transformer);
            grabbable.InjectOptionalThrowWhenUnselected(false);
            var item = lever.AddComponent<GraspObject>();
            _handle = lever.AddComponent<TurnHandle>();
            _handle.SetParts(_water, null);
            lever.SetActive(true);
            _hand = new FakeGrab(grabbable);

            GameObject exercise = NewObject("Exercise");
            exercise.SetActive(false);
            var scenario = exercise.AddComponent<GraspScenario>();
            scenario.SetTask("turn_tap", "twist", GraspScenario.GoalType.Turn, "");
            scenario.SetObjects(item, null, null, null);
            _exercise = exercise.AddComponent<GraspExercise>();
            _exercise.SetScenarios(new[] { scenario }, null);
            _exercise.AutoStart = false;
            _exercise.RepetitionsPerScenario = 2;
            // Time for the simulated hand to let go: unlike a real one it isn't cut off by the exercise.
            _exercise.DelayBetweenRepetitions = 0.2f;
            _results.Clear();
            _exercise.RepetitionEnded += _results.Add;
            exercise.SetActive(true);
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            if (_exercise != null) _exercise.StopExercise();
            foreach (GameObject go in _objects) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            _objects.Clear();
            SessionContext.SetActiveMode(InputMode.None);
        }

        [UnityTest]
        public IEnumerator Turn_OnAndOff_IsASuccess()
        {
            _exercise.StartExercise();
            yield return null;
            _hand.GrabAt(LeverEnd(0f));
            yield return TurnTo(0f, 70f);
            Assert.AreEqual(70f, _handle.Angle, 1f);
            Assert.IsTrue(_water.activeSelf, "the water runs");
            Assert.IsEmpty(_results, "it is not off yet");
            yield return TurnTo(70f, 5f);

            Assert.AreEqual(1, _exercise.SuccessCount);
            Assert.AreEqual("turn_tap", _results[0].Item);
            Assert.AreEqual("grip=twist max_angle=70 grabs=1", _results[0].Reason);
            Assert.IsNaN(_results[0].FinalDistance);
            Assert.IsFalse(_water.activeSelf);
        }

        [UnityTest]
        public IEnumerator Turn_OnlyOn_IsNotASuccess()
        {
            _exercise.RepetitionsPerScenario = 1;
            _exercise.RepetitionTimeoutSeconds = 1.5f;
            _exercise.StartExercise();
            yield return null;
            _hand.GrabAt(LeverEnd(0f));
            yield return TurnTo(0f, 80f);
            _hand.Release();
            yield return null;
            Assert.AreEqual(80f, _handle.Angle, 1f, "it stays where it was let go");
            Assert.IsTrue(_exercise.IsRepetitionActive);

            float deadline = Time.realtimeSinceStartup + 4f;
            while (_exercise.IsRunning && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.AreEqual(0, _exercise.SuccessCount);
            Assert.AreEqual("grip=twist timeout max_angle=80 grabs=1", _results[0].Reason);
            Assert.IsFalse(_water.activeSelf, "no water after the exercise");
        }

        [UnityTest]
        public IEnumerator Turn_InTwoGrabs_AndTheNextRepetitionStartsAtZeroWithTheSameLimits()
        {
            _exercise.StartExercise();
            yield return null;
            _hand.GrabAt(LeverEnd(0f));
            yield return TurnTo(0f, 40f);
            _hand.Release();
            _hand.GrabAt(LeverEnd(40f));
            // Further than the lever can go.
            yield return TurnTo(40f, 120f);
            Assert.AreEqual(90f, _handle.Angle, 1f, "the stop");
            // From the stop it follows the hand again once the hand is back there.
            yield return TurnTo(120f, 8f);
            Assert.AreEqual(1, _exercise.SuccessCount);
            Assert.AreEqual("grip=twist max_angle=90 grabs=2", _results[0].Reason);
            _hand.Release();

            yield return WaitForRepetition(1);
            Assert.AreEqual(0f, _handle.Angle, 0.01f, "reset");
            _hand.GrabAt(LeverEnd(0f));
            yield return TurnTo(0f, -30f);
            Assert.AreEqual(0f, _handle.Angle, 0.5f, "still can't turn the wrong way");
            yield return TurnTo(-30f, 110f);
            Assert.AreEqual(90f, _handle.Angle, 0.5f, "still stops at 90");
        }

        [UnityTest]
        public IEnumerator Outline_BrightensWithin10Centimetres()
        {
            var effectors = NewObject("Effectors");
            LogAssert.ignoreFailingMessages = true;
            var tracked = effectors.AddComponent<TrackedEffectors>();
            LogAssert.ignoreFailingMessages = false;
            var hand = new FakeHand();
            tracked.SetSources(null, hand, null, null);
            SessionContext.SetActiveMode(InputMode.Hands);
            GameObject ball = NewObject("Ball");
            ball.transform.position = Vector3.up;
            var outline = ball.AddComponent<ProximityOutline>();
            outline.SetParts(Array.Empty<Renderer>(), ball.AddComponent<SphereCollider>());
            Physics.SyncTransforms();

            hand.Tip = Vector3.up + Vector3.right * 0.65f;
            yield return null;
            yield return null;
            Assert.IsFalse(outline.IsBright, "15 cm from the surface");
            hand.Tip = Vector3.up + Vector3.right * 0.58f;
            yield return null;
            Assert.IsTrue(outline.IsBright, "8 cm");
            var controller = new FakeController { Pose = new Pose(Vector3.up * 1.5f, Quaternion.identity) };
            tracked.SetSources(null, null, null, controller);
            SessionContext.SetActiveMode(InputMode.Controllers);
            yield return null;
            Assert.IsTrue(outline.IsBright, "controller");
            controller.Pose.position = Vector3.zero;
            yield return null;
            Assert.IsFalse(outline.IsBright);
        }

        [Test]
        public void Sequence_IsStablePerSeedAndKeepsRoomsTogether()
        {
            string[] rooms = { "table", "table", "table", "table", "bath", "bath" };
            var orders = new HashSet<string>();
            var firstRooms = new HashSet<string>();
            for (int seed = 0; seed < 60; seed++)
            {
                List<int> sequence = GraspExercise.BuildSequence(rooms, 3, seed);
                CollectionAssert.AreEqual(sequence, GraspExercise.BuildSequence(rooms, 3, seed));
                Assert.AreEqual(18, sequence.Count);
                for (int i = 0; i < rooms.Length; i++) Assert.AreEqual(3, sequence.Count(s => s == i));
                Assert.AreEqual(5, Enumerable.Range(1, 17).Count(i => sequence[i] != sequence[i - 1]), "repetitions of a scenario follow each other");
                Assert.AreEqual(1, Enumerable.Range(1, 17).Count(i => rooms[sequence[i]] != rooms[sequence[i - 1]]), "one change of room");
                orders.Add(string.Join("", sequence));
                firstRooms.Add(rooms[sequence[0]]);
            }
            Assert.Greater(orders.Count, 20);
            Assert.AreEqual(2, firstRooms.Count, "either room can come first");
            CollectionAssert.AreEqual(new[] { 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5 }, GraspExercise.BuildSequence(rooms, 2, null), "fixed order");
        }

        // ---------------------------------------------------------------- helpers

        private Vector3 LeverEnd(float angle) =>
            _handle.transform.position + _handle.transform.parent.rotation * Quaternion.Euler(0f, angle, 0f) * Vector3.forward * 0.1f;

        private IEnumerator TurnTo(float from, float to)
        {
            for (int i = 1; i <= 10; i++)
            {
                _hand.MoveTo(LeverEnd(Mathf.Lerp(from, to, i / 10f)));
                yield return null;
            }
        }

        private IEnumerator WaitForRepetition(int index)
        {
            float deadline = Time.realtimeSinceStartup + 3f;
            while (_exercise.RepIndex != index || !_exercise.IsRepetitionActive)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"Repetition {index} never started.");
                yield return null;
            }
            yield return null;
        }

        private GameObject NewObject(string name)
        {
            var go = new GameObject(name);
            _objects.Add(go);
            return go;
        }
    }
}
