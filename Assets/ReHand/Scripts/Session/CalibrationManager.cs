using System;
using System.Collections;
using ReHand.Core;
using ReHand.UI;
using UnityEngine;

namespace ReHand.Session
{
    /// <summary>
    /// Measures the participant's height and reach: <c>yield return calibration.Run();</c>
    /// The result goes to SessionContext.Calibration once the participant accepts it.
    /// </summary>
    public class CalibrationManager : MonoBehaviour
    {
        [Tooltip("Where the head and the arm are read from. Found in the scene when empty.")]
        [SerializeField] private TrackedEffectors _effectors;
        [Tooltip("The panel with the instructions and the question.")]
        [SerializeField] private VrPanel _panel;
        [Tooltip("Shows the pose while measuring: a see-through arm, 1 m long, starting at the shoulder and pointing along +Z.")]
        [SerializeField] private Transform _ghostArm;

        [Header("Measuring")]
        [Tooltip("How long the arm must be held still, in seconds.")]
        [SerializeField, Min(0.1f)] private float _holdSeconds = 3f;
        [Tooltip("The hold counts only while the hand is further from the head than this, in metres.")]
        [SerializeField, Min(0f)] private float _minReach = 0.35f;
        [Tooltip("How far the hand may move during the hold, in metres.")]
        [SerializeField, Min(0.001f)] private float _stillRadius = 0.03f;
        [Tooltip("After this many seconds without success, start again and put the ghost arm back in front of the participant.")]
        [SerializeField, Min(1f)] private float _helpAfterSeconds = 20f;

        [Header("Placement")]
        [Tooltip("Distance of the instructions, in metres. Further than an arm, so the hand doesn't go through them.")]
        [SerializeField, Min(0.1f)] private float _instructionDistance = 1.2f;
        [Tooltip("The instructions are this many times bigger than a normal panel, because they are further away.")]
        [SerializeField, Min(0.1f)] private float _instructionScale = 2f;
        [Tooltip("Distance of the question with its buttons, as a part of the measured reach. Below 1, so it can be pressed without leaning.")]
        [SerializeField, Range(0.5f, 0.95f)] private float _questionReachFraction = 0.8f;
        [Tooltip("The question is never closer than this, in metres.")]
        [SerializeField, Min(0.1f)] private float _minQuestionDistance = 0.3f;
        [Tooltip("The question is never further than this, in metres.")]
        [SerializeField, Min(0.1f)] private float _questionDistance = 0.5f;
        [Tooltip("From the middle of the body to the shoulder, in metres. Used to place the ghost arm.")]
        [SerializeField, Min(0f)] private float _shoulderOffset = 0.18f;

        private const float ProgressStep = 0.1f;

        public bool IsRunning { get; private set; }

        /// <summary>Connects the parts. Used by the prefab builder.</summary>
        public void SetParts(VrPanel panel, Transform ghostArm)
        {
            _panel = panel;
            _ghostArm = ghostArm;
        }

        protected virtual void Awake()
        {
            if (_effectors == null) _effectors = FindAnyObjectByType<TrackedEffectors>();
            if (_ghostArm != null) _ghostArm.gameObject.SetActive(false);
        }

        /// <summary>Asks the participant to stretch the arm until they accept the result. Run it as a coroutine.</summary>
        public IEnumerator Run()
        {
            IsRunning = true;
            bool accepted = false;
            while (!accepted)
            {
                var hold = new ReachHold(_holdSeconds, _minReach, _stillRadius);
                yield return Measure(hold);
                CalibrationResult result = hold.Result;

                bool answered = false;
                _panel.Distance = Mathf.Clamp(result.armReach * _questionReachFraction, _minQuestionDistance, _questionDistance);
                _panel.transform.localScale = Vector3.one;
                _panel.Show(Texts.CalibrationCheckTitle, Texts.CalibrationReach(result.armReach),
                    (Texts.Continue, () => { accepted = true; answered = true; }),
                    (Texts.TryAgain, () => answered = true));
                while (!answered) yield return null;
                _panel.Hide();

                if (accepted)
                {
                    SessionContext.SetCalibration(result);
                    DataLogger.Instance?.LogEvent("calibration_done", details: FormattableString.Invariant(
                        $"head_height={result.headHeight:F3} arm_reach={result.armReach:F3} shoulder_height={result.shoulderHeight:F3} mode={SessionContext.ActiveMode}"));
                }
                else
                {
                    LogRetry("participant");
                }
            }
            IsRunning = false;
        }

        /// <summary>Cleans up after Run was stopped halfway. The calibration stays as it was.</summary>
        public void Cancel()
        {
            _panel.Hide();
            if (_ghostArm != null) _ghostArm.gameObject.SetActive(false);
            IsRunning = false;
            DataLogger.Instance?.LogEvent("calibration_skipped");
        }

        private IEnumerator Measure(ReachHold hold)
        {
            // For both arms, measure the dominant one.
            bool isLeft = SessionContext.TrainedArm == TrainedArm.Both
                ? SessionContext.Config.dominantHand == DominantHand.Left
                : SessionContext.TrainedArm == TrainedArm.Left;

            _panel.Distance = _instructionDistance;
            _panel.transform.localScale = Vector3.one * _instructionScale;
            int shownStep = 0;
            _panel.Show(Texts.CalibrationTitle, Texts.CalibrationInstruction(0));

            float waited = 0f;
            while (!hold.IsDone)
            {
                yield return null;
                // Also tries again if the participant was looking straight up or down.
                if (_ghostArm != null && !_ghostArm.gameObject.activeSelf) ShowGhostArm(isLeft);

                EffectorSample effector = _effectors.GetEffector(isLeft, SessionContext.ActiveMode);
                if (effector.Valid) hold.Add(_effectors.GetHeadTrackingPose().position, effector.TrackingPosition, Time.unscaledDeltaTime);
                else hold.Restart();

                int step = Mathf.FloorToInt(hold.Progress / ProgressStep);
                if (step != shownStep)
                {
                    shownStep = step;
                    _panel.SetBody(Texts.CalibrationInstruction(Mathf.RoundToInt(step * ProgressStep * 100f)));
                }

                waited += Time.unscaledDeltaTime;
                if (waited < _helpAfterSeconds || hold.IsDone) continue;
                waited = 0f;
                hold.Restart();
                LogRetry("timeout");
                ShowGhostArm(isLeft);
            }
            if (_ghostArm != null) _ghostArm.gameObject.SetActive(false);
        }

        private void ShowGhostArm(bool isLeft)
        {
            Transform head = _effectors.Head;
            if (_ghostArm == null || head == null) return;
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.01f) return;

            Quaternion facing = Quaternion.LookRotation(forward, Vector3.up);
            Vector3 shoulder = new Vector3(isLeft ? -_shoulderOffset : _shoulderOffset, -ReachHold.EyesToShoulder, 0f);
            _ghostArm.SetPositionAndRotation(head.position + facing * shoulder, facing);
            _ghostArm.localScale = Vector3.one * CalibrationResult.Default.armReach;
            _ghostArm.gameObject.SetActive(true);
        }

        private static void LogRetry(string reason) =>
            DataLogger.Instance?.LogEvent("calibration_retry", details: $"reason={reason} mode={SessionContext.ActiveMode}");

        // For testing in Play mode: right-click the component's title in the Inspector.
        [ContextMenu("Run calibration")]
        private void RunFromMenu()
        {
            if (Application.isPlaying && !IsRunning) StartCoroutine(Run());
        }
    }
}
