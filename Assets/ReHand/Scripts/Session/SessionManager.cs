using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using ReHand.Core;
using ReHand.Exercises;
using ReHand.UI;
using UnityEngine;
using UnityEngine.Events;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

namespace ReHand.Session
{
    /// <summary>
    /// Runs a complete session: welcome, setup, calibration, one block of exercises per input mode, preference, results.
    /// Both blocks use the same list of exercises. Screens that don't exist yet are empty slots, which are left out.
    /// </summary>
    public class SessionManager : MonoBehaviour
    {
        public enum State
        {
            Idle,
            Welcome,
            Setup,
            Align,
            PartIntro,
            ModePrompt,
            Calibration,
            Tutorial,
            ExerciseIntro,
            Travel,
            Exercise,
            Rest,
            Questionnaire,
            Preference,
            Results,
            Finished,
        }

        private const string DiningTable = "dining_table";
        // Longer than SeatAligner waits for the headset.
        private const float SeatTimeout = 5f;
        private const float ReturnTimeout = 3f;

        [Tooltip("Start the session when the app starts.")]
        [SerializeField] private bool _autoStart = true;

        [Header("Optional steps (left out when empty)")]
        [Tooltip("Where the therapist enters the participant. It must call SessionContext.SetConfig. When empty, the saved config is used.")]
        [SerializeField] private SessionStep _setup;
        [Tooltip("At the start of each block.")]
        [SerializeField] private SessionStep _tutorial;
        [Tooltip("At the end of each block.")]
        [SerializeField] private SessionStep _questionnaire;
        [Tooltip("Which mode the participant prefers, after both blocks.")]
        [SerializeField] private SessionStep _preference;
        [Tooltip("The summary at the end.")]
        [SerializeField] private SessionStep _results;

        [Header("Timing")]
        [Tooltip("Break between two exercises, in seconds.")]
        [SerializeField, Min(0f)] private float _restSeconds = 30f;
        [Tooltip("How long the description of the next exercise is shown, in seconds.")]
        [SerializeField, Min(0f)] private float _descriptionSeconds = 5f;
        [Tooltip("The exercise pauses when the wrong input mode is in use for this long, in seconds. Filters short flickers.")]
        [SerializeField, Min(0f)] private float _wrongModeSeconds = 0.5f;
        [Tooltip("How long the right input mode must be in use before a block starts, in seconds.")]
        [SerializeField, Min(0f)] private float _modeHoldSeconds = 2f;

        [Header("Testing")]
        [Tooltip("One repetition of everything and short breaks.")]
        [SerializeField] private bool _quickTest;
        [Tooltip("Break between two exercises in a quick test, in seconds.")]
        [SerializeField, Min(0f)] private float _quickRestSeconds = 3f;

        [Header("Parts")]
        [Tooltip("Shows the messages of the session.")]
        [SerializeField] private VrPanel _panel;
        [Tooltip("Found in the scene when empty.")]
        [SerializeField] private CalibrationManager _calibration;
        [Tooltip("Found in the scene when empty.")]
        [SerializeField] private StationManager _stations;
        [Tooltip("Found in the scene when empty.")]
        [SerializeField] private SeatAligner _seatAligner;
        [Tooltip("Found in the scene when empty.")]
        [SerializeField] private InputModeManager _inputModes;
        [Tooltip("Found in the scene when empty.")]
        [SerializeField] private ScreenFader _fader;

        public State CurrentState { get; private set; } = State.Idle;
        public event Action<State> StateChanged;

        /// <summary>The exercises of each block, in order. Filled once the config is known.</summary>
        public IReadOnlyList<string> Sequence => _sequence;
        /// <summary>One repetition of everything and short breaks. Set it before the session starts.</summary>
        public bool QuickTest { get => _quickTest; set => _quickTest = value; }

        private List<string> _sequence = new List<string>();
        private ExerciseBase[] _exercises;
        private ExerciseBase _runningExercise;
        private int _block;
        private bool _skipRequested;
        private bool _wasSkipped;
        private bool _restExtended;
        private bool _rigMoved;

        /// <summary>Connects the panel. Used by the prefab builder.</summary>
        public void SetPanel(VrPanel panel) => _panel = panel;

        /// <summary>Fills the slots from code. Null leaves a step out.</summary>
        public void SetSteps(SessionStep setup, SessionStep tutorial, SessionStep questionnaire, SessionStep preference, SessionStep results)
        {
            _setup = setup;
            _tutorial = tutorial;
            _questionnaire = questionnaire;
            _preference = preference;
            _results = results;
        }

        /// <summary>Uses these exercises instead of the ones in the scene.</summary>
        public void SetExercises(params ExerciseBase[] exercises) => _exercises = exercises;

        protected virtual void Awake()
        {
            if (_calibration == null) _calibration = FindAnyObjectByType<CalibrationManager>();
            if (_stations == null) _stations = FindAnyObjectByType<StationManager>();
            if (_seatAligner == null) _seatAligner = FindAnyObjectByType<SeatAligner>();
            if (_inputModes == null) _inputModes = FindAnyObjectByType<InputModeManager>();
            if (_fader == null) _fader = FindAnyObjectByType<ScreenFader>();
            if (_seatAligner != null) _seatAligner.Aligned += HandleAligned;
        }

        protected virtual void OnDestroy()
        {
            if (_seatAligner != null) _seatAligner.Aligned -= HandleAligned;
        }

        protected virtual void Start()
        {
            if (_autoStart) StartSession();
        }

#if UNITY_EDITOR
        protected virtual void Update()
        {
            if (Keyboard.current != null && Keyboard.current.nKey.wasPressedThisFrame) SkipStep();
        }
#endif

        // ---------------------------------------------------------------- control

        public void StartSession()
        {
            StopSession();
            StartCoroutine(RunSession());
        }

        /// <summary>Stops the session where it is, or keeps it from starting by itself.</summary>
        public void StopSession()
        {
            _autoStart = false;
            StopAllCoroutines();
            if (_runningExercise != null) _runningExercise.StopExercise();
            _runningExercise = null;
            if (_calibration != null && _calibration.IsRunning) _calibration.Cancel();
            _panel.Hide();
            SetState(State.Idle);
        }

        /// <summary>Ends the current step, for testing. Skipping a trip goes to the station at once.</summary>
        public void SkipStep() => _skipRequested = true;

        // ---------------------------------------------------------------- session

        private IEnumerator RunSession()
        {
            // The panel appears in front of the head, so the participant must be on their seat first.
            float deadline = Time.unscaledTime + SeatTimeout;
            while (_seatAligner != null && _seatAligner.StartSeat != null && _seatAligner.CurrentSeat == null && Time.unscaledTime < deadline)
                yield return null;
            yield return SettleRig();

            // Not in the log: the file needs the participant ID, which isn't known yet.
            yield return RunStep(State.Welcome, Welcome(), _panel.Hide);
            if (_setup != null) yield return RunSlot(State.Setup, _setup);
            else SessionContext.SetConfig(SessionConfig.Load());

            SessionConfig config = SessionContext.Config;
            SessionContext.SetParticipant(config.participantId, config.trainedArm);
            if (DataLogger.Instance != null) DataLogger.Instance.StartSession();
            else Debug.LogError("[ReHand] SessionManager: there is no DataLogger, so nothing is saved.", this);
            LogConfig(config);

            _sequence = ExerciseSequence.Build(config);
            List<ExerciseBase> exercises = PrepareExercises(config);

            yield return RunStep(State.Align, Align());

            InputMode first = config.FirstMode;
            InputMode second = first == InputMode.Hands ? InputMode.Controllers : InputMode.Hands;

            _block = 1;
            yield return IntroducePart(first);
            yield return PromptMode(first);
            if (_calibration != null) yield return RunStep(State.Calibration, _calibration.Run(), _calibration.Cancel);
            yield return RunBlock(first, exercises);

            _block = 2;
            yield return IntroducePart(second);
            yield return PromptMode(second);
            yield return RunBlock(second, exercises);

            _block = 0;
            SetBlockMode(InputMode.None);
            yield return RunSlot(State.Preference, _preference);
            yield return RunSlot(State.Results, _results);

            _panel.Show(Texts.ThankYouTitle, Texts.ThankYou);
            DataLogger.Instance?.EndSession();
            SetState(State.Finished);
        }

        private IEnumerator RunBlock(InputMode mode, List<ExerciseBase> exercises)
        {
            DataLogger.Instance?.LogEvent("block_start", mode.ToString(), $"block={_block} exercises={string.Join(" ", _sequence)}");
            yield return RunSlot(State.Tutorial, _tutorial);

            for (int i = 0; i < exercises.Count; i++)
            {
                ExerciseBase exercise = exercises[i];
                string station = ExerciseSequence.StationOf(exercise.ExerciseId);
                yield return RunStep(State.ExerciseIntro, Describe(exercise.ExerciseId), _panel.Hide, exercise.ExerciseId);
                yield return RunStep(State.Travel, _stations.GoTo(station), item: station);
                // The exercise only works at its station.
                if (_wasSkipped) yield return _stations.GoTo(station, automatic: true);

                _runningExercise = exercise;
                yield return RunStep(State.Exercise, RunExercise(exercise), () =>
                {
                    exercise.StopExercise();
                    _panel.Hide();
                }, exercise.ExerciseId);
                _runningExercise = null;
                yield return WaitUntilBack();

                if (i < exercises.Count - 1) yield return Rest();
            }

            yield return RunSlot(State.Questionnaire, _questionnaire);
            DataLogger.Instance?.LogEvent("block_end", mode.ToString(), $"block={_block}");
        }

        // ---------------------------------------------------------------- steps

        private IEnumerator Welcome()
        {
            bool answered = false;
            _panel.Show(Texts.WelcomeTitle, Texts.WelcomeQuestion, (Texts.Yes, () => answered = true));
            while (!answered) yield return null;
            _panel.Hide();
        }

        private IEnumerator Align()
        {
            if (_stations != null) yield return _stations.GoTo(DiningTable, automatic: true);
            yield return SettleRig();
        }

        private IEnumerator IntroducePart(InputMode mode)
        {
            // Both modes work until the block starts, so nobody gets stuck.
            SetBlockMode(InputMode.None);
            yield return RunStep(State.PartIntro, WaitForContinue(mode), _panel.Hide, mode.ToString());
        }

        private IEnumerator WaitForContinue(InputMode mode)
        {
            bool goOn = false;
            bool hands = mode == InputMode.Hands;
            _panel.Show(Texts.PartTitle(_block, hands), Texts.PartBody(_block, hands), (Texts.Continue, () => goOn = true));
            while (!goOn) yield return null;
            _panel.Hide();
        }

        /// <summary>Shows what comes next. It goes away by itself.</summary>
        private IEnumerator Describe(string exerciseId)
        {
            (string title, string body) = DescriptionOf(exerciseId);
            _panel.Show(title, body);
            for (float left = _descriptionSeconds; left > 0f; left -= Time.unscaledDeltaTime) yield return null;
            _panel.Hide();
        }

        private static (string title, string body) DescriptionOf(string exerciseId) => exerciseId switch
        {
            "reach" => (Texts.ReachTitle, Texts.ReachDescription),
            "sort" => (Texts.SortNextTitle, Texts.SortInstruction),
            "grasp" => (Texts.GraspTitle, Texts.GraspDescription),
            _ => (exerciseId, ""),
        };

        /// <summary>Asks for the mode and makes it the mode of the block, also when the step is skipped.</summary>
        private IEnumerator PromptMode(InputMode mode)
        {
            yield return RunStep(State.ModePrompt, WaitForMode(mode), _panel.Hide, mode.ToString());
            SetBlockMode(mode);
        }

        private IEnumerator WaitForMode(InputMode mode)
        {
            _panel.Show(Texts.ModeTitle, mode == InputMode.Hands ? Texts.UseHands : Texts.UseControllers);
            float held = 0f;
            while (held < _modeHoldSeconds)
            {
                yield return null;
                // The same value as InputModeManager.ActiveMode.
                held = SessionContext.ActiveMode == mode ? held + Time.unscaledDeltaTime : 0f;
            }
            _panel.Hide();
        }

        private IEnumerator RunExercise(ExerciseBase exercise)
        {
            if (IsWrongMode) yield return WaitForBlockMode();

            bool completed = false;
            UnityAction onCompleted = () => completed = true;
            exercise.OnExerciseCompleted.AddListener(onCompleted);
            exercise.StartExercise();
            // Not running without being completed: something else stopped it.
            float wrongFor = 0f;
            while (!completed && exercise.IsRunning)
            {
                yield return null;
                wrongFor = IsWrongMode ? wrongFor + Time.unscaledDeltaTime : 0f;
                if (!IsWrongMode || wrongFor < _wrongModeSeconds || completed || !exercise.IsRunning) continue;
                wrongFor = 0f;
                exercise.Pause();
                yield return WaitForBlockMode();
                exercise.Resume();
            }
            exercise.OnExerciseCompleted.RemoveListener(onCompleted);
        }

        /// <summary>No mode at all (nothing is tracked for a moment) isn't a wrong mode.</summary>
        private static bool IsWrongMode =>
            SessionContext.ActiveMode != InputMode.None && SessionContext.ActiveMode != SessionContext.BlockMode;

        /// <summary>Asks for the mode of the block until it is in use again.</summary>
        private IEnumerator WaitForBlockMode()
        {
            bool hands = SessionContext.BlockMode == InputMode.Hands;
            _rigMoved = true;
            while (SessionContext.ActiveMode != SessionContext.BlockMode)
            {
                // An exercise that was just moving the participant finishes the move while it is paused.
                if (_rigMoved)
                {
                    _rigMoved = false;
                    yield return SettleRig();
                    _panel.Show(hands ? Texts.PutControllersDown : Texts.PickUpControllers,
                        hands ? Texts.PutControllersDownBody : Texts.PickUpControllersBody);
                }
                yield return null;
            }
            _panel.Hide();
        }

        private void HandleAligned(SeatAnchor seat) => _rigMoved = true;

        private IEnumerator Rest()
        {
            float started = Time.realtimeSinceStartup;
            _restExtended = false;
            DataLogger.Instance?.LogEvent("rest_start");
            yield return RunStep(State.Rest, WaitForRest(_quickTest ? _quickRestSeconds : _restSeconds), _panel.Hide);
            DataLogger.Instance?.LogEvent("rest_end", details: FormattableString.Invariant(
                $"seconds={Time.realtimeSinceStartup - started:F1} longer={_restExtended}"));
        }

        private IEnumerator WaitForRest(float seconds)
        {
            bool goOn = false;
            float left = seconds;
            int shown = Mathf.CeilToInt(left);
            _panel.Show(Texts.RestTitle, Texts.RestCountdown(shown),
                (Texts.ContinueNow, () => goOn = true),
                (Texts.NeedLonger, () => _restExtended = true));
            while (!goOn && !_restExtended && left > 0f)
            {
                yield return null;
                left -= Time.unscaledDeltaTime;
                int now = Mathf.Max(0, Mathf.CeilToInt(left));
                if (now == shown) continue;
                shown = now;
                _panel.SetBody(Texts.RestCountdown(shown));
            }

            if (_restExtended && !goOn)
            {
                _panel.Show(Texts.RestTitle, Texts.RestLonger, (Texts.Continue, () => goOn = true));
                while (!goOn) yield return null;
            }
            _panel.Hide();
        }

        /// <summary>
        /// Some exercises end in another place and then take the participant back to the station behind a short fade.
        /// A panel shown before that would be left behind.
        /// </summary>
        private IEnumerator WaitUntilBack()
        {
            SeatAnchor home = _stations.Current != null ? _stations.Current.Seat : null;
            float deadline = Time.unscaledTime + ReturnTimeout;
            yield return SettleRig();
            while (Time.unscaledTime < deadline
                && ((_seatAligner != null && _seatAligner.CurrentSeat != home) || (_fader != null && _fader.Alpha > 0f)))
                yield return null;
        }

        /// <summary>The rig and the hands follow a move on the next frames.</summary>
        private static IEnumerator SettleRig()
        {
            yield return null;
            yield return null;
        }

        private IEnumerator RunSlot(State state, SessionStep step)
        {
            if (step != null) yield return RunStep(state, step.Run(), step.OnSkipped);
        }

        /// <summary>
        /// Runs a step until it ends or is skipped. It goes through nested enumerators itself, because Unity can't
        /// reliably stop those from outside.
        /// </summary>
        private IEnumerator RunStep(State state, IEnumerator step, Action onSkip = null, string item = null)
        {
            _skipRequested = false;
            _wasSkipped = false;
            SetState(state);
            string what = $"step={state} block={_block}";
            float started = Time.realtimeSinceStartup;
            DataLogger.Instance?.LogEvent("step_start", item, what);

            var running = new Stack<IEnumerator>();
            running.Push(step);
            while (running.Count > 0 && !_skipRequested)
            {
                IEnumerator current = running.Peek();
                if (!current.MoveNext()) running.Pop();
                else if (current.Current is IEnumerator nested) running.Push(nested);
                else yield return current.Current;
            }
            // A step that ended in the same frame wasn't skipped.
            _wasSkipped = running.Count > 0;
            if (_wasSkipped) onSkip?.Invoke();

            DataLogger.Instance?.LogEvent("step_end", item, FormattableString.Invariant(
                $"{what} seconds={Time.realtimeSinceStartup - started:F1} skipped={_wasSkipped}"));
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>
        /// Finds the exercises of the sequence and sets their repetitions. They read the difficulty from the config
        /// themselves. The grasp exercise has its own number of repetitions per scenario.
        /// </summary>
        private List<ExerciseBase> PrepareExercises(SessionConfig config)
        {
            ExerciseBase[] available = _exercises ?? FindObjectsByType<ExerciseBase>(FindObjectsInactive.Include);
            var found = new List<ExerciseBase>();
            foreach (string id in _sequence)
            {
                ExerciseBase exercise = available.FirstOrDefault(e => e.ExerciseId == id);
                if (exercise == null || ExerciseSequence.StationOf(id) == null)
                {
                    Debug.LogError($"[ReHand] SessionManager: there is no exercise '{id}', so it is left out.", this);
                    continue;
                }
                if (exercise is GraspExercise grasp)
                {
                    if (_quickTest) grasp.RepetitionsPerScenario = 1;
                }
                else
                {
                    exercise.Repetitions = _quickTest ? 1 : config.repetitions;
                }
                found.Add(exercise);
            }
            _sequence = found.Select(e => e.ExerciseId).ToList();
            return found;
        }

        private void LogConfig(SessionConfig config)
        {
            DataLogger logger = DataLogger.Instance;
            if (logger == null) return;
            foreach (FieldInfo field in typeof(SessionConfig).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                object value = field.GetValue(config);
                string text = value is IEnumerable<string> list ? string.Join(" ", list) : Convert.ToString(value, CultureInfo.InvariantCulture);
                logger.LogEvent("session_config", field.Name, text);
            }
            // Not in the config, but needed to read the data.
            logger.LogEvent("session_config", "firstMode", config.FirstMode.ToString());
            logger.LogEvent("session_config", "quickTest", _quickTest.ToString());
        }

        private void SetBlockMode(InputMode mode)
        {
            if (_inputModes != null) _inputModes.SetBlockMode(mode);
            else SessionContext.SetBlockMode(mode);
        }

        private void SetState(State state)
        {
            if (CurrentState == state) return;
            CurrentState = state;
            StateChanged?.Invoke(state);
        }
    }
}
