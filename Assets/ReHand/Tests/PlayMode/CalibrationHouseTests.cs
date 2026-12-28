using System;
using System.Collections;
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
    /// <summary>Calibration and the coaster in the real house scene, with a simulated hand.</summary>
    public class CalibrationHouseTests
    {
        private TrackedEffectors _effectors;
        private CalibrationManager _calibration;
        private GraspExercise _exercise;
        private FakeHand _left;
        private FakeHand _right;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Without a headset the Meta SDK logs errors that have nothing to do with calibration.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("house", LoadSceneMode.Single);
            Object.FindAnyObjectByType<SessionManager>().StopSession();
            _effectors = Object.FindAnyObjectByType<TrackedEffectors>();
            _calibration = Object.FindAnyObjectByType<CalibrationManager>();
            _exercise = Object.FindAnyObjectByType<GraspExercise>(FindObjectsInactive.Include);
            _exercise.AutoStart = false;
            _left = new FakeHand();
            _right = new FakeHand();
            _effectors.SetSources(_left, _right, null, null);
            SessionContext.SetConfig(new SessionConfig { participantId = "test", dominantHand = DominantHand.Right });
            // The simulator may report controllers, which would switch the mode away from the simulated hand.
            Object.FindAnyObjectByType<InputModeManager>().enabled = false;
            SessionContext.SetActiveMode(InputMode.Hands);
            yield return null;
            // Wherever the scene starts.
            yield return Object.FindAnyObjectByType<StationManager>().GoTo("dining_table", automatic: true);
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
            SceneManager.SetActiveScene(SceneManager.CreateScene("AfterCalibrationTests" + Guid.NewGuid()));
            yield return SceneManager.UnloadSceneAsync(house);
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest]
        public IEnumerator Run_MeasuresTheDominantArm_AndTryAgainMeasuresAgain()
        {
            var panel = _calibration.GetComponentInChildren<VrPanel>(true);
            GameObject ghostArm = _calibration.transform.Find("GhostArm").gameObject;
            bool done = false;
            IEnumerator Run()
            {
                yield return _calibration.Run();
                done = true;
            }
            _calibration.StartCoroutine(Run());

            StretchTo(_left, 0.80f);
            yield return null;
            yield return null;
            Assert.IsTrue(ghostArm.activeSelf, "the pose is shown from the start");
            yield return WaitForQuestion(panel, 0.40f);
            Assert.IsFalse(ghostArm.activeSelf, "the ghost arm must not cover the question");
            Assert.That(ButtonDistance(panel), Is.InRange(0.25f, 0.37f), "a short reach must get to the buttons");
            Assert.AreEqual(CalibrationResult.Default, SessionContext.Calibration, "nothing is kept before Continue");

            StretchTo(_right, 0.70f);
            Press(panel, Texts.TryAgain);
            yield return null;
            yield return null;
            Assert.IsFalse(done);
            Assert.IsTrue(ghostArm.activeSelf, "shown again after Try again");
            yield return WaitForQuestion(panel, 0.70f);
            Assert.That(ButtonDistance(panel), Is.InRange(0.40f, 0.55f), "a long reach must not push the buttons away");
            yield return PointAndSelect(panel, Texts.Continue);
            yield return null;
            yield return null;

            Assert.IsTrue(done);
            Assert.IsFalse(panel.IsShown);
            Assert.AreEqual(0.70f, SessionContext.Calibration.armReach, 0.01f);
        }

        [Test]
        public void Coaster_FollowsTheReachAndStaysOnTheTable()
        {
            Transform coaster = Object.FindObjectsByType<PlacementSpot>(FindObjectsInactive.Include).First(p => p.name == "Coaster_DiningTable").transform;
            Transform glass = Object.FindObjectsByType<GraspObject>(FindObjectsInactive.Include).First(g => g.name == "Glass_Water").transform;
            Bounds table = GameObject.Find("SM_LPI_Table_Dining_01.001").GetComponentInChildren<Renderer>().bounds;
            float height = coaster.position.y;
            Vector3 seat = Object.FindAnyObjectByType<StationManager>().Current.Seat.FloorPose.position;

            float previous = 0f;
            foreach (float reach in new[] { ReachHold.ShortestReach, 0.60f, ReachHold.LongestReach })
            {
                SessionContext.SetCalibration(new CalibrationResult { armReach = reach, headHeight = 1.2f, shoulderHeight = 0.95f });
                _exercise.StartScenario("drink_water", 1);

                // The dining seat faces -X.
                float distance = seat.x - coaster.position.x;
                float nearest = seat.x - (table.max.x - 0.08f);
                Assert.AreEqual(Mathf.Max(0.75f * reach, nearest), distance, 0.001f, $"reach {reach}");
                Assert.Greater(distance, previous + 0.03f, "a longer reach must move it visibly");
                previous = distance;
                Assert.AreEqual(seat.z, coaster.position.z, 0.001f, "straight ahead");
                Assert.AreEqual(height, coaster.position.y, 0.0001f);
                Assert.That(Vector3.Distance(glass.position, coaster.position), Is.LessThan(0.001f), "the glass comes along");

                Physics.SyncTransforms();
                string[] blockers = Physics.OverlapCapsule(coaster.position + Vector3.up * 0.05f, coaster.position + Vector3.up * 0.15f, 0.04f, Physics.AllLayers, QueryTriggerInteraction.Ignore)
                    .Where(c => c.GetComponentInParent<GraspObject>() == null).Select(c => c.name).ToArray();
                Assert.IsEmpty(blockers, $"in the way at reach {reach}");
            }
        }

        // ---------------------------------------------------------------- helpers

        private void StretchTo(FakeHand hand, float reach) =>
            hand.Tip = _effectors.TrackingSpace.TransformPoint(_effectors.GetHeadTrackingPose().position + new Vector3(0f, -0.25f, reach));

        // Keeps the right hand stretched relative to the head, because the scene moves the participant to the seat after loading.
        private IEnumerator WaitForQuestion(VrPanel panel, float reach)
        {
            float deadline = Time.realtimeSinceStartup + 8f;
            while (!panel.GetComponentsInChildren<PokeButton>().Any(b => b.Label == Texts.Continue))
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail("The question never appeared.");
                StretchTo(_right, reach);
                yield return null;
            }
        }

        /// <summary>Horizontal distance from the head to the furthest button, measured like the reach.</summary>
        private float ButtonDistance(VrPanel panel) =>
            panel.GetComponentsInChildren<PokeButton>()
                .Max(b => Vector3.ProjectOnPlane(b.transform.position - _effectors.Head.position, Vector3.up).magnitude);

        /// <summary>Points a ray at the button and pulls the trigger, or pinches: both arrive as the same Select.</summary>
        private static IEnumerator PointAndSelect(VrPanel panel, string label)
        {
            PokeButton button = panel.GetComponentsInChildren<PokeButton>().First(b => b.Label == label);
            var origin = new GameObject("Ray");
            origin.SetActive(false);
            var selector = origin.AddComponent<VirtualSelector>();
            var ray = origin.AddComponent<RayInteractor>();
            ray.InjectAllRayInteractor(selector, origin.transform);
            origin.transform.SetPositionAndRotation(button.transform.position - button.transform.forward * 0.2f, button.transform.rotation);
            origin.SetActive(true);
            yield return null;
            yield return null;
            Assert.IsTrue(button.IsHovered, "the ray must find the button");
            Assert.IsTrue(panel.IsShown, "pointing alone must not press");
            selector.Select();
            yield return null;
            yield return null;
            selector.Unselect();
            Object.Destroy(origin);
        }

        private static void Press(VrPanel panel, string label) =>
            panel.GetComponentsInChildren<PokeButton>().First(b => b.Label == label).Press();
    }
}
