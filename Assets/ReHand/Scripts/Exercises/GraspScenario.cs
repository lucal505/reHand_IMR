using System;
using ReHand.Core;
using UnityEngine;

namespace ReHand.Exercises
{
    /// <summary>
    /// One small task of the grasp exercise: an object, the grip it needs and what has to be done with it.
    /// GraspExercise runs the repetitions; this knows where things stand and when the goal is reached.
    /// </summary>
    public class GraspScenario : MonoBehaviour
    {
        public enum GoalType
        {
            /// <summary>Hold it at the mouth for a sip, then put it on the goal spot.</summary>
            DrinkThenPlace = 0,
            /// <summary>Put it on the goal spot.</summary>
            Place = 1,
            /// <summary>Turn it on and off again. The object needs a TurnHandle.</summary>
            Turn = 2,
        }

        public enum ReleaseResult
        {
            /// <summary>It stays where it is and the repetition goes on.</summary>
            Kept = 0,
            /// <summary>It was dropped and glides back.</summary>
            Dropped = 1,
            /// <summary>The goal is reached.</summary>
            Done = 2,
        }

        /// <summary>Name of the step raised when the sip is done.</summary>
        public const string DrinkStep = "drink";
        /// <summary>Name of the step raised when the tap runs.</summary>
        public const string TurnedOnStep = "turned_on";

        [Tooltip("Name written to the logs, e.g. 'drink_water'.")]
        [SerializeField] private string _id = "";
        [Tooltip("Grip written to the logs, e.g. 'pinch'.")]
        [SerializeField] private string _grip = "";
        [Tooltip("What has to be done with the object.")]
        [SerializeField] private GoalType _goalType = GoalType.Place;
        [Tooltip("Short text above the object.")]
        [SerializeField, TextArea] private string _instruction = "";
        [Tooltip("What is picked up or turned.")]
        [SerializeField] private GraspObject _object;
        [Tooltip("Where the object waits. Not used for turning.")]
        [SerializeField] private PlacementSpot _start;
        [Tooltip("Where the object has to go. The same as the start for drinking. Not used for turning.")]
        [SerializeField] private PlacementSpot _goal;
        [Tooltip("How the object stands once it is placed. Uses the goal spot when empty.")]
        [SerializeField] private Transform _restPose;
        [Tooltip("Switched off while another scenario is running.")]
        [SerializeField] private GameObject[] _visible = Array.Empty<GameObject>();

        [Header("Layout")]
        [Tooltip("Where the participant sits.")]
        [SerializeField] private SeatAnchor _seat;
        [Tooltip("The table everything stands on. Leave empty when the goal can't be moved: then only the start moves.")]
        [SerializeField] private Renderer _table;
        [Tooltip("Moved to put the goal on the table, such as the bowl around the goal spot.")]
        [SerializeField] private Transform _goalRoot;
        [Tooltip("Distance in front of the seat, as a share of the participant's reach.")]
        [SerializeField, Range(0.1f, 1f)] private float _reachShare = 0.75f;
        [Tooltip("Nothing is placed further than this share of the participant's reach, unless the table starts further away.")]
        [SerializeField, Range(0.1f, 1f)] private float _maxReachShare = 0.90f;
        [Tooltip("Room needed between the middle of the things and the edge of the table, in metres.")]
        [SerializeField, Min(0f)] private float _edgeMargin = 0.08f;

        [Header("Difficulty (Easy, Normal, Hard)")]
        [Tooltip("Size of the object.")]
        [SerializeField] private float[] _sizes = { 1.2f, 1f, 0.8f };
        [Tooltip("Distance from the start to the goal, in metres. Not used for drinking and turning.")]
        [SerializeField] private float[] _distances = { 0.20f, 0.30f, 0.40f };

        [Header("Drinking")]
        [Tooltip("Found or created automatically if empty.")]
        [SerializeField] private MouthZone _mouth;
        [Tooltip("Scaled on Y to show the water level; its pivot is at the bottom of the water. Optional.")]
        [SerializeField] private Transform _water;
        [Tooltip("How long the glass rim must stay at the mouth to count as a sip, in seconds.")]
        [SerializeField, Min(0.1f)] private float _drinkHoldSeconds = 1f;
        [Tooltip("Water left after the sip, as a share of a full glass.")]
        [SerializeField, Range(0f, 1f)] private float _waterLeftAfterDrink = 0.55f;

        public event Action<GraspScenario> Grabbed;
        public event Action<GraspScenario> Released;
        /// <summary>Raised with the name of the step when a part of the task is done, before the goal is reached.</summary>
        public event Action<GraspScenario, string> StepDone;

        public string Id => _id;
        public string Grip => _grip;
        public GoalType Goal => _goalType;
        public string Instruction => _instruction;
        public GraspObject Object => _object;
        public PlacementSpot StartSpot => _start;
        public PlacementSpot GoalSpot => _goal;
        public SeatAnchor Seat => _seat;
        public TurnHandle Handle { get; private set; }
        public bool IsShown { get; private set; }
        /// <summary>True once the sip is done.</summary>
        public bool HasDrunk { get; private set; }
        /// <summary>A handle can't be dropped.</summary>
        public bool CanDrop => _goalType != GoalType.Turn;
        /// <summary>0..1 progress of the current sip.</summary>
        public float DrinkProgress => Mathf.Clamp01(_mouthTimer / _drinkHoldSeconds);
        public Vector3 TargetPosition => _goal != null ? _goal.transform.position : _object.transform.position;
        /// <summary>From the object to the middle of the goal, in metres. NaN for turning.</summary>
        public float GoalDistance => _goal != null ? _goal.DistanceTo(_object.transform.position) : float.NaN;
        /// <summary>Where the object ends up when it is placed.</summary>
        public Pose RestPose => _restPose != null ? new Pose(_restPose.position, _restPose.rotation) : _goal.Pose;

        /// <summary>Extra details for the log. Empty, or starting with a space.</summary>
        public string Details => _goalType switch
        {
            GoalType.DrinkThenPlace => $" drunk={HasDrunk}",
            GoalType.Turn => FormattableString.Invariant($" max_angle={Handle.MaxAngle:F0}"),
            _ => "",
        };

        private float _mouthTimer;
        private Vector3 _waterFullScale = Vector3.one;
        private Vector3 _objectScale = Vector3.one;
        private bool _initialized;

        /// <summary>Sets what the task is. Used by the prefab builder and tests.</summary>
        public void SetTask(string id, string grip, GoalType goalType, string instruction)
        {
            _id = id;
            _grip = grip;
            _goalType = goalType;
            _instruction = instruction;
        }

        /// <summary>Sets the objects. Used by the prefab builder and tests.</summary>
        /// <param name="visible">Everything that is only there during this scenario.</param>
        public void SetObjects(GraspObject graspObject, PlacementSpot start, PlacementSpot goal, Transform restPose, params GameObject[] visible)
        {
            _object = graspObject;
            _start = start;
            _goal = goal;
            _restPose = restPose;
            _visible = visible;
        }

        /// <summary>Sets what the drinking needs. Used by the prefab builder and tests.</summary>
        public void SetDrinking(MouthZone mouth, Transform water)
        {
            _mouth = mouth;
            _water = water;
        }

        /// <summary>Sets what the layout is measured from.</summary>
        public void SetLayout(SeatAnchor seat, Renderer table, Transform goalRoot, float edgeMargin)
        {
            _seat = seat;
            _table = table;
            _goalRoot = goalRoot;
            _edgeMargin = edgeMargin;
        }

        protected virtual void Awake()
        {
            Initialize();
            // A tap is always there, but it only works during its scenario.
            if (!IsShown && _object != null) _object.SetGrabbable(false);
        }

        // The exercise may need the scenario before its Awake.
        private void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            if (_object == null || (_goalType != GoalType.Turn && (_start == null || _goal == null)))
            {
                Debug.LogError($"[ReHand] GraspScenario '{_id}': the object or a spot is missing.", this);
                return;
            }
            _objectScale = _object.transform.localScale;
            Handle = _object.GetComponent<TurnHandle>();
            if (_goalType == GoalType.Turn && Handle == null) Debug.LogError($"[ReHand] GraspScenario '{_id}': the object has no TurnHandle.", this);
            if (_water != null) _waterFullScale = _water.localScale;
            if (_goalType == GoalType.DrinkThenPlace)
            {
                if (_mouth == null) _mouth = FindAnyObjectByType<MouthZone>();
                if (_mouth == null) _mouth = gameObject.AddComponent<MouthZone>();
            }
            _object.Grabbed += () => Grabbed?.Invoke(this);
            _object.Released += () => Released?.Invoke(this);
        }

        /// <summary>Shows or hides everything that belongs only to this scenario. Hidden objects can't be grabbed.</summary>
        public void Show(bool on)
        {
            Initialize();
            IsShown = on;
            if (!on) _object.SetGrabbable(false);
            foreach (GameObject go in _visible) go.SetActive(on);
        }

        // ---------------------------------------------------------------- layout

        /// <summary>Puts the start, the goal and the object in place for the difficulty and the participant's reach.</summary>
        public void Arrange(Difficulty difficulty)
        {
            Initialize();
            if (_goalType == GoalType.Turn) return;
            float size = _sizes[(int)difficulty];
            _object.transform.localScale = _objectScale * size;

            if (_seat != null && _table != null)
            {
                if (_goalType == GoalType.DrinkThenPlace) ArrangeAhead();
                else ArrangeOnTable(_distances[(int)difficulty], _edgeMargin * Mathf.Max(1f, size));
            }
            else if (_goalType == GoalType.Place && _seat != null)
            {
                // The goal stays: the start moves along the line between them.
                Vector3 goal = _goal.transform.position, start = _start.transform.position;
                Vector3 away = Vector3.ProjectOnPlane(start - goal, Vector3.up).normalized * _distances[(int)difficulty];
                _start.transform.position = new Vector3(goal.x + away.x, start.y, goal.z + away.z);
            }
            _object.MoveTo(_start.Pose, instant: true);
        }

        /// <summary>Straight ahead at a share of the reach. The height stays: it already stands on the table.</summary>
        private void ArrangeAhead()
        {
            Vector3 position = OnTable(ReachSpace.Point(_seat, _reachShare, 0f, HeightLevel.Table), _edgeMargin);
            position.y = _goalRoot.position.y;
            _goalRoot.position = position;
        }

        /// <summary>The start on the right and the goal on the left, equally far from the participant.</summary>
        private void ArrangeOnTable(float distance, float margin)
        {
            Pose floor = _seat.FloorPose;
            float reach = SessionContext.Calibration.armReach, half = distance * 0.5f, furthest = _maxReachShare * reach;
            float ahead = Mathf.Min(_reachShare * reach, Mathf.Sqrt(Mathf.Max(0f, furthest * furthest - half * half)));
            Vector3 middle = floor.position + floor.rotation * Vector3.forward * ahead;
            Vector3 side = floor.rotation * Vector3.right * half;
            _start.transform.SetPositionAndRotation(OnTable(middle + side, margin), floor.rotation);
            _goalRoot.SetPositionAndRotation(OnTable(middle - side, margin), floor.rotation);
        }

        private Vector3 OnTable(Vector3 position, float margin)
        {
            Bounds table = _table.bounds;
            return new Vector3(
                Mathf.Clamp(position.x, table.min.x + margin, table.max.x - margin),
                table.max.y,
                Mathf.Clamp(position.z, table.min.z + margin, table.max.z - margin));
        }

        // ---------------------------------------------------------------- repetition

        /// <summary>Resets everything for a new repetition.</summary>
        public void Begin(bool instant)
        {
            HasDrunk = false;
            _mouthTimer = 0f;
            SetWaterLevel(1f);
            if (_goalType == GoalType.Turn) Handle.ResetHandle();
            else _object.MoveTo(_start.Pose, instant);
        }

        /// <summary>Called every frame of a repetition.</summary>
        /// <returns>True when the goal is reached without letting go.</returns>
        public bool Tick(float deltaTime)
        {
            if (_goalType == GoalType.Turn)
            {
                bool wasOn = Handle.IsOn;
                Handle.Refresh();
                if (!wasOn && Handle.IsOn) StepDone?.Invoke(this, TurnedOnStep);
                return Handle.WasTurnedOnAndOff;
            }
            if (!_object.IsHeld) return false;
            if (_goalType == GoalType.DrinkThenPlace && !HasDrunk) Drink(deltaTime);
            // Show the highlight once the object may be put down.
            _goal.SetHighlight(IsReadyToPlace && _goal.CanSnap(_object.transform.position));
            return false;
        }

        private bool IsReadyToPlace => _goalType != GoalType.DrinkThenPlace || HasDrunk;

        private void Drink(float deltaTime)
        {
            if (!_mouth.Contains(_object.UsePoint))
            {
                if (_mouthTimer > 0f) CancelSip();
                return;
            }
            _mouthTimer += deltaTime;
            SetWaterLevel(Mathf.Lerp(1f, _waterLeftAfterDrink, DrinkProgress));
            if (_mouthTimer < _drinkHoldSeconds) return;
            HasDrunk = true;
            StepDone?.Invoke(this, DrinkStep);
        }

        /// <summary>The participant let go of the object: decides what that means and moves the object there.</summary>
        public ReleaseResult Release()
        {
            // The handle stays at its angle.
            if (_goalType == GoalType.Turn) return ReleaseResult.Kept;
            _goal.SetHighlight(false);
            if (_goalType == GoalType.DrinkThenPlace && !HasDrunk) CancelSip();

            if (!_goal.CanSnap(_object.transform.position))
            {
                PutBack();
                return ReleaseResult.Dropped;
            }
            _object.MoveTo(RestPose);
            // Put back before drinking: no penalty, it can be picked up again.
            return IsReadyToPlace ? ReleaseResult.Done : ReleaseResult.Kept;
        }

        /// <summary>Returns the object to its start. A handle stays where it is.</summary>
        public void PutBack()
        {
            if (_goalType == GoalType.Turn) return;
            _goal.SetHighlight(false);
            if (!HasDrunk) CancelSip();
            _object.MoveTo(_start.Pose);
        }

        /// <summary>Cleans up after a repetition.</summary>
        public void End(bool success)
        {
            if (_goalType == GoalType.Turn) Handle.ResetHandle();
            else if (!success) PutBack();
            if (_goal != null) _goal.SetHighlight(false);
        }

        private void CancelSip()
        {
            _mouthTimer = 0f;
            SetWaterLevel(1f);
        }

        private void SetWaterLevel(float share)
        {
            if (_water == null) return;
            Vector3 scale = _waterFullScale;
            scale.y *= Mathf.Max(0.001f, share);
            _water.localScale = scale;
        }
    }
}
