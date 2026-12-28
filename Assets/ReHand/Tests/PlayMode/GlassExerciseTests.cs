using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using NUnit.Framework;
using Oculus.Interaction;
using ReHand.Core;
using ReHand.Exercises;
using UnityEngine;
using UnityEngine.TestTools;

namespace ReHand.Tests
{
    /// <summary>The glass exercise, on objects built in code: no house.unity and no headset.</summary>
    public class GlassExerciseTests
    {
        private const float PosTolerance = 0.001f;

        private static readonly Vector3 CoasterPosition = new Vector3(0.2f, 0.75f, 0.4f);
        private static readonly Vector3 HeadPosition = new Vector3(0f, 1.2f, 0f);
        private static readonly Vector3 AwayFromCoaster = CoasterPosition + new Vector3(0.3f, 0.1f, 0f);

        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<RepetitionResult> _results = new List<RepetitionResult>();
        private GraspExercise _exercise;
        private GraspObject _glass;
        private GraspScenario _scenario;
        private MouthZone _mouth;
        private FakeGrab _hand;
        private DataLogger _logger;
        private CultureInfo _culture;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _culture = Thread.CurrentThread.CurrentCulture;

            var head = NewObject("Head");
            head.transform.position = HeadPosition;

            _mouth = NewObject("Mouth").AddComponent<MouthZone>();
            _mouth.SetHead(head.transform);

            var coaster = NewObject("Coaster").AddComponent<PlacementSpot>();
            coaster.transform.position = CoasterPosition;

            var glass = NewObject("Glass");
            glass.SetActive(false);
            glass.transform.position = CoasterPosition;
            var body = glass.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            var transformer = glass.AddComponent<GrabFreeTransformer>();
            var grabbable = glass.AddComponent<Grabbable>();
            grabbable.InjectOptionalOneGrabTransformer(transformer);
            grabbable.InjectOptionalTwoGrabTransformer(transformer);
            grabbable.InjectOptionalRigidbody(body);
            grabbable.InjectOptionalThrowWhenUnselected(false);
            _glass = glass.AddComponent<GraspObject>();
            glass.SetActive(true);
            _hand = new FakeGrab(grabbable);

            var exercise = NewObject("Exercise");
            exercise.SetActive(false);
            _scenario = exercise.AddComponent<GraspScenario>();
            _scenario.SetTask("drink_water", "cylinder", GraspScenario.GoalType.DrinkThenPlace, "");
            _scenario.SetObjects(_glass, coaster, coaster, null);
            _scenario.SetDrinking(_mouth, null);
            _exercise = exercise.AddComponent<GraspExercise>();
            _exercise.SetScenarios(new[] { _scenario }, null);
            _exercise.AutoStart = false;
            _exercise.RepetitionsPerScenario = 1;
            _exercise.RepetitionTimeoutSeconds = 0f;
            _exercise.DelayBetweenRepetitions = 0f;
            _results.Clear();
            _exercise.RepetitionEnded += _results.Add;
            exercise.SetActive(true);

            yield return null; // let every Start run
        }

        [TearDown]
        public void TearDown()
        {
            Thread.CurrentThread.CurrentCulture = _culture;
            if (_exercise != null) _exercise.StopExercise();
            if (_logger != null)
            {
                _logger.EndSession();
                if (_logger.EventsFilePath != null) File.Delete(_logger.EventsFilePath);
                if (_logger.TrajectoryFilePath != null) File.Delete(_logger.TrajectoryFilePath);
                _logger = null;
            }
            SessionContext.SetParticipant("test", TrainedArm.Both);

            foreach (GameObject go in _objects) UnityEngine.Object.DestroyImmediate(go);
            _objects.Clear();
        }

        [UnityTest]
        public IEnumerator DrinkAndPutBack_IsASuccess()
        {
            _exercise.StartExercise();
            yield return null;

            yield return GrabAndDrink();
            _hand.MoveTo(CoasterPosition + new Vector3(0.02f, 0.02f, 0f));
            _hand.Release();
            yield return WaitUntil(() => !_exercise.IsRunning, 2f, "the exercise to finish");

            Assert.AreEqual(1, _exercise.SuccessCount);
            Assert.AreEqual(0, _exercise.MissCount);
            Assert.AreEqual(1, _results.Count);
            Assert.IsTrue(_results[0].Success);
            Assert.AreEqual("drink_water", _results[0].Item);
            Assert.AreEqual("grip=cylinder drunk=True grabs=1 drops=0", _results[0].Reason);
            yield return WaitForGlassOnCoaster();
        }

        [UnityTest]
        public IEnumerator DropAwayFromCoaster_ReturnsAndRepetitionContinues()
        {
            _exercise.StartExercise();
            yield return null;

            yield return GrabAndDrink();
            _hand.MoveTo(AwayFromCoaster);
            _hand.Release();
            Assert.That(Vector3.Distance(_glass.transform.position, AwayFromCoaster), Is.LessThan(PosTolerance));
            yield return WaitForGlassOnCoaster();

            AssertRepetitionStillActive();

            // The sip still counts, so picking it up and putting it down properly finishes the repetition.
            _hand.Grab();
            _hand.Release();
            Assert.AreEqual(1, _exercise.SuccessCount);
            Assert.AreEqual("grip=cylinder drunk=True grabs=2 drops=1", _results[0].Reason);
        }

        [UnityTest]
        public IEnumerator PutBackWithoutDrinking_IsNotASuccess()
        {
            _exercise.StartExercise();
            yield return null;

            _hand.Grab();
            _hand.MoveTo(AwayFromCoaster);
            yield return null;
            _hand.MoveTo(CoasterPosition);
            _hand.Release();
            yield return WaitForGlassOnCoaster();

            Assert.IsFalse(_scenario.HasDrunk);
            AssertRepetitionStillActive();
        }

        [UnityTest]
        public IEnumerator Timeout_IsAMiss()
        {
            _exercise.RepetitionTimeoutSeconds = 0.3f;
            _exercise.StartExercise();
            yield return null;
            Assert.AreEqual(0, _exercise.MissCount);

            yield return WaitUntil(() => !_exercise.IsRunning, 2f, "the repetition to time out");

            Assert.AreEqual(0, _exercise.SuccessCount);
            Assert.AreEqual(1, _exercise.MissCount);
            Assert.AreEqual(1, _results.Count);
            Assert.IsFalse(_results[0].Success);
            StringAssert.StartsWith("grip=cylinder timeout", _results[0].Reason);
            Assert.That(_results[0].Duration, Is.GreaterThanOrEqualTo(0.3f));
        }

        [UnityTest]
        public IEnumerator Csv_Has20ColumnsAndDotDecimals()
        {
            // Romanian writes 0,5: the files must not.
            Thread.CurrentThread.CurrentCulture = new CultureInfo("ro-RO");
            Assert.AreEqual("0,5", 0.5f.ToString(), "the test needs a culture with a decimal comma");

            SessionContext.SetParticipant("playmode-test", TrainedArm.Both);
            _logger = NewObject("Logger").AddComponent<DataLogger>();
            _logger.StartSession();

            _exercise.StartExercise();
            yield return null;
            yield return GrabAndDrink();
            _hand.MoveTo(CoasterPosition + new Vector3(0.03f, 0f, 0f));
            _hand.Release();
            Assert.AreEqual("0,5", 0.5f.ToString(), "the culture must last for the whole test");
            _logger.EndSession();

            string[] lines = File.ReadAllLines(_logger.EventsFilePath);
            List<string> header = ParseCsvLine(lines[0]);
            Assert.AreEqual(20, header.Count, "header columns");

            var repetitions = new List<List<string>>();
            for (int i = 1; i < lines.Length; i++)
            {
                List<string> row = ParseCsvLine(lines[i]);
                Assert.AreEqual(20, row.Count, $"columns in: {lines[i]}");
                StringAssert.DoesNotMatch(@"\d,\d", row[header.IndexOf("details")], "decimal comma in the details");
                if (row[header.IndexOf("event")] == "repetition") repetitions.Add(row);
            }

            Assert.AreEqual(1, repetitions.Count, "repetition rows");
            string Value(string column) => repetitions[0][header.IndexOf(column)];
            float Number(string column) => float.Parse(Value(column), NumberStyles.Float, CultureInfo.InvariantCulture);

            Assert.AreEqual("0.2", Value("target_x"));
            Assert.AreEqual("0.75", Value("target_y"));
            Assert.AreEqual("0.4", Value("target_z"));
            Assert.AreEqual("1", Value("success"));
            Assert.AreEqual(0.03f, Number("final_distance_m"), PosTolerance);
            Assert.AreEqual(Number("rep_end_s") - Number("rep_start_s"), Number("duration_s"), 0.001f);
            foreach (string column in new[] { "session_time_s", "rep_end_s", "duration_s", "final_distance_m" })
                StringAssert.IsMatch(@"^\d+(\.\d+)?$", Value(column), column);
        }

        // ---------------------------------------------------------------- helpers

        private GameObject NewObject(string name)
        {
            var go = new GameObject(name);
            _objects.Add(go);
            return go;
        }

        private IEnumerator GrabAndDrink()
        {
            _hand.Grab();
            Assert.IsTrue(_glass.IsHeld);
            // Bring the rim, not the pivot, to the mouth.
            _hand.MoveTo(_mouth.Position - (_glass.UsePoint - _glass.transform.position));
            yield return WaitUntil(() => _scenario.HasDrunk, 3f, "the sip");
        }

        private IEnumerator WaitForGlassOnCoaster() =>
            WaitUntil(() => !_glass.IsMoving && Vector3.Distance(_glass.transform.position, CoasterPosition) < PosTolerance,
                2f, "the glass to return to the coaster");

        private void AssertRepetitionStillActive()
        {
            Assert.IsTrue(_exercise.IsRepetitionActive);
            Assert.AreEqual(0, _exercise.RepIndex);
            Assert.AreEqual(0, _exercise.SuccessCount);
            Assert.AreEqual(0, _exercise.MissCount);
            Assert.IsEmpty(_results);
        }

        private static IEnumerator WaitUntil(Func<bool> condition, float seconds, string what)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"Gave up waiting for {what}.");
                yield return null;
            }
        }

        private static List<string> ParseCsvLine(string line)
        {
            var fields = new List<string>();
            var field = new StringBuilder();
            bool quoted = false;
            foreach (char c in line)
            {
                if (c == '"') quoted = !quoted;
                else if (c == ',' && !quoted)
                {
                    fields.Add(field.ToString());
                    field.Clear();
                }
                else field.Append(c);
            }
            fields.Add(field.ToString());
            return fields;
        }
    }
}
