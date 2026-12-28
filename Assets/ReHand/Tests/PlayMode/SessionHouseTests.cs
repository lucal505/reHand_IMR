using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Oculus.Interaction.Locomotion;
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
    /// <summary>Whole sessions in the house scene, with a simulated participant who presses the buttons.</summary>
    public class SessionHouseTests
    {
        /// <summary>Every repetition succeeds after a moment.</summary>
        private class FakeExercise : ExerciseBase
        {
            protected override void OnRepetitionBegin(int repIndex) { }

            protected override void OnRepetitionUpdate()
            {
                if (RepetitionElapsed > 0.1f) CompleteRepetition(true, ExerciseId, Vector3.zero, 0f, "");
            }
        }

        private class FakeStep : SessionStep
        {
            public Action OnRun;
            public int Runs;

            public override IEnumerator Run()
            {
                Runs++;
                OnRun?.Invoke();
                yield return null;
            }
        }

        private readonly List<SessionManager.State> _states = new List<SessionManager.State>();
        private SessionManager _session;
        private TrackedEffectors _effectors;
        private FakeHand _hand;
        private FakeController _controller;
        private VrPanel _panel;
        private VrPanel _calibrationPanel;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Without a headset the Meta SDK logs errors that have nothing to do with the session.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("house", LoadSceneMode.Single);
            _session = Object.FindAnyObjectByType<SessionManager>();
            _session.StopSession();
            _session.QuickTest = true;
            _states.Clear();
            _session.StateChanged += _states.Add;
            _panel = _session.GetComponentInChildren<VrPanel>(true);
            _calibrationPanel = Object.FindAnyObjectByType<CalibrationManager>().GetComponentInChildren<VrPanel>(true);

            _effectors = Object.FindAnyObjectByType<TrackedEffectors>();
            _hand = new FakeHand();
            _controller = new FakeController();
            _effectors.SetSources(null, _hand, null, _controller);
            // The simulator may report another mode than the simulated participant uses.
            Object.FindAnyObjectByType<InputModeManager>().enabled = false;
            if (Application.isBatchMode) Object.FindAnyObjectByType<FirstPersonLocomotor>().enabled = false;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _session.StopSession();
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
            SessionContext.SetBlockMode(InputMode.None);
            // The other tests expect a scene without the camera rig.
            Scene house = SceneManager.GetSceneByName("house");
            SceneManager.SetActiveScene(SceneManager.CreateScene("AfterSessionTests" + Guid.NewGuid()));
            yield return SceneManager.UnloadSceneAsync(house);
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator QuickTest_WithFakeExercises_RunsBothBlocksToTheEnd()
        {
            _session.SetExercises(NewFake("reach", "hallway"), NewFake("sort", "kitchen"), NewFake("grasp", "dining_table"));
            FakeStep tutorial = NewStep(), questionnaire = NewStep();
            // Preference and results stay empty.
            _session.SetSteps(SetupFor("1"), tutorial, questionnaire, null, null);
            _session.StartSession();

            float deadline = Time.realtimeSinceStartup + 120f;
            while (_session.CurrentState != SessionManager.State.Finished)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"Stuck in {_session.CurrentState}.");
                ActAsParticipant(InputMode.Hands);
                yield return null;
            }

            Assert.AreEqual(2, tutorial.Runs);
            Assert.AreEqual(2, questionnaire.Runs);
            CollectionAssert.DoesNotContain(_states, SessionManager.State.Preference);
            CollectionAssert.DoesNotContain(_states, SessionManager.State.Results);
            Assert.AreEqual(1, _states.Count(s => s == SessionManager.State.Calibration));
            Assert.AreEqual(4, _states.Count(s => s == SessionManager.State.Rest), "not after the last exercise");
            Assert.AreEqual(2, _states.Count(s => s == SessionManager.State.PartIntro));
            Assert.AreEqual(6, _states.Count(s => s == SessionManager.State.ExerciseIntro), "every exercise is described");
            Assert.AreEqual(0.6f, SessionContext.Calibration.armReach, 0.05f);
            Assert.IsTrue(_panel.IsShown, "Thank you");
            Assert.IsFalse(DataLogger.Instance.IsSessionActive);

            string[][] rows = File.ReadAllLines(DataLogger.Instance.EventsFilePath).Skip(1).Select(l => l.Split(',')).ToArray();
            CollectionAssert.AreEqual(new[] { "Hands", "Controllers" }, Items(rows, "block_start"));
            CollectionAssert.AreEqual(new[] { "Hands", "Controllers" }, Items(rows, "block_end"));
            string[] hands = rows.Where(r => r[7] == "repetition" && r[3] == "Hands").Select(r => r[5] + "/" + r[6]).ToArray();
            string[] controllers = rows.Where(r => r[7] == "repetition" && r[3] == "Controllers").Select(r => r[5] + "/" + r[6]).ToArray();
            CollectionAssert.AreEquivalent(new[] { "hallway/reach", "kitchen/sort", "dining_table/grasp" }, hands, "one repetition each, at its station");
            CollectionAssert.AreEqual(hands, controllers, "both blocks are identical");
            CollectionAssert.AreEqual(_session.Sequence, hands.Select(h => h.Split('/')[1]));
            Assert.AreEqual(4, Items(rows, "rest_start").Length);
            Assert.AreEqual(4, Items(rows, "rest_end").Length);
            Assert.AreEqual(Items(rows, "step_start").Length, Items(rows, "step_end").Length);
            string[] logged = Items(rows, "session_config");
            foreach (var field in typeof(SessionConfig).GetFields().Where(f => !f.IsStatic)) CollectionAssert.Contains(logged, field.Name);
        }

        /// <summary>The real exercises end in other places; every panel must still appear in front of the participant.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator SkippingEveryStep_WithTheRealExercises_ReachesTheEnd()
        {
            // Teleport: the marker is never selected, so skipping must do the trip.
            _session.SetSteps(SetupFor("2", TravelMode.Teleport), null, null, null, null);
            _session.StartSession();
            ExerciseBase[] exercises = Object.FindObjectsByType<ExerciseBase>(FindObjectsInactive.Include);
            var ran = new List<string>();
            foreach (ExerciseBase exercise in exercises)
                exercise.OnExerciseStarted.AddListener(() => ran.Add($"{SessionContext.BlockMode} {exercise.ExerciseId} {SessionContext.Station} {exercise.Repetitions}"));

            float deadline = Time.realtimeSinceStartup + 120f;
            while (_session.CurrentState != SessionManager.State.Finished)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"Stuck in {_session.CurrentState}.");
                SessionManager.State state = _session.CurrentState;
                float until = Time.realtimeSinceStartup + (state == SessionManager.State.Exercise ? 1.5f : 0.4f);
                while (_session.CurrentState == state && Time.realtimeSinceStartup < until) yield return null;
                if (_session.CurrentState != state) continue;
                if (_panel.IsShown)
                    Assert.That(Vector3.Distance(_panel.transform.position, _effectors.Head.position), Is.LessThan(0.8f), $"{state}: the panel was left behind");
                _session.SkipStep();
                yield return null;
                yield return null;
            }

            Assert.AreEqual(6, ran.Count, string.Join("\n", ran));
            string[] block1 = ran.Take(3).ToArray(), block2 = ran.Skip(3).ToArray();
            CollectionAssert.AreEquivalent(new[] { "Controllers reach hallway 1", "Controllers sort kitchen 1", "Controllers grasp dining_table 6" }, block1,
                "one repetition; the grasp exercise has six scenarios");
            CollectionAssert.AreEqual(block1.Select(r => r.Replace("Controllers", "Hands")), block2);
            Assert.IsFalse(_calibrationPanel.IsShown);
            Assert.AreEqual(0f, Object.FindAnyObjectByType<ScreenFader>().Alpha, "the view is clear");
        }

        [UnityTest]
        public IEnumerator Rest_NeedLonger_WaitsForContinue()
        {
            _session.SetExercises(NewFake("reach", "hallway"), NewFake("sort", "kitchen"), NewFake("grasp", "dining_table"));
            _session.SetSteps(SetupFor("1"), null, null, null, null);
            _session.StartSession();
            float deadline = Time.realtimeSinceStartup + 40f;
            while (_session.CurrentState != SessionManager.State.Rest)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"Stuck in {_session.CurrentState}.");
                ActAsParticipant(InputMode.Hands);
                yield return null;
            }
            yield return null;
            Press(_panel, Texts.NeedLonger);
            yield return new WaitForSecondsRealtime(6f);
            Assert.AreEqual(SessionManager.State.Rest, _session.CurrentState, "longer than the break of the quick test");
            Press(_panel, Texts.Continue);
            yield return null;
            yield return null;
            Assert.AreNotEqual(SessionManager.State.Rest, _session.CurrentState);
        }

        /// <summary>With the real reach exercise, which moves the participant right after it starts.</summary>
        [UnityTest]
        public IEnumerator WrongMode_PausesTheExerciseUntilTheRightOneIsBack()
        {
            var setup = NewStep();
            setup.OnRun = () => SessionContext.SetConfig(new SessionConfig { participantId = "1", exercises = new List<string> { "reach" } });
            _session.SetSteps(setup, null, null, null, null);
            _session.StartSession();
            var reach = Object.FindAnyObjectByType<ReachExercise>(FindObjectsInactive.Include);
            StationMarker marker = Object.FindAnyObjectByType<StationMarker>(FindObjectsInactive.Include);
            float deadline = Time.realtimeSinceStartup + 40f;
            bool described = false;
            while (!reach.IsRunning)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"Stuck in {_session.CurrentState}.");
                ActAsParticipant(InputMode.Hands);
                Assert.IsFalse(marker.IsShown, "no circle by default");
                if (_session.CurrentState == SessionManager.State.ExerciseIntro && _panel.IsShown) described = true;
                yield return null;
            }
            Assert.IsTrue(described);
            Assert.IsFalse(_panel.IsShown, "the description is gone");
            // Away from every object, so that nothing is touched by accident.
            _hand.Tip = new Vector3(0f, 10f, 0f);

            SessionContext.SetActiveMode(InputMode.None);
            yield return new WaitForSecondsRealtime(0.8f);
            Assert.IsFalse(reach.IsPaused, "losing the hands isn't the wrong mode");

            SessionContext.SetActiveMode(InputMode.Controllers);
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.IsFalse(reach.IsPaused, "a short flicker");
            yield return new WaitForSecondsRealtime(1.5f);
            Assert.IsTrue(reach.IsPaused);
            Assert.IsTrue(_panel.IsShown);
            Assert.AreEqual(Texts.PutControllersDown, _panel.GetComponentsInChildren<TMPro.TMP_Text>().First(t => t.name == "Title").text);
            Assert.That(Vector3.Distance(_panel.transform.position, _effectors.Head.position), Is.LessThan(0.8f), "in front of the participant");
            float elapsed = reach.RepetitionElapsed;
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.AreEqual(elapsed, reach.RepetitionElapsed, "the time stands still");

            SessionContext.SetActiveMode(InputMode.Hands);
            yield return null;
            yield return null;
            yield return null;
            Assert.IsFalse(reach.IsPaused);
            Assert.IsFalse(_panel.IsShown);
        }

        [UnityTest]
        public IEnumerator Align_WorksSeatedAndStanding([Values(1.2f, 1.75f)] float eyeHeight)
        {
            yield return null;
            // Stop the rig from following the (missing) headset and stand somewhere in the play area, turned away.
            var rig = _effectors.CameraRig;
            rig.enabled = false;
            foreach (Transform eye in new[] { rig.centerEyeAnchor, rig.leftEyeAnchor, rig.rightEyeAnchor })
                eye.SetLocalPositionAndRotation(new Vector3(0.4f, eyeHeight, -0.3f), Quaternion.Euler(0f, 70f, 0f));
            // Let the locomotor adapt to the new height.
            for (int i = 0; i < 10; i++) yield return null;

            var stations = Object.FindAnyObjectByType<StationManager>();
            foreach (string id in new[] { "dining_table", "kitchen", "hallway", "bathroom" })
            {
                yield return stations.GoTo(id, automatic: true);
                for (int i = 0; i < 5; i++) yield return null;
                Pose seat = stations.Current.Seat.FloorPose;
                Transform head = _effectors.Head;
                Assert.That(Vector3.ProjectOnPlane(head.position - seat.position, Vector3.up).magnitude, Is.LessThan(0.11f), id + ": position");
                Assert.That(Vector3.Angle(Vector3.ProjectOnPlane(head.forward, Vector3.up), seat.rotation * Vector3.forward), Is.LessThan(2f), id + ": facing");
                Assert.AreEqual(eyeHeight, head.position.y - seat.position.y, 0.05f, id + ": the real floor stays the floor");
            }
        }

        // ---------------------------------------------------------------- helpers

        private void ActAsParticipant(InputMode firstMode)
        {
            switch (_session.CurrentState)
            {
                case SessionManager.State.Welcome:
                    Press(_panel, Texts.Yes);
                    break;
                case SessionManager.State.PartIntro:
                    Press(_panel, Texts.Continue);
                    break;
                case SessionManager.State.ModePrompt:
                    bool firstBlock = !_states.Contains(SessionManager.State.Exercise);
                    InputMode other = firstMode == InputMode.Hands ? InputMode.Controllers : InputMode.Hands;
                    SessionContext.SetActiveMode(firstBlock ? firstMode : other);
                    break;
                case SessionManager.State.Calibration:
                    _hand.Tip = _effectors.TrackingSpace.TransformPoint(_effectors.GetHeadTrackingPose().position + new Vector3(0f, -0.25f, 0.6f));
                    Press(_calibrationPanel, Texts.Continue);
                    break;
            }
        }

        /// <summary>Presses the button if it is there.</summary>
        private static void Press(VrPanel panel, string label)
        {
            if (!panel.IsShown) return;
            PokeButton button = panel.GetComponentsInChildren<PokeButton>().FirstOrDefault(b => b.Label == label);
            if (button != null) button.Press();
        }

        private static string[] Items(string[][] rows, string eventName) => rows.Where(r => r[7] == eventName).Select(r => r[8]).ToArray();

        private FakeStep NewStep() => new GameObject("Step").AddComponent<FakeStep>();

        private FakeStep SetupFor(string id, TravelMode travel = TravelMode.Automatic)
        {
            FakeStep step = NewStep();
            step.OnRun = () => SessionContext.SetConfig(new SessionConfig { participantId = id, travel = travel });
            return step;
        }

        private static FakeExercise NewFake(string id, string station)
        {
            Station parent = Object.FindObjectsByType<Station>(FindObjectsInactive.Include).First(s => s.Id == station);
            var go = new GameObject("Fake " + id);
            go.transform.SetParent(parent.Content.transform, false);
            var fake = go.AddComponent<FakeExercise>();
            // The id can only be set in the Inspector.
            JsonUtility.FromJsonOverwrite($"{{\"_exerciseId\":\"{id}\"}}", fake);
            fake.DelayBetweenRepetitions = 0f;
            return fake;
        }
    }
}
