using System.Collections.Generic;
using Oculus.Interaction;
using ReHand.Core;
using UnityEngine;

namespace ReHand.Exercises
{
    /// <summary>
    /// Dining-table drinking task. One repetition:
    ///   1. pick up the glass from the coaster (hand grab, or grip button with a controller),
    ///   2. bring it to the mouth and hold it there for 1 s (sip sound, the water level drops),
    ///   3. put it back on the coaster and let go: it snaps into place and the repetition succeeds.
    ///
    /// Releasing the glass anywhere else (a drop) puts it back on the coaster, full again, and the
    /// same repetition continues. Not finishing in time is a miss (the glass is taken out of the hand).
    ///
    /// Grab and release are read from the glass's Grabbable pointer events, so it works the same with
    /// hands, controllers, the Meta XR Simulator and Play Mode tests that send pointer events.
    /// The glass root's pivot must be at the bottom centre of the glass.
    /// </summary>
    public class GlassDrinkExercise : ExerciseBase
    {
        public enum Phase
        {
            /// <summary>No repetition is running.</summary>
            Inactive,
            /// <summary>Glass on the coaster, waiting to be picked up.</summary>
            OnCoaster,
            /// <summary>Glass in hand, not drunk from yet.</summary>
            CarryToMouth,
            /// <summary>Glass held at the mouth; the 1-second sip is in progress.</summary>
            Drinking,
            /// <summary>Drunk from; now it has to go back on the coaster.</summary>
            ReturnToCoaster,
        }

        [Header("Scene references")]
        [SerializeField] private Grabbable _glass;
        [Tooltip("Top surface of the coaster: the glass bottom is placed exactly here.")]
        [SerializeField] private Transform _coaster;
        [Tooltip("Point on the glass rim that has to reach the mouth.")]
        [SerializeField] private Transform _rim;
        [Tooltip("Scaled on Y to show the water level (pivot at the bottom of the water).")]
        [SerializeField] private Transform _water;
        [Tooltip("The user's head (CenterEyeAnchor). Found automatically.")]
        [SerializeField] private Transform _head;

        [Header("Drinking")]
        [Tooltip("Mouth position relative to the head (eye centre): down and slightly forward.")]
        [SerializeField] private Vector3 _mouthOffset = new Vector3(0f, -0.08f, 0.06f);
        [Tooltip("The rim counts as 'at the mouth' within this distance (m).")]
        [SerializeField, Min(0.01f)] private float _mouthRadius = 0.12f;
        [SerializeField, Min(0f)] private float _drinkHoldSeconds = 1f;
        [Tooltip("Water level after drinking, as a fraction of a full glass.")]
        [SerializeField, Range(0f, 1f)] private float _waterLevelAfterDrink = 0.55f;

        [Header("Placing back")]
        [Tooltip("Released within this horizontal distance (m) of the coaster centre, the glass snaps onto it.")]
        [SerializeField, Min(0.01f)] private float _snapRadius = 0.10f;
        [Tooltip("...and within this height (m) above/below the coaster.")]
        [SerializeField, Min(0.01f)] private float _snapHeight = 0.12f;

        [Header("Feedback (optional)")]
        [SerializeField] private AudioSource _audio;
        [Tooltip("Use simple generated tones for any clip left empty.")]
        [SerializeField] private bool _generateMissingSounds = true;
        [SerializeField] private AudioClip _sipClip;
        [SerializeField] private AudioClip _successClip;
        [SerializeField] private AudioClip _missClip;
        [Tooltip("Coaster ring that lights up when the glass should be put back.")]
        [SerializeField] private Renderer _coasterHighlight;
        [SerializeField] private Color _highlightIdle = new Color(0.55f, 0.55f, 0.55f);
        [SerializeField] private Color _highlightReturn = new Color(0.2f, 0.9f, 0.35f);

        public Phase CurrentPhase { get; private set; } = Phase.Inactive;
        public bool IsHeld => _glass != null && _glass.SelectingPointsCount > 0;
        /// <summary>Fraction (0..1) of the 1-second sip done in the current hold at the mouth.</summary>
        public float DrinkProgress => _drinkHoldSeconds <= 0f ? (_hasDrunk ? 1f : 0f) : Mathf.Clamp01(_mouthTimer / _drinkHoldSeconds);
        public int DropsThisRepetition => _drops;

        public Grabbable Glass => _glass;
        public Transform Coaster => _coaster;
        public Vector3 MouthPosition => _head != null ? _head.TransformPoint(_mouthOffset) : Vector3.positiveInfinity;
        public float MouthRadius => _mouthRadius;

        private readonly List<MonoBehaviour> _interactables = new List<MonoBehaviour>();
        private bool _hasDrunk;
        private float _mouthTimer;
        private int _drops;
        private bool _forcingRelease;
        private bool _disableGrabPending;
        private double _grabSessionTime = -1;
        private Vector3 _waterFullScale = Vector3.one;
        private MaterialPropertyBlock _mpb;

        protected override void Awake()
        {
            base.Awake();
            if (_head == null)
            {
                var rig = FindAnyObjectByType<OVRCameraRig>();
                if (rig != null) _head = rig.centerEyeAnchor;
            }
            if (_water != null) _waterFullScale = _water.localScale;
            if (_generateMissingSounds)
            {
                if (_sipClip == null) _sipClip = FeedbackTones.Sip();
                if (_successClip == null) _successClip = FeedbackTones.Success();
                if (_missClip == null) _missClip = FeedbackTones.Miss();
            }
            if (_glass != null)
            {
                // Grab interactables (hand grab, controller grab...) on the glass: disabled between
                // repetitions, toggled to force a release on timeout.
                foreach (var mb in _glass.GetComponentsInChildren<MonoBehaviour>(true))
                    if (mb is IInteractable) _interactables.Add(mb);
            }
            else
            {
                Debug.LogError("[ReHand] GlassDrinkExercise: no Grabbable assigned.", this);
            }
            if (_coaster == null) Debug.LogError("[ReHand] GlassDrinkExercise: no coaster assigned.", this);
            if (_head == null) Debug.LogWarning("[ReHand] GlassDrinkExercise: head not found; drinking can't be detected.", this);
        }

        protected virtual void OnEnable()
        {
            if (_glass != null) _glass.WhenPointerEventRaised += HandlePointerEvent;
        }

        protected override void OnDisable()
        {
            if (_glass != null) _glass.WhenPointerEventRaised -= HandlePointerEvent;
            base.OnDisable();
        }

        protected override void Start()
        {
            PutGlassOnCoaster(refill: true);
            SetGrabbable(false);
            SetHighlight(false);
            base.Start();
        }

        protected override void Update()
        {
            // Applied here rather than inside the release event, so the SDK finishes its unselect first.
            if (_disableGrabPending)
            {
                _disableGrabPending = false;
                SetGrabbable(false);
            }

            base.Update(); // may end the repetition on timeout
            if (!IsRepetitionRunning || !IsHeld || _hasDrunk || _rim == null || _head == null) return;

            bool atMouth = Vector3.Distance(_rim.position, MouthPosition) <= _mouthRadius;
            if (!atMouth)
            {
                if (CurrentPhase == Phase.Drinking)
                {
                    // Moved away before the second was up: start the sip again next time.
                    _mouthTimer = 0f;
                    SetWaterLevel(1f);
                    CurrentPhase = Phase.CarryToMouth;
                }
                return;
            }

            if (CurrentPhase != Phase.Drinking)
            {
                CurrentPhase = Phase.Drinking;
                DataLogger.Instance?.LogEvent("glass_at_mouth", ItemId, $"rep={RepetitionIndex}");
                Play(_sipClip);
            }

            _mouthTimer += Time.deltaTime;
            SetWaterLevel(Mathf.Lerp(1f, _waterLevelAfterDrink, DrinkProgress));
            if (_mouthTimer >= _drinkHoldSeconds) FinishDrinking();
        }

        private void FinishDrinking()
        {
            _hasDrunk = true;
            CurrentPhase = Phase.ReturnToCoaster;
            SetWaterLevel(_waterLevelAfterDrink);
            SetHighlight(true);
            DataLogger.Instance?.LogEvent("drink_done", ItemId, $"rep={RepetitionIndex}");
        }

        private void HandlePointerEvent(PointerEvent evt)
        {
            if (!IsRepetitionRunning || _forcingRelease) return;

            switch (evt.Type)
            {
                case PointerEventType.Select:
                    if (_glass.SelectingPointsCount == 1) OnGrabbed();
                    break;
                case PointerEventType.Unselect:
                case PointerEventType.Cancel:
                    if (_glass.SelectingPointsCount == 0) OnReleased();
                    break;
            }
        }

        private void OnGrabbed()
        {
            if (CurrentPhase == Phase.OnCoaster) CurrentPhase = Phase.CarryToMouth;
            if (_grabSessionTime < 0 && DataLogger.Instance != null) _grabSessionTime = DataLogger.Instance.SessionTime;
            DataLogger.Instance?.LogEvent("glass_grabbed", ItemId, $"rep={RepetitionIndex} by={SessionContext.ActiveMode}");
        }

        private void OnReleased()
        {
            bool onCoaster = IsOverCoaster(out float distance);

            if (_hasDrunk && onCoaster)
            {
                // Log first, so final_distance_m is where the user let go, then snap into place.
                CompleteRepetition(true);
                PutGlassOnCoaster(refill: false);
                return;
            }

            if (onCoaster)
            {
                // Put back before drinking: not a drop, just wait for the next grab.
                PutGlassOnCoaster(refill: false);
                CurrentPhase = Phase.OnCoaster;
                DataLogger.Instance?.LogEvent("glass_put_back_early", ItemId, $"rep={RepetitionIndex}");
                return;
            }

            // Dropped away from the coaster: the glass goes back, full again, and the repetition continues.
            _drops++;
            DataLogger.Instance?.LogEvent("glass_dropped", ItemId,
                $"rep={RepetitionIndex} drunk={(_hasDrunk ? 1 : 0)} dist_m={distance.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}");
            ResetRepetitionProgress();
            PutGlassOnCoaster(refill: true);
            CurrentPhase = Phase.OnCoaster;
        }

        protected override void OnRepetitionStarted()
        {
            _drops = 0;
            _grabSessionTime = -1;
            ResetRepetitionProgress();
            PutGlassOnCoaster(refill: true);
            CurrentPhase = Phase.OnCoaster;
            _disableGrabPending = false;
            SetGrabbable(true);
        }

        protected override void OnRepetitionEnded(bool success)
        {
            CurrentPhase = Phase.Inactive;
            SetHighlight(false);
            if (IsHeld) ForceRelease();
            _disableGrabPending = true;
            if (!success) PutGlassOnCoaster(refill: true);
            Play(success ? _successClip : _missClip);
        }

        protected override Vector3 TargetPosition => _coaster != null ? _coaster.position : Vector3.zero;

        protected override float DistanceToTarget() =>
            _glass != null && _coaster != null ? Vector3.Distance(_glass.transform.position, _coaster.position) : float.NaN;

        protected override string RepetitionDetails()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string timeToGrab = _grabSessionTime >= 0
                ? (_grabSessionTime - RepetitionStartSessionTime).ToString("0.###", inv)
                : "none";
            return $"drunk={(_hasDrunk ? 1 : 0)};drops={_drops};time_to_grab_s={timeToGrab}";
        }

        /// <summary>True if the glass bottom is close enough to the coaster to snap onto it.</summary>
        public bool IsOverCoaster(out float distance)
        {
            distance = float.NaN;
            if (_glass == null || _coaster == null) return false;
            Vector3 d = _glass.transform.position - _coaster.position;
            distance = d.magnitude;
            float horizontal = new Vector2(d.x, d.z).magnitude;
            return horizontal <= _snapRadius && Mathf.Abs(d.y) <= _snapHeight;
        }

        private void ResetRepetitionProgress()
        {
            _hasDrunk = false;
            _mouthTimer = 0f;
            SetHighlight(false);
        }

        private void PutGlassOnCoaster(bool refill)
        {
            if (_glass == null || _coaster == null) return;
            Transform t = _glass.transform;
            Vector3 up = Vector3.up;
            Vector3 forward = Vector3.ProjectOnPlane(_coaster.forward, up);
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
            t.SetPositionAndRotation(_coaster.position, Quaternion.LookRotation(forward, up));

            var rb = _glass.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.position = t.position;
                rb.rotation = t.rotation;
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
            }
            if (refill) SetWaterLevel(1f);
        }

        /// <summary>Takes the glass out of the hand (disabling the interactables cancels the grab).</summary>
        private void ForceRelease()
        {
            _forcingRelease = true;
            foreach (var mb in _interactables) if (mb != null && mb.enabled) { mb.enabled = false; mb.enabled = true; }
            _forcingRelease = false;
        }

        private void SetGrabbable(bool on)
        {
            _forcingRelease = true;
            foreach (var mb in _interactables) if (mb != null) mb.enabled = on;
            _forcingRelease = false;
        }

        private void SetWaterLevel(float fraction)
        {
            if (_water == null) return;
            Vector3 s = _waterFullScale;
            s.y *= Mathf.Max(0.001f, fraction);
            _water.localScale = s;
        }

        private void SetHighlight(bool returnNow)
        {
            if (_coasterHighlight == null) return;
            _mpb ??= new MaterialPropertyBlock();
            Color c = returnNow ? _highlightReturn : _highlightIdle;
            _coasterHighlight.GetPropertyBlock(_mpb);
            _mpb.SetColor("_BaseColor", c);
            _mpb.SetColor("_Color", c);
            _mpb.SetColor("_EmissionColor", returnNow ? c * 1.5f : Color.black);
            _coasterHighlight.SetPropertyBlock(_mpb);
        }

        private void Play(AudioClip clip)
        {
            if (_audio != null && clip != null) _audio.PlayOneShot(clip);
        }

        protected virtual void OnDrawGizmosSelected()
        {
            if (_coaster != null)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawWireCube(_coaster.position, new Vector3(_snapRadius * 2f, _snapHeight * 2f, _snapRadius * 2f));
            }
            if (_head != null)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawWireSphere(MouthPosition, _mouthRadius);
            }
        }
    }
}
