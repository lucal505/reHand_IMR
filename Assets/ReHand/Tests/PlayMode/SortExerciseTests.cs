using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Oculus.Interaction;
using ReHand.Core;
using ReHand.Exercises;
using UnityEngine;
using UnityEngine.TestTools;

namespace ReHand.Tests
{
    /// <summary>The sorting exercise, on objects built in code: no house.unity and no headset.</summary>
    public class SortExerciseTests
    {
        private static readonly Vector3 Nowhere = new Vector3(0f, 1.3f, 0f);
        private static readonly SortCategory[] Categories = { SortCategory.Plate, SortCategory.Glass, SortCategory.Mug, SortCategory.Cutlery };

        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<RepetitionResult> _results = new List<RepetitionResult>();
        private SortExercise _exercise;
        private DataLogger _logger;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            SessionContext.SetConfig(new SessionConfig { participantId = "test" });
            var destinations = new List<SortDestination>();
            var items = new List<SortItem>();
            foreach (SortCategory category in Categories)
            {
                GameObject place = NewObject("Place" + category);
                place.transform.position = new Vector3(-0.45f + 0.3f * (int)category, 0.9f, 0.7f);
                var spot = place.AddComponent<PlacementSpot>();
                spot.SnapRadius = 0.1f;
                var destination = place.AddComponent<SortDestination>();
                destination.SetUp(category, spot, 0f);
                destinations.Add(destination);
                GameObject ghost = NewObject("Ghost" + category);
                ghost.transform.position = place.transform.position;

                GameObject thing = NewObject("Item" + category);
                thing.SetActive(false);
                var body = thing.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                var transformer = thing.AddComponent<GrabFreeTransformer>();
                var grabbable = thing.AddComponent<Grabbable>();
                grabbable.InjectOptionalOneGrabTransformer(transformer);
                grabbable.InjectOptionalTwoGrabTransformer(transformer);
                grabbable.InjectOptionalRigidbody(body);
                grabbable.InjectOptionalThrowWhenUnselected(false);
                var item = thing.AddComponent<SortItem>();
                item.SetUp(category, ghost.transform, 0f);
                item.SetStart(new Vector3(-0.45f + 0.3f * (int)category, 0.9f, 0.3f), Quaternion.identity);
                items.Add(item);
            }

            GameObject exercise = NewObject("Exercise");
            exercise.SetActive(false);
            _exercise = exercise.AddComponent<SortExercise>();
            _exercise.SetSceneObjects(items.ToArray(), destinations.ToArray(), null);
            _exercise.AutoStart = false;
            _exercise.Repetitions = 4;
            _exercise.RepetitionTimeoutSeconds = 0f;
            _exercise.RoundPause = 0.05f;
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
            foreach (GameObject go in _objects) UnityEngine.Object.DestroyImmediate(go);
            _objects.Clear();
        }

        [UnityTest]
        public IEnumerator AllObjectsAreOut_AndCanBePutAwayInAnyOrder()
        {
            yield return StartExercise();
            Assert.AreEqual(4, _exercise.Waiting.Count);
            Assert.IsTrue(_exercise.Items.All(i => i.gameObject.activeSelf && i.IsGhostShown));

            // Not the order they were laid out in.
            foreach (SortItem item in _exercise.Waiting.Reverse().ToArray())
            {
                int before = _results.Count;
                GrabAndRelease(item, item.RestPose.position + new Vector3(0.03f, 0f, 0.04f));
                Assert.AreEqual(before + 1, _results.Count);
                RepetitionResult result = _results[before];
                Assert.IsTrue(result.Success);
                Assert.AreEqual(0.05f, result.FinalDistance, 0.001f);
                Assert.AreEqual(item.Category.ToString().ToLowerInvariant(), result.Item);
                Assert.AreEqual("wrong=0 drops=0", result.Reason);
                Assert.IsFalse(item.IsGhostShown, "the object takes the place of its blue copy");
                if (before == 0)
                {
                    yield return WaitUntil(() => IsAt(item, item.RestPose), "the object to snap");
                    Assert.IsTrue(item.gameObject.activeSelf, "it stays where it was put");
                }
            }
            yield return WaitUntil(() => !_exercise.IsRunning, "the exercise to finish");
            Assert.AreEqual(4, _exercise.SuccessCount);
            Assert.IsFalse(_exercise.Items.Any(i => i.gameObject.activeSelf || i.IsGhostShown), "cleared at the end");
        }

        [UnityTest]
        public IEnumerator WrongDestinationAndDrop_ReturnAreCountedAndLogged()
        {
            _logger = NewObject("Logger").AddComponent<DataLogger>();
            _logger.StartSession();
            yield return StartExercise();
            SortItem mug = Item(SortCategory.Mug);

            GrabAndRelease(mug, Item(SortCategory.Plate).RestPose.position);
            yield return ExpectReturn(mug);
            GrabAndRelease(mug, Nowhere);
            yield return ExpectReturn(mug);
            GrabAndRelease(mug, Nowhere);
            yield return ExpectReturn(mug);
            GrabAndRelease(mug, mug.RestPose.position);
            Assert.IsTrue(_results.Single().Success);
            Assert.AreEqual("wrong=1 drops=2", _results[0].Reason);

            _logger.EndSession();
            string[] lines = File.ReadAllLines(_logger.EventsFilePath);
            StringAssert.Contains("category=plate", lines.Single(l => l.Contains(",wrong_place,")));
            Assert.AreEqual(2, lines.Count(l => l.Contains(",drop,")));
            Assert.AreEqual(1, lines.Count(l => l.Contains(",repetition,mug,")));
        }

        [UnityTest]
        public IEnumerator TwoHands_TheSecondObjectStaysInTheHand()
        {
            yield return StartExercise();
            SortItem mug = Item(SortCategory.Mug), glass = Item(SortCategory.Glass);
            var left = new FakeGrab(mug.GetComponent<Grabbable>());
            var right = new FakeGrab(glass.GetComponent<Grabbable>());
            left.Grab();
            right.Grab();
            left.MoveTo(mug.RestPose.position);
            left.Release();
            yield return null;
            Assert.IsTrue(glass.IsHeld);
            Assert.IsTrue(glass.GetComponent<SortItem>().gameObject.activeSelf);
            right.MoveTo(glass.RestPose.position);
            right.Release();
            CollectionAssert.AreEqual(new[] { "mug", "glass" }, _results.Select(r => r.Item));
        }

        [UnityTest]
        public IEnumerator Timeout_IsAMissAndTheObjectsStay()
        {
            _exercise.RepetitionTimeoutSeconds = 0.3f;
            _exercise.Repetitions = 2;
            yield return StartExercise();
            Assert.AreEqual(2, _exercise.Waiting.Count);
            yield return WaitUntil(() => _results.Count == 1, "the timeout");
            Assert.IsFalse(_results[0].Success);
            Assert.IsNaN(_results[0].FinalDistance);
            Assert.AreEqual(2, _exercise.Waiting.Count);
            yield return WaitUntil(() => !_exercise.IsRunning, "the second timeout");
            Assert.AreEqual(2, _exercise.MissCount);
        }

        [UnityTest]
        public IEnumerator Pause_IsNotADrop()
        {
            yield return StartExercise();
            SortItem mug = Item(SortCategory.Mug);
            var hand = new FakeGrab(mug.GetComponent<Grabbable>());
            hand.Grab();
            hand.MoveTo(Nowhere);
            _exercise.Pause();
            hand.Release();
            yield return ExpectReturn(mug);
            _exercise.Resume();
            GrabAndRelease(mug, mug.RestPose.position);
            Assert.AreEqual("wrong=0 drops=0", _results.Single().Reason);
        }

        [Test]
        public void Rounds_AreStablePerSeedAndTakeTurns()
        {
            var items = new List<SortCategory> { SortCategory.Plate, SortCategory.Mug, SortCategory.Cutlery, SortCategory.Cutlery, SortCategory.Cutlery };
            for (int seed = 0; seed < 40; seed++)
            {
                var used = new int[items.Count];
                foreach ((int count, int round) in new[] { 3, 3, 2, 2 }.Select((c, r) => (c, r)))
                {
                    List<int> picked = SortRounds.Pick(seed, round, items, used, count);
                    CollectionAssert.AreEqual(picked, SortRounds.Pick(seed, round, items, used, count));
                    Assert.AreEqual(count, picked.Select(i => items[i]).Distinct().Count(), "one of a category at a time");
                    foreach (int i in picked) used[i]++;
                }
                int cutlery = used[2] + used[3] + used[4];
                foreach (int n in new[] { used[0], used[1], cutlery }) Assert.That(n, Is.InRange(3, 4), $"seed {seed}: evenly");
                Assert.That(Mathf.Min(used[2], used[3], used[4]), Is.EqualTo(1), $"seed {seed}: fork, knife and spoon");
            }
        }

        [Test]
        public void Positions_AreShuffledEveryRoundAndStablePerSeed()
        {
            var seen = new HashSet<string>();
            for (int seed = 0; seed < 40; seed++)
            {
                for (int round = 0; round < 4; round++)
                {
                    int[] order = SortRounds.Order(seed, round, 1, 3);
                    CollectionAssert.AreEquivalent(new[] { 0, 1, 2 }, order);
                    CollectionAssert.AreEqual(order, SortRounds.Order(seed, round, 1, 3));
                    if (round > 0) CollectionAssert.AreNotEqual(SortRounds.Order(seed, round - 1, 1, 3), order, "different from the round before");
                    seen.Add(string.Join(",", order));
                }
            }
            Assert.AreEqual(6, seen.Count, "every arrangement comes up");
        }

        // ---------------------------------------------------------------- helpers

        private GameObject NewObject(string name)
        {
            var go = new GameObject(name);
            _objects.Add(go);
            return go;
        }

        private IEnumerator StartExercise()
        {
            _exercise.StartExercise();
            // Let the components of the objects start.
            yield return null;
            yield return null;
        }

        private SortItem Item(SortCategory category) => _exercise.Items.First(i => i.Category == category);

        private static bool IsAt(SortItem item, Pose pose) =>
            !item.IsMoving && Vector3.Distance(item.transform.position, pose.position) < 0.001f;

        private static void GrabAndRelease(SortItem item, Vector3 position)
        {
            var hand = new FakeGrab(item.GetComponent<Grabbable>());
            hand.Grab();
            Assert.IsTrue(item.IsHeld);
            hand.MoveTo(position);
            hand.Release();
        }

        private IEnumerator ExpectReturn(SortItem item)
        {
            yield return WaitUntil(() => IsAt(item, item.StartPose), "the object to glide back");
            Assert.IsTrue(_exercise.IsRepetitionActive);
            Assert.IsTrue(_exercise.Waiting.Contains(item));
            Assert.IsEmpty(_results);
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
