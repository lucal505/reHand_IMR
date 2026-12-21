using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ReHand.Core;
using ReHand.UI;
using UnityEngine;
using UnityEngine.TestTools;

namespace ReHand.Tests
{
    /// <summary>Poke button and fader, with simulated tips read through the real TrackedEffectors.</summary>
    public class UiTests
    {
        // What the task asks for, so a changed default in TrackedEffectors is noticed.
        private static readonly Vector3 ControllerTipOffset = new Vector3(0f, 0f, 0.05f);
        private const float InFront = -0.03f;
        private const float Pushed = 0.015f;

        private readonly List<GameObject> _objects = new List<GameObject>();
        private FakeHand _hand;
        private FakeController _controller;
        private PokeButton _button;
        private int _presses;

        [SetUp]
        public void SetUp()
        {
            // There is no camera rig here; the tips are given directly.
            LogAssert.Expect(LogType.Error, new Regex("no OVRCameraRig"));
            LogAssert.Expect(LogType.Warning, new Regex("references were not found"));
            var effectors = NewObject("Effectors").AddComponent<TrackedEffectors>();
            _hand = new FakeHand();
            _controller = new FakeController();
            effectors.SetSources(null, _hand, null, _controller);

            GameObject button = NewObject("Button");
            // Turned and away from the origin, so a mix-up of world and local axes fails.
            button.transform.SetPositionAndRotation(new Vector3(1f, 1.2f, -2f), Quaternion.Euler(20f, 130f, 0f));
            _button = button.AddComponent<PokeButton>();
            _presses = 0;
            _button.Pressed += () => _presses++;
        }

        [TearDown]
        public void TearDown()
        {
            SessionContext.SetActiveMode(InputMode.None);
            foreach (GameObject go in _objects) if (go != null) Object.DestroyImmediate(go);
            _objects.Clear();
        }

        [UnityTest]
        public IEnumerator TipThroughTheFront_PressesOnce([Values(InputMode.Hands, InputMode.Controllers)] InputMode mode)
        {
            SessionContext.SetActiveMode(mode);
            yield return MoveTip(0f, 0f, InFront);
            yield return MoveTip(0f, 0f, 0.008f);
            Assert.AreEqual(0, _presses, "not deep enough yet");
            yield return MoveTip(0f, 0f, 0.012f);
            Assert.AreEqual(1, _presses);
            yield return MoveTip(0f, 0f, 0.03f);
            yield return MoveTip(0f, 0f, 0.005f);
            yield return MoveTip(0f, 0f, 0.012f);
            Assert.AreEqual(1, _presses, "the tip never left");
        }

        [UnityTest]
        public IEnumerator TipFromBehind_DoesNotPress([Values(InputMode.Hands, InputMode.Controllers)] InputMode mode)
        {
            SessionContext.SetActiveMode(mode);
            yield return MoveTip(0f, 0f, 0.06f);
            yield return MoveTip(0f, 0f, Pushed);
            yield return MoveTip(0f, 0f, 0.005f);
            yield return MoveTip(0f, 0f, InFront);
            Assert.AreEqual(0, _presses);
        }

        [UnityTest]
        public IEnumerator NotInteractable_IgnoresTipAndPress()
        {
            SessionContext.SetActiveMode(InputMode.Hands);
            _button.Interactable = false;
            yield return Poke();
            _button.Press();
            Assert.AreEqual(0, _presses);

            _button.Interactable = true;
            yield return null;
            Assert.AreEqual(0, _presses, "a tip that is already inside must not press");
            yield return Poke();
            Assert.AreEqual(1, _presses);
        }

        [UnityTest]
        public IEnumerator PressAgain_NeedsTheTipToLeaveAndTime()
        {
            SessionContext.SetActiveMode(InputMode.Hands);
            yield return Poke();
            yield return Poke();
            Assert.AreEqual(1, _presses, "too soon");
            yield return new WaitForSecondsRealtime(0.45f);
            Assert.AreEqual(1, _presses, "waiting inside must not press");
            yield return Poke();
            Assert.AreEqual(2, _presses);
        }

        [UnityTest]
        public IEnumerator TipOutsideTheRectangle_DoesNotPress()
        {
            SessionContext.SetActiveMode(InputMode.Hands);
            yield return MoveTip(0.065f, 0f, InFront);
            yield return MoveTip(0.065f, 0f, Pushed);
            yield return MoveTip(0f, 0f, Pushed);
            Assert.AreEqual(0, _presses, "came in past the side");
            yield return MoveTip(0f, 0.045f, InFront);
            yield return MoveTip(0f, 0.045f, Pushed);
            Assert.AreEqual(0, _presses, "came in above");
        }

        [UnityTest]
        public IEnumerator ButtonMovedOntoTheTip_DoesNotPress()
        {
            SessionContext.SetActiveMode(InputMode.Hands);
            yield return MoveTip(0f, 0f, InFront);
            _button.transform.position -= _button.transform.forward * 0.05f;
            yield return null;
            yield return null;
            Assert.AreEqual(0, _presses);
        }

        [UnityTest]
        public IEnumerator Hover_WithinFiveCentimetres()
        {
            SessionContext.SetActiveMode(InputMode.Hands);
            yield return MoveTip(0f, 0f, -0.06f);
            Assert.IsFalse(_button.IsHovered);
            yield return MoveTip(0f, 0f, -0.04f);
            Assert.IsTrue(_button.IsHovered);
            _button.Interactable = false;
            yield return null;
            Assert.IsFalse(_button.IsHovered);
        }

        [UnityTest]
        public IEnumerator Fader_FadesOutAndIn()
        {
            var fader = NewObject("Fader").AddComponent<ScreenFader>();
            yield return fader.FadeOut(0.05f);
            Assert.AreEqual(1f, fader.Alpha);
            yield return fader.FadeIn(0.05f);
            Assert.AreEqual(0f, fader.Alpha);
        }

        // ---------------------------------------------------------------- helpers

        private GameObject NewObject(string name)
        {
            var go = new GameObject(name);
            _objects.Add(go);
            return go;
        }

        private IEnumerator Poke()
        {
            yield return MoveTip(0f, 0f, InFront);
            yield return MoveTip(0f, 0f, Pushed);
        }

        /// <summary>Puts the tip at a point measured from the middle of the button's face; z grows into the button.</summary>
        private IEnumerator MoveTip(float x, float y, float z)
        {
            Vector3 tip = _button.transform.TransformPoint(new Vector3(x, y, z));
            _hand.Tip = tip;
            Quaternion rotation = Quaternion.Euler(-35f, 100f, 15f);
            _controller.Pose = new Pose(tip - rotation * ControllerTipOffset, rotation);
            yield return null;
            // The test resumes before Update in some frames, so give the button one full frame.
            yield return null;
        }
    }
}
