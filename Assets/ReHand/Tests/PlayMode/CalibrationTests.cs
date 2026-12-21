using NUnit.Framework;
using ReHand.Core;
using ReHand.Session;
using UnityEngine;

namespace ReHand.Tests
{
    public class CalibrationTests
    {
        private const float Frame = 0.02f;
        private static readonly Vector3 Head = new Vector3(0.1f, 1.3f, 0.2f);

        private ReachHold _hold;

        [SetUp]
        public void SetUp() => _hold = new ReachHold(3f, 0.35f, 0.03f);

        [TearDown]
        public void TearDown() => SessionContext.SetCalibration(CalibrationResult.Default);

        [Test]
        public void SteadyHand_FinishesAfterThreeSeconds()
        {
            Hold(2.9f, 0.6f);
            Assert.IsFalse(_hold.IsDone);
            Hold(0.2f, 0.6f);
            Assert.IsTrue(_hold.IsDone);

            CalibrationResult result = _hold.Result;
            Assert.AreEqual(0.6f, result.armReach, 0.001f, "horizontal distance only");
            Assert.AreEqual(1.3f, result.headHeight, 0.001f);
            Assert.AreEqual(1.05f, result.shoulderHeight, 0.001f);
        }

        [Test]
        public void SmallTremor_StillFinishes()
        {
            for (float t = 0f; t < 3.2f; t += Frame) _hold.Add(Head, Hand(0.6f + 0.02f * Mathf.Sin(t * 30f)), Frame);
            Assert.IsTrue(_hold.IsDone);
        }

        [Test]
        public void MovingHand_NeverFinishes()
        {
            // Slowly forward and back, 10 cm: never still for 3 s.
            for (float t = 0f; t < 20f; t += Frame)
            {
                _hold.Add(Head, Hand(0.6f + 0.05f * Mathf.Sin(t * 2f)), Frame);
                Assert.IsFalse(_hold.IsDone, $"at {t:F1} s");
            }
        }

        [Test]
        public void Moving_StartsTheHoldAgain()
        {
            Hold(2.5f, 0.6f);
            Hold(2.5f, 0.7f);
            Assert.IsFalse(_hold.IsDone);
            Hold(0.6f, 0.7f);
            Assert.IsTrue(_hold.IsDone);
            Assert.AreEqual(0.7f, _hold.Result.armReach, 0.001f, "the first position must not count");
        }

        [Test]
        public void ArmNotStretched_DoesNotCount()
        {
            Hold(5f, 0.34f);
            Assert.AreEqual(0f, _hold.Progress);
        }

        [TestCase(0.37f, 0.40f)]
        [TestCase(0.60f, 0.60f)]
        [TestCase(1.10f, 0.85f)]
        public void Reach_IsClamped(float measured, float expected)
        {
            Hold(3.2f, measured);
            Assert.IsTrue(_hold.IsDone);
            Assert.AreEqual(expected, _hold.Result.armReach, 0.001f);
        }

        [Test]
        public void ReachSpace_AzimuthZeroAndNinety()
        {
            var seat = new GameObject("Seat").AddComponent<SeatAnchor>();
            try
            {
                // Faces -X, so its right is +Z.
                seat.transform.SetPositionAndRotation(new Vector3(1f, 0f, 2f), Quaternion.Euler(0f, 270f, 0f));
                SessionContext.SetCalibration(new CalibrationResult { armReach = 0.5f, headHeight = 1.3f, shoulderHeight = 1.05f });

                AssertPoint(new Vector3(0.6f, 0.80f, 2f), ReachSpace.Point(seat, 0.8f, 0f, HeightLevel.Table));
                AssertPoint(new Vector3(1f, 1.05f, 2.4f), ReachSpace.Point(seat, 0.8f, 90f, HeightLevel.Shoulder));
            }
            finally
            {
                Object.DestroyImmediate(seat.gameObject);
            }
        }

        [Test]
        public void NewParticipant_StartsWithTheDefaults()
        {
            SessionContext.SetParticipant("1", TrainedArm.Both);
            SessionContext.SetCalibration(new CalibrationResult { armReach = 0.5f, headHeight = 1.3f, shoulderHeight = 1.05f });
            SessionContext.SetParticipant("1", TrainedArm.Left);
            Assert.AreEqual(0.5f, SessionContext.Calibration.armReach);
            SessionContext.SetParticipant("test", TrainedArm.Both);
            Assert.AreEqual(CalibrationResult.Default, SessionContext.Calibration);
        }

        private void Hold(float seconds, float reach)
        {
            for (float t = 0f; t < seconds; t += Frame) _hold.Add(Head, Hand(reach), Frame);
        }

        // At shoulder height, so the straight-line distance is longer than the horizontal one.
        private static Vector3 Hand(float reach) => Head + new Vector3(0f, -0.25f, reach);

        private static void AssertPoint(Vector3 expected, Vector3 actual) =>
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(0.001f), $"expected {expected:F3}, was {actual:F3}");
    }
}
