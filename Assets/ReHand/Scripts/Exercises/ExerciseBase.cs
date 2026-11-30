using System;
using ReHand.Core;
using UnityEngine;

namespace ReHand.Exercises
{
    /// <summary>
    /// Shared logic for every exercise: a fixed number of repetitions, a time limit per
    /// repetition, a short pause between repetitions, and one CSV row per repetition
    /// (DataLogger.LogRepetition).
    ///
    /// A subclass only decides what a repetition looks like: it gets OnRepetitionStarted /
    /// OnRepetitionEnded and calls CompleteRepetition(true/false, ...) when the user succeeds.
    /// A repetition that is still running after the time limit ends as a miss (success = 0).
    /// </summary>
    public abstract class ExerciseBase : MonoBehaviour
    {
        public enum ExerciseState
        {
            Idle,
            RepetitionRunning,
            BetweenRepetitions,
            Finished,
        }

        [Header("Exercise")]
        [Tooltip("Exercise name written to the logs (SessionContext.Exercise).")]
        [SerializeField] private string _exerciseId = "exercise";

        [Tooltip("Object or target name written in the 'item' column, e.g. 'glass_water'.")]
        [SerializeField] private string _itemId = "item";

        [SerializeField, Min(1)] private int _repetitions = 10;

        [Tooltip("A repetition not finished within this many seconds counts as a miss.")]
        [SerializeField, Min(0.1f)] private float _repetitionTimeoutSeconds = 30f;

        [Tooltip("Pause between the end of one repetition and the start of the next.")]
        [SerializeField, Min(0f)] private float _pauseBetweenRepetitionsSeconds = 1.5f;

        [Tooltip("Start as soon as Play starts. Turn off once SessionManager starts exercises.")]
        [SerializeField] private bool _startOnPlay = true;

        [Tooltip("Optional; used to flag repetitions where hand tracking was lost. Found automatically.")]
        [SerializeField] private InputModeManager _inputModeManager;

        public string ExerciseId => _exerciseId;
        public string ItemId => _itemId;
        public ExerciseState State { get; private set; } = ExerciseState.Idle;
        public bool IsRepetitionRunning => State == ExerciseState.RepetitionRunning;

        /// <summary>1-based index of the current (or last) repetition; 0 before the first one.</summary>
        public int RepetitionIndex { get; private set; }
        public int SuccessCount { get; private set; }
        public int MissCount { get; private set; }

        /// <summary>Seconds left in the current repetition (0 when none is running).</summary>
        public float TimeLeft => IsRepetitionRunning ? Mathf.Max(0f, _repDeadline - Time.time) : 0f;

        public int Repetitions { get => _repetitions; set => _repetitions = Mathf.Max(1, value); }
        public float RepetitionTimeoutSeconds { get => _repetitionTimeoutSeconds; set => _repetitionTimeoutSeconds = Mathf.Max(0.1f, value); }
        public float PauseBetweenRepetitionsSeconds { get => _pauseBetweenRepetitionsSeconds; set => _pauseBetweenRepetitionsSeconds = Mathf.Max(0f, value); }
        public bool StartOnPlay { get => _startOnPlay; set => _startOnPlay = value; }

        public event Action<int> RepetitionStarted;
        public event Action<RepetitionRecord> RepetitionEnded;
        public event Action ExerciseFinished;

        /// <summary>DataLogger.SessionTime when the current repetition started.</summary>
        protected double RepetitionStartSessionTime => _repStartSessionTime;

        private float _repDeadline;
        private float _nextRepTime;
        private double _repStartSessionTime;
        private int _trackingIssuesAtStart;

        protected virtual void Awake()
        {
            if (_inputModeManager == null) _inputModeManager = FindAnyObjectByType<InputModeManager>();
        }

        protected virtual void Start()
        {
            if (_startOnPlay && State == ExerciseState.Idle) StartExercise();
        }

        protected virtual void Update()
        {
            switch (State)
            {
                case ExerciseState.RepetitionRunning:
                    if (Time.time >= _repDeadline) CompleteRepetition(false, "timeout");
                    break;
                case ExerciseState.BetweenRepetitions:
                    if (Time.time >= _nextRepTime) BeginRepetition();
                    break;
            }
        }

        protected virtual void OnDisable()
        {
            if (State == ExerciseState.RepetitionRunning || State == ExerciseState.BetweenRepetitions) StopExercise();
        }

        /// <summary>Starts (or restarts) the exercise from repetition 1.</summary>
        public void StartExercise()
        {
            RepetitionIndex = 0;
            SuccessCount = 0;
            MissCount = 0;
            SessionContext.SetExercise(_exerciseId);
            DataLogger.Instance?.LogEvent("exercise_start", _itemId, $"repetitions={_repetitions} timeout_s={_repetitionTimeoutSeconds}");
            OnExerciseStarted();
            BeginRepetition();
        }

        /// <summary>Stops without finishing the remaining repetitions (the running one is not logged).</summary>
        public void StopExercise()
        {
            if (State == ExerciseState.Idle || State == ExerciseState.Finished) return;
            bool wasRunning = IsRepetitionRunning;
            State = ExerciseState.Idle;
            if (wasRunning) OnRepetitionEnded(false);
            DataLogger.Instance?.LogEvent("exercise_stopped", _itemId, $"rep={RepetitionIndex}");
            SessionContext.SetExercise("");
        }

        /// <summary>Ends the current repetition and writes its CSV row. Subclasses call it on success.</summary>
        protected void CompleteRepetition(bool success, string details = null)
        {
            if (!IsRepetitionRunning) return;

            var logger = DataLogger.Instance;
            int trackingIssues = _inputModeManager != null ? _inputModeManager.TrackingIssueCounter : 0;
            var record = new RepetitionRecord
            {
                Item = _itemId,
                RepIndex = RepetitionIndex,
                TargetPosition = TargetPosition,
                StartTime = _repStartSessionTime,
                EndTime = logger != null ? logger.SessionTime : 0d,
                Success = success,
                FinalDistance = DistanceToTarget(),
                TrackingIssue = trackingIssues != _trackingIssuesAtStart,
                Details = CombineDetails(details, RepetitionDetails()),
            };

            if (success) SuccessCount++;
            else MissCount++;

            logger?.LogRepetition(record);
            State = ExerciseState.BetweenRepetitions;
            OnRepetitionEnded(success);
            RepetitionEnded?.Invoke(record);

            if (RepetitionIndex >= _repetitions)
            {
                State = ExerciseState.Finished;
                logger?.LogEvent("exercise_end", _itemId, $"success={SuccessCount} miss={MissCount}");
                SessionContext.SetExercise("");
                OnExerciseFinished();
                ExerciseFinished?.Invoke();
            }
            else
            {
                _nextRepTime = Time.time + _pauseBetweenRepetitionsSeconds;
            }
        }

        private void BeginRepetition()
        {
            RepetitionIndex++;
            State = ExerciseState.RepetitionRunning;
            _repDeadline = Time.time + _repetitionTimeoutSeconds;
            _repStartSessionTime = DataLogger.Instance != null ? DataLogger.Instance.SessionTime : 0d;
            _trackingIssuesAtStart = _inputModeManager != null ? _inputModeManager.TrackingIssueCounter : 0;
            DataLogger.Instance?.LogEvent("rep_start", _itemId, $"rep={RepetitionIndex}");
            OnRepetitionStarted();
            RepetitionStarted?.Invoke(RepetitionIndex);
        }

        private static string CombineDetails(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b;
            if (string.IsNullOrEmpty(b)) return a;
            return a + ";" + b;
        }

        /// <summary>World position the object has to reach (logged as target_x/y/z).</summary>
        protected abstract Vector3 TargetPosition { get; }

        /// <summary>Distance (m) between the object/effector and the target, written as final_distance_m.</summary>
        protected abstract float DistanceToTarget();

        /// <summary>Extra key=value pairs for the 'details' column (separated by ';').</summary>
        protected virtual string RepetitionDetails() => null;

        protected virtual void OnExerciseStarted() { }
        protected abstract void OnRepetitionStarted();
        /// <summary>Called after the CSV row is written (success, miss/timeout) or when the exercise is stopped.</summary>
        protected abstract void OnRepetitionEnded(bool success);
        protected virtual void OnExerciseFinished() { }
    }
}
