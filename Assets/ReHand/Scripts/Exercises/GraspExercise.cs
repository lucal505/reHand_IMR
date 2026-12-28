using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ReHand.Core;
using ReHand.UI;
using UnityEngine;
using UnityEngine.Events;

namespace ReHand.Exercises
{
    /// <summary>
    /// Grasp task: a list of scenarios that each need another grip, such as drinking from a glass or turning a tap.
    /// Every scenario is repeated a few times in a row. The scenarios of one room come together, so the participant
    /// is moved to the other room only once; at the end they are back at the station of this exercise.
    ///
    /// - Goal reached: success.
    /// - Object released somewhere else: soft feedback, it glides back and the repetition continues (the drop is
    ///   counted), so a weak grip is not punished.
    /// - Not finished before the timeout: missed.
    /// Accuracy = distance between the object and the middle of its goal at the final release.
    /// </summary>
    public class GraspExercise : ExerciseBase
    {
        // Which shuffle it is. Different from the ones of the sort exercise.
        private const int RoomShuffle = 11, ScenarioShuffle = 12;

        [Header("Scenarios")]
        [Tooltip("What is done, in this order when the step order is Fixed. Keep the scenarios of one room together.")]
        [SerializeField] private GraspScenario[] _scenarios = Array.Empty<GraspScenario>();
        [Tooltip("How often each scenario is repeated. Sets the number of repetitions of the exercise.")]
        [SerializeField, Min(1)] private int _repetitionsPerScenario = 3;
        [Tooltip("Shows what to do above the object. Optional.")]
        [SerializeField] private FloatingLabel _label;

        [Header("Moving between the rooms")]
        [Tooltip("Moves the participant onto a seat. Found in the scene when empty.")]
        [SerializeField] private SeatAligner _seatAligner;
        [Tooltip("Hides the moves. Found in the scene when empty.")]
        [SerializeField] private ScreenFader _fader;

        [Header("Events")]
        [Tooltip("Raised when the sip is done.")]
        public UnityEvent OnDrink = new UnityEvent();

        public IReadOnlyList<GraspScenario> Scenarios => _scenarios;
        /// <summary>The scenario of the current repetition, or the last one.</summary>
        public GraspScenario Current { get; private set; }
        /// <summary>The scenario of every repetition, as positions in <see cref="Scenarios"/>. Filled when it starts.</summary>
        public IReadOnlyList<int> Sequence => _sequence;
        public int RepetitionsPerScenario { get => _repetitionsPerScenario; set => _repetitionsPerScenario = Mathf.Max(1, value); }

        private List<int> _sequence = new List<int>();
        private SeatAnchor _homeSeat;
        private int _onlyScenario = -1;
        private int _onlyRepetitions;
        private int _moveId;
        private bool _isMoving;
        private int _grabCount;
        private int _dropCount;

        protected override string CurrentItem => Current != null ? Current.Id : base.CurrentItem;
        protected override Vector3 CurrentTarget => Current != null ? Current.TargetPosition : Vector3.zero;

        /// <summary>Sets the scenarios from code. Call it while this GameObject is inactive.</summary>
        public void SetScenarios(GraspScenario[] scenarios, FloatingLabel label)
        {
            _scenarios = scenarios;
            _label = label;
        }

        protected override void Awake()
        {
            base.Awake();
            if (_seatAligner == null) _seatAligner = FindAnyObjectByType<SeatAligner>();
            if (_fader == null) _fader = FindAnyObjectByType<ScreenFader>();
            var station = GetComponentInParent<Station>(true);
            if (station != null) _homeSeat = station.Seat;
            if (_scenarios.Length == 0 || _scenarios.Any(s => s == null))
                Debug.LogError("[ReHand] GraspExercise: a scenario is missing. Run 'ReHand/Build Grasp Station'.", this);
            foreach (GraspScenario scenario in _scenarios) scenario.Show(false);
            if (_label != null) _label.Hide();
        }

        protected virtual void OnEnable()
        {
            foreach (GraspScenario scenario in _scenarios)
            {
                scenario.Grabbed += HandleGrabbed;
                scenario.Released += HandleReleased;
                scenario.StepDone += HandleStep;
            }
        }

        protected virtual void OnDisable()
        {
            foreach (GraspScenario scenario in _scenarios)
            {
                if (scenario == null) continue;
                scenario.Grabbed -= HandleGrabbed;
                scenario.Released -= HandleReleased;
                scenario.StepDone -= HandleStep;
            }
        }

        // ---------------------------------------------------------------- order

        /// <summary>Runs only one scenario, for testing.</summary>
        public void StartScenario(string id, int repetitions)
        {
            int index = Array.FindIndex(_scenarios, s => s.Id == id);
            if (index < 0)
            {
                Debug.LogError($"[ReHand] GraspExercise: there is no scenario '{id}'.", this);
                return;
            }
            _onlyScenario = index;
            _onlyRepetitions = Mathf.Max(1, repetitions);
            try { StartExercise(); }
            finally { _onlyScenario = -1; }
        }

        /// <summary>The scenario of every repetition. The scenarios of one room always follow each other.</summary>
        /// <param name="rooms">The room of each scenario.</param>
        /// <param name="seed">Shuffles the rooms and the scenarios in them. Null keeps the given order.</param>
        public static List<int> BuildSequence(IReadOnlyList<string> rooms, int repetitionsPerScenario, int? seed)
        {
            List<int[]> byRoom = Enumerable.Range(0, rooms.Count).GroupBy(i => rooms[i]).Select(g => g.ToArray()).ToList();
            if (seed.HasValue)
            {
                byRoom = SortRounds.Order(seed.Value, 0, RoomShuffle, byRoom.Count).Select(i => byRoom[i]).ToList();
                for (int r = 0; r < byRoom.Count; r++)
                {
                    int[] room = byRoom[r];
                    byRoom[r] = SortRounds.Order(seed.Value, 0, ScenarioShuffle + r, room.Length).Select(i => room[i]).ToArray();
                }
            }
            return byRoom.SelectMany(room => room).SelectMany(i => Enumerable.Repeat(i, repetitionsPerScenario)).ToList();
        }

        protected override void OnExercisePlan()
        {
            SessionConfig config = SessionContext.Config;
            _sequence = _onlyScenario >= 0
                ? Enumerable.Repeat(_onlyScenario, _onlyRepetitions).ToList()
                : BuildSequence(_scenarios.Select(s => s.Seat != null ? s.Seat.StationId : "").ToList(), _repetitionsPerScenario,
                    config.stepOrder == StepOrder.Shuffled ? config.Seed : (int?)null);
            Repetitions = _sequence.Count;
        }

        // ---------------------------------------------------------------- moving

        /// <summary>Changes to the scenario of the repetition, and to its room while the view is dark.</summary>
        protected override IEnumerator PrepareRepetition(int repIndex)
        {
            GraspScenario next = _scenarios[_sequence[repIndex]];
            _moveId++;
            if (_isMoving || NeedsMove(next.Seat)) return MoveTo(next);
            if (repIndex == 0 || next != Current) SwitchTo(next);
            return null;
        }

        private bool NeedsMove(SeatAnchor seat)
        {
            if (seat == null || _seatAligner == null) return false;
            // Before the first alignment the participant is on the way to the station of this exercise.
            SeatAnchor from = _seatAligner.CurrentSeat != null ? _seatAligner.CurrentSeat : _homeSeat;
            return seat != from;
        }

        private IEnumerator MoveTo(GraspScenario next)
        {
            _isMoving = true;
            if (_fader != null) yield return _fader.FadeOut();
            SwitchTo(next);
            if (_seatAligner != null && next.Seat != null) _seatAligner.AlignTo(next.Seat);
            // The rig and the hands follow on the next frames.
            yield return null;
            yield return null;
            if (_fader != null) yield return _fader.FadeIn();
            _isMoving = false;
        }

        private void SwitchTo(GraspScenario next)
        {
            if (Current != null && Current != next) Current.Show(false);
            Current = next;
            next.Show(true);
            next.Arrange(SessionContext.Config.difficulty);
            // No grabbing between repetitions: only while one is active.
            next.Object.SetGrabbable(false);
            if (_label != null) _label.Show(next.Object.transform, next.Instruction, () => next.Object.IsHeld);
        }

        private IEnumerator ReturnHome()
        {
            int move = ++_moveId;
            _isMoving = true;
            yield return _fader.FadeOut();
            // Started again meanwhile, or on the way to another station: that move also clears the view.
            if (move != _moveId) yield break;
            _isMoving = false;
            if (!IsAway() && (_seatAligner == null || _seatAligner.CurrentSeat != _homeSeat)) yield break;
            _isMoving = true;
            if (_seatAligner != null) _seatAligner.AlignTo(_homeSeat);
            yield return null;
            yield return null;
            if (move != _moveId) yield break;
            yield return _fader.FadeIn();
            if (move == _moveId) _isMoving = false;
        }

        /// <summary>True on a seat of a scenario that isn't at the station of this exercise.</summary>
        private bool IsAway() => _homeSeat != null && _seatAligner != null && _seatAligner.CurrentSeat != _homeSeat
            && _scenarios.Any(s => s.Seat != null && s.Seat == _seatAligner.CurrentSeat);

        // ---------------------------------------------------------------- repetition

        protected override void OnRepetitionBegin(int repIndex)
        {
            _grabCount = 0;
            _dropCount = 0;
            bool isFirst = repIndex == 0 || _sequence[repIndex] != _sequence[repIndex - 1];
            Current.Begin(isFirst);
            Current.Object.SetGrabbable(true);
        }

        protected override void OnRepetitionUpdate()
        {
            if (!Current.Tick(Time.deltaTime)) return;
            Feedback?.PlaySuccess(Current.TargetPosition);
            CompleteRepetition(true, CurrentItem, CurrentTarget, float.NaN, Details());
        }

        private void HandleStep(GraspScenario scenario, string step)
        {
            if (scenario != Current || !IsRepetitionActive) return;
            LogRepEvent(step, details: FormattableString.Invariant($"t={RepetitionElapsed:F2}"));
            if (step != GraspScenario.DrinkStep) return;
            Feedback?.PlayDrink(scenario.Object.UsePoint);
            OnDrink.Invoke();
        }

        private void HandleGrabbed(GraspScenario scenario)
        {
            if (scenario != Current || !IsRepetitionActive) return;
            _grabCount++;
            LogRepEvent("grab", details: FormattableString.Invariant($"n={_grabCount} t={RepetitionElapsed:F2}"));
            Feedback?.PlayGrab(scenario.Object.transform.position);
        }

        private void HandleReleased(GraspScenario scenario)
        {
            if (scenario != Current || !IsRepetitionActive) return;
            if (IsPaused)
            {
                // Pausing takes the object out of the hand: put it back, but it isn't a drop.
                scenario.PutBack();
                return;
            }

            float distance = scenario.GoalDistance;
            GraspScenario.ReleaseResult result = scenario.Release();
            LogRepEvent("release", details: FormattableString.Invariant(
                $"dist={distance:F3} result={result.ToString().ToLowerInvariant()} t={RepetitionElapsed:F2}"));

            if (result == GraspScenario.ReleaseResult.Done)
            {
                Feedback?.PlaySuccess(scenario.TargetPosition + Vector3.up * 0.1f);
                CompleteRepetition(true, CurrentItem, CurrentTarget, distance, Details());
            }
            else if (result == GraspScenario.ReleaseResult.Dropped)
            {
                _dropCount++;
                Feedback?.PlayMiss(scenario.Object.transform.position);
            }
        }

        private string Details(bool timeout = false) =>
            $"grip={Current.Grip}{(timeout ? " timeout" : "")}{Current.Details} grabs={_grabCount}{(Current.CanDrop ? $" drops={_dropCount}" : "")}";

        protected override void OnRepetitionTimeout()
        {
            Feedback?.PlayMiss(Current.Object.transform.position);
            CompleteRepetition(false, CurrentItem, CurrentTarget, Current.GoalDistance, Details(timeout: true));
        }

        protected override void OnRepetitionEnd(bool success)
        {
            Current.Object.SetGrabbable(false); // also drops it if still held (timeout / stop)
            Current.End(success);
        }

        protected override void OnPauseChanged(bool paused)
        {
            if (IsRepetitionActive) Current.Object.SetGrabbable(!paused);
        }

        protected override void OnExerciseEnd()
        {
            if (_label != null) _label.Hide();
            if (Current != null)
            {
                // Free to play with once the exercise is over (nothing is logged), unless it is in another room.
                if (Current.Seat == null || Current.Seat == _homeSeat) Current.Object.SetGrabbable(true);
                else Current.Show(false);
            }
            if (!IsAway() && !_isMoving) return;
            // Runs on the fader: this object may be switched off right after, and the view must not stay dark.
            if (_fader != null && _fader.isActiveAndEnabled) _fader.StartCoroutine(ReturnHome());
            else if (IsAway()) _seatAligner.AlignTo(_homeSeat);
        }
    }
}
