using System;
using System.Collections;
using System.Collections.Generic;
using ReHand.Core;
using ReHand.UI;
using UnityEngine;

namespace ReHand.Exercises
{
    /// <summary>
    /// Reach task: stretch the arm and touch the object of the house that lights up. There is no grabbing.
    /// It starts at the hallway station. Before every repetition the view fades and the participant is seated in front
    /// of the next object, at a distance scaled to their reach; at the end they are back in the hallway.
    ///
    /// - Touched with the fingertip or controller tip of a trained arm: success, and the object reacts.
    /// - Not touched before the timeout: missed.
    /// Accuracy = the smallest distance between a tip and the part to touch during the repetition.
    /// </summary>
    [RequireComponent(typeof(TargetSpawner))]
    public class ReachExercise : ExerciseBase
    {
        [Header("Reach")]
        [Tooltip("Where the participant sits before and after. Uses the seat of the station this is part of when empty.")]
        [SerializeField] private SeatAnchor _homeSeat;
        [Tooltip("The seat that is moved in front of the objects.")]
        [SerializeField] private SeatAnchor _reachSeat;
        [Tooltip("The objects to touch. Uses all in the scene when empty.")]
        [SerializeField] private ReachTarget[] _targets = Array.Empty<ReachTarget>();
        [Tooltip("Moves the participant onto a seat. Found in the scene when empty.")]
        [SerializeField] private SeatAligner _seatAligner;
        [Tooltip("Hides the moves. Found in the scene when empty.")]
        [SerializeField] private ScreenFader _fader;

        /// <summary>The reaches of this exercise, in order. Filled when it starts.</summary>
        public IReadOnlyList<ReachPlacement> Placements => _placements;
        public IReadOnlyList<ReachTarget> Targets => _targets;
        /// <summary>The object of the current repetition.</summary>
        public ReachTarget CurrentReachTarget { get; private set; }
        /// <summary>Where the participant sits during the repetitions.</summary>
        public SeatAnchor ReachSeat => _reachSeat;

        private List<ReachPlacement> _placements = new List<ReachPlacement>();
        private ReachPlacement _placement;
        private TargetSpawner _spawner;
        private float _closest;
        private int _moveId;

        protected override string CurrentItem => CurrentReachTarget != null ? CurrentReachTarget.ItemId : base.CurrentItem;
        protected override Vector3 CurrentTarget => CurrentReachTarget != null ? CurrentReachTarget.TouchPose.position : Vector3.zero;

        /// <summary>Sets the scene objects from code. Call it while this GameObject is inactive.</summary>
        public void SetSceneObjects(SeatAnchor homeSeat, SeatAnchor reachSeat, ReachTarget[] targets)
        {
            _homeSeat = homeSeat;
            _reachSeat = reachSeat;
            _targets = targets;
        }

        protected override void Awake()
        {
            base.Awake();
            _spawner = GetComponent<TargetSpawner>();
            if (_seatAligner == null) _seatAligner = FindAnyObjectByType<SeatAligner>();
            if (_fader == null) _fader = FindAnyObjectByType<ScreenFader>();
            if (_homeSeat == null)
            {
                var station = GetComponentInParent<Station>(true);
                if (station != null) _homeSeat = station.Seat;
            }
            if (_targets.Length == 0)
            {
                _targets = FindObjectsByType<ReachTarget>(FindObjectsInactive.Exclude);
                // The scene gives them in any order, but the same seed must mean the same objects.
                Array.Sort(_targets, (a, b) => string.CompareOrdinal(a.ItemId, b.ItemId));
            }
            if (_homeSeat == null || _reachSeat == null || _targets.Length == 0)
                Debug.LogError("[ReHand] ReachExercise: it needs a reach seat, objects to touch in the scene, and a Station above it.", this);
            // The moves within the exercise still belong to this station.
            else _reachSeat.StationId = _homeSeat.StationId;
        }

        protected virtual void OnEnable()
        {
            foreach (ReachTarget target in _targets) target.Touched += HandleTouched;
        }

        protected virtual void OnDisable()
        {
            foreach (ReachTarget target in _targets) if (target != null) target.Touched -= HandleTouched;
        }

        protected override void OnExerciseStart()
        {
            SessionConfig config = SessionContext.Config;
            _placements = _spawner.BuildList(config.Seed, config.difficulty, _targets.Length);
        }

        /// <summary>Seats the participant in front of the next object while the view is dark.</summary>
        protected override IEnumerator PrepareRepetition(int repIndex)
        {
            _moveId++;
            if (_fader != null) yield return _fader.FadeOut();

            _placement = _placements[repIndex % _placements.Count];
            CurrentReachTarget = _targets[_placement.TargetIndex];
            Pose seat = TargetSpawner.SeatPoseFor(CurrentReachTarget.TouchPose, _homeSeat.FloorPose.position.y, _placement);
            _reachSeat.transform.SetPositionAndRotation(seat.position, seat.rotation);
            if (_seatAligner != null) _seatAligner.AlignTo(_reachSeat);
            // The rig and the hands follow on the next frames.
            yield return null;
            yield return null;

            if (_fader != null) yield return _fader.FadeIn();
        }

        protected override void OnRepetitionBegin(int repIndex)
        {
            _closest = float.PositiveInfinity;
            CurrentReachTarget.SetActiveTarget(true);
        }

        protected override void OnRepetitionUpdate() => MeasureDistance();

        private void HandleTouched()
        {
            if (!IsRepetitionActive || IsPaused) return;
            MeasureDistance();
            Feedback?.PlaySuccess(CurrentTarget);
            CompleteRepetition(true, CurrentItem, CurrentTarget, _closest, Details());
        }

        protected override void OnRepetitionTimeout()
        {
            Feedback?.PlayMiss(CurrentTarget);
            // Without any tracked tip there is no distance to report.
            float distance = float.IsPositiveInfinity(_closest) ? float.NaN : _closest;
            CompleteRepetition(false, CurrentItem, CurrentTarget, distance, Details() + " timeout");
        }

        protected override void OnRepetitionEnd(bool success) => CurrentReachTarget.SetActiveTarget(false);

        protected override void OnPauseChanged(bool paused)
        {
            if (IsRepetitionActive) CurrentReachTarget.SetActiveTarget(!paused);
        }

        protected override void OnExerciseEnd()
        {
            // Runs on the fader: this object may be switched off right after, and the view must not stay dark.
            if (_fader != null && _fader.isActiveAndEnabled) _fader.StartCoroutine(ReturnHome());
            else if (_seatAligner != null && _seatAligner.CurrentSeat == _reachSeat) _seatAligner.AlignTo(_homeSeat);
        }

        private IEnumerator ReturnHome()
        {
            int move = ++_moveId;
            yield return _fader.FadeOut();
            // Started again meanwhile, or on the way to another station: that move also clears the view.
            if (move != _moveId) yield break;
            if (_seatAligner != null)
            {
                if (_seatAligner.CurrentSeat != _reachSeat && _seatAligner.CurrentSeat != _homeSeat) yield break;
                _seatAligner.AlignTo(_homeSeat);
                yield return null;
                yield return null;
                if (move != _moveId) yield break;
            }
            yield return _fader.FadeIn();
        }

        private void MeasureDistance() => _closest = Mathf.Min(_closest, CurrentReachTarget.NearestTipDistance());

        private string Details() => FormattableString.Invariant(
            $"distance={_placement.Distance.ToString().ToLowerInvariant()} azimuth={_placement.Azimuth:0.#} height={CurrentTarget.y - _homeSeat.FloorPose.position.y:F2}");
    }
}
