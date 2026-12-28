using System;
using System.Collections.Generic;
using System.Linq;
using ReHand.Core;
using ReHand.UI;
using UnityEngine;

namespace ReHand.Exercises
{
    /// <summary>
    /// Kitchen task: tidy up. A few clean dishes lie in front of the participant, and see-through blue copies show where
    /// they belong. The participant chooses what to put away next; every object put away is one repetition. When all
    /// are in their places, the next round is laid out until the repetitions are done. The positions are always the
    /// same, but what is at which position is shuffled every round.
    ///
    /// - Released on the right destination: it snaps into its blue copy and the repetition succeeds.
    /// - Released on a wrong destination: soft sound, the object glides back and the repetition continues.
    /// - Released anywhere else: a drop; it also glides back and the repetition continues.
    /// - Nothing put away before the timeout: missed. The objects stay for the next repetition.
    /// Accuracy = distance between the object and its blue copy at the final release.
    /// </summary>
    public class SortExercise : ExerciseBase
    {
        // Which shuffle of a round it is.
        private const int PlaceShuffle = 1, StartShuffle = 2;

        [Header("Scene objects")]
        [Tooltip("The things to put away.")]
        [SerializeField] private SortItem[] _items = Array.Empty<SortItem>();
        [Tooltip("The places to put them.")]
        [SerializeField] private SortDestination[] _destinations = Array.Empty<SortDestination>();
        [Tooltip("Explains the exercise. Optional.")]
        [SerializeField] private InfoPanel _panel;

        [Header("Rounds")]
        [Tooltip("How long the tidy kitchen stays before the next round or the end, in seconds.")]
        [SerializeField, Min(0f)] private float _roundPause = 2f;

        [Header("Layout")]
        [Tooltip("Directions of the places from straight ahead of the seat, in degrees. Right is positive. One for each destination.")]
        [SerializeField] private float[] _placeAzimuths = { -45f, 0f, 45f };
        [Tooltip("Smallest distance of the places from the seat, in metres. Leaves room for the waiting objects.")]
        [SerializeField, Min(0f)] private float _minPlaceDistance = 0.60f;
        [Tooltip("Where the waiting objects lie, in metres to the right of the seat. Also the most objects in a round.")]
        [SerializeField] private float[] _startSides = { -0.22f, 0f, 0.22f };
        [Tooltip("The participant's seat. Uses the seat of the station this is part of when empty.")]
        [SerializeField] private SeatAnchor _seat;
        [Tooltip("The kitchen island everything stands on. Leave empty to keep everything where it is.")]
        [SerializeField] private Renderer _island;
        [Tooltip("Distance of the destinations on Easy, as a share of the participant's reach.")]
        [SerializeField, Range(0.1f, 1f)] private float _easyFraction = 0.60f;
        [Tooltip("Distance of the destinations on Normal, as a share of the participant's reach.")]
        [SerializeField, Range(0.1f, 1f)] private float _normalFraction = 0.75f;
        [Tooltip("Distance of the destinations on Hard, as a share of the participant's reach.")]
        [SerializeField, Range(0.1f, 1f)] private float _hardFraction = 0.90f;
        [Tooltip("Smallest distance to the edges of the island, in metres.")]
        [SerializeField, Min(0f)] private float _edgeMargin = 0.05f;
        [Tooltip("How far behind the island the panel stands, in metres.")]
        [SerializeField, Min(0f)] private float _panelGap = 0.05f;
        [Tooltip("Height of the middle of the panel above the floor, in metres.")]
        [SerializeField, Min(0f)] private float _panelHeight = 1.75f;

        public IReadOnlyList<SortItem> Items => _items;
        public IReadOnlyList<SortDestination> Destinations => _destinations;
        /// <summary>The objects that still have to be put away in this round.</summary>
        public IReadOnlyList<SortItem> Waiting => _waiting;
        /// <summary>How long the tidy kitchen stays before the next round or the end, in seconds.</summary>
        public float RoundPause { get => _roundPause; set => _roundPause = Mathf.Max(0f, value); }

        private readonly List<SortItem> _waiting = new List<SortItem>();
        // To unsubscribe: the events of an object don't say which object it is.
        private readonly List<(SortItem item, Action grabbed, Action released)> _handlers = new List<(SortItem, Action, Action)>();
        private SortItem _lastItem;
        private int[] _timesUsed = Array.Empty<int>();
        private int _round;
        private int _grabCount;
        private int _wrongCount;
        private int _dropCount;

        // The object used last; nothing if the participant didn't pick anything up in this repetition.
        protected override string CurrentItem => _lastItem != null ? NameOf(_lastItem.Category) : "";
        protected override Vector3 CurrentTarget => _lastItem != null ? _lastItem.RestPose.position : Vector3.zero;

        /// <summary>Sets the parts from code. Call it while this GameObject is inactive.</summary>
        public void SetSceneObjects(SortItem[] items, SortDestination[] destinations, InfoPanel panel)
        {
            _items = items;
            _destinations = destinations;
            _panel = panel;
        }

        /// <summary>Sets what the layout is measured from.</summary>
        public void SetReachPlacement(SeatAnchor seat, Renderer island)
        {
            _seat = seat;
            _island = island;
        }

        protected override void Awake()
        {
            base.Awake();
            if (_seat == null)
            {
                var station = GetComponentInParent<Station>(true);
                if (station != null) _seat = station.Seat;
            }
            if (_items.Length == 0) Debug.LogError("[ReHand] SortExercise: there is nothing to sort. Run 'ReHand/Build Sort Station'.", this);
            foreach (SortItem item in _items)
                if (!_destinations.Any(d => d.Category == item.Category))
                    Debug.LogError($"[ReHand] SortExercise: there is no destination for '{item.name}'.", this);
            if (_seat != null && _placeAzimuths.Length < _destinations.Length)
                Debug.LogError("[ReHand] SortExercise: there are fewer places than destinations.", this);
            ClearTable();
            if (_panel != null) _panel.Hide();
        }

        protected virtual void OnEnable()
        {
            foreach (SortItem item in _items)
            {
                Action grabbed = () => HandleGrabbed(item), released = () => HandleReleased(item);
                item.Grabbed += grabbed;
                item.Released += released;
                _handlers.Add((item, grabbed, released));
            }
            // Already in place when the participant arrives.
            PlaceDestinations(SessionContext.Config.difficulty, SortRounds.Order(SessionContext.Config.Seed, 0, PlaceShuffle, _destinations.Length));
        }

        protected virtual void OnDisable()
        {
            foreach ((SortItem item, Action grabbed, Action released) in _handlers)
            {
                if (item == null) continue;
                item.Grabbed -= grabbed;
                item.Released -= released;
            }
            _handlers.Clear();
        }

        // ---------------------------------------------------------------- layout

        /// <summary>
        /// Puts the destinations at their places: at a share of the participant's reach, but never so close that they
        /// stand among the waiting objects.
        /// </summary>
        /// <param name="order">For each destination, the number of its place.</param>
        public void PlaceDestinations(Difficulty difficulty, int[] order)
        {
            if (_seat == null || _island == null) return;
            Pose floor = _seat.FloorPose;
            Bounds island = _island.bounds;
            float fraction = difficulty == Difficulty.Easy ? _easyFraction
                : difficulty == Difficulty.Hard ? _hardFraction : _normalFraction;
            float share = Mathf.Max(fraction, _minPlaceDistance / SessionContext.Calibration.armReach);

            for (int i = 0; i < _destinations.Length; i++)
            {
                float azimuth = _placeAzimuths[order[i]];
                Vector3 position = ReachSpace.Point(_seat, share, azimuth, HeightLevel.Table);
                _destinations[i].transform.SetPositionAndRotation(OnIsland(position, _destinations[i].Footprint),
                    floor.rotation * Quaternion.Euler(0f, azimuth, 0f));
            }

            if (_panel == null) return;
            Vector3 forward = floor.rotation * Vector3.forward;
            float farEdge = Vector3.Dot(island.center - floor.position, forward)
                + Mathf.Abs(forward.x) * island.extents.x + Mathf.Abs(forward.z) * island.extents.z;
            _panel.transform.SetPositionAndRotation(floor.position + forward * (farEdge + _panelGap) + Vector3.up * _panelHeight, floor.rotation);
        }

        /// <summary>Moves a point onto the top of the island, at least the margin and <paramref name="footprint"/> away from its edges.</summary>
        private Vector3 OnIsland(Vector3 position, float footprint)
        {
            Bounds island = _island.bounds;
            float margin = _edgeMargin + footprint;
            position.x = Mathf.Clamp(position.x, island.min.x + margin, island.max.x - margin);
            position.z = Mathf.Clamp(position.z, island.min.z + margin, island.max.z - margin);
            position.y = island.max.y;
            return position;
        }

        // ---------------------------------------------------------------- repetitions

        protected override void OnExerciseStart()
        {
            ClearTable();
            _round = 0;
            _timesUsed = new int[_items.Length];
            if (_panel != null) _panel.Show(Texts.SortTitle, Texts.SortInstruction);
        }

        protected override void OnRepetitionBegin(int repIndex)
        {
            _lastItem = null;
            _grabCount = 0;
            _wrongCount = 0;
            _dropCount = 0;
            if (_waiting.Count == 0) LayOutRound(Repetitions - repIndex);
            SetGrabbable(true);
        }

        /// <summary>Shuffles the places and lays out the next objects.</summary>
        private void LayOutRound(int repetitionsLeft)
        {
            ClearTable();
            SessionConfig config = SessionContext.Config;
            PlaceDestinations(config.difficulty, SortRounds.Order(config.Seed, _round, PlaceShuffle, _destinations.Length));

            List<SortCategory> categories = _items.Select(i => i.Category).ToList();
            int most = Mathf.Min(_seat != null ? _startSides.Length : _items.Length, categories.Distinct().Count());
            // Ten repetitions are 3 + 3 + 2 + 2 objects, not 3 + 3 + 3 and a last round with only one.
            int roundsLeft = Mathf.CeilToInt(repetitionsLeft / (float)most);
            int count = Mathf.CeilToInt(repetitionsLeft / (float)roundsLeft);
            int[] sides = SortRounds.Order(config.Seed, _round, StartShuffle, _startSides.Length);
            foreach (int index in SortRounds.Pick(config.Seed, _round, categories, _timesUsed, count))
            {
                SortItem item = _items[index];
                _timesUsed[index]++;
                if (_seat != null && _island != null)
                {
                    Pose floor = _seat.FloorPose;
                    var offset = new Vector3(_startSides[sides[_waiting.Count]], 0f, item.StartForward);
                    item.SetStart(OnIsland(floor.position + floor.rotation * offset, 0f), floor.rotation);
                }
                item.gameObject.SetActive(true);
                item.MoveTo(item.StartPose, instant: true);
                item.ShowGhost(true);
                _waiting.Add(item);
            }
            _round++;
            LogRepEvent("round_start", details: $"round={_round} objects={string.Join(";", _waiting.Select(i => i.ItemId))}");
        }

        protected override void OnRepetitionUpdate()
        {
            foreach (SortDestination d in _destinations)
                d.Spot.SetHighlight(_waiting.Any(i => i.IsHeld && DestinationAt(i.transform.position) == d));
        }

        private void HandleGrabbed(SortItem item)
        {
            if (!IsRepetitionActive) return;
            _lastItem = item;
            _grabCount++;
            LogRepEvent("grab", details: FormattableString.Invariant($"object={item.ItemId} n={_grabCount} t={RepetitionElapsed:F2}"));
            Feedback?.PlayGrab(item.transform.position);
        }

        private void HandleReleased(SortItem item)
        {
            if (!IsRepetitionActive || !_waiting.Contains(item)) return;
            if (IsPaused)
            {
                // Pausing takes the object out of the hand: put it back, but it isn't a drop.
                item.MoveTo(item.StartPose);
                return;
            }

            _lastItem = item;
            Vector3 position = item.transform.position;
            float distance = Vector3.Distance(position, item.RestPose.position);
            SortDestination destination = DestinationAt(position);
            if (destination != null && destination.Category == item.Category)
            {
                PutAway(item);
                Feedback?.PlaySuccess(CurrentTarget + Vector3.up * 0.1f);
                CompleteRepetition(true, CurrentItem, CurrentTarget, distance, Details());
                return;
            }

            if (destination != null)
            {
                _wrongCount++;
                LogRepEvent("wrong_place", details: FormattableString.Invariant($"object={item.ItemId} category={NameOf(destination.Category)} dist={distance:F3} t={RepetitionElapsed:F2}"));
            }
            else
            {
                _dropCount++;
                LogRepEvent("drop", details: FormattableString.Invariant($"object={item.ItemId} dist={distance:F3} t={RepetitionElapsed:F2}"));
            }
            Feedback?.PlayMiss(position);
            item.MoveTo(item.StartPose);
        }

        /// <summary>The object replaces its blue copy and stays there until the round is over.</summary>
        private void PutAway(SortItem item)
        {
            _waiting.Remove(item);
            item.SetGrabbable(false);
            item.ShowGhost(false);
            item.MoveTo(item.RestPose);
        }

        protected override void OnRepetitionTimeout()
        {
            // Without anything picked up there is no distance to report.
            float distance = _lastItem != null ? Vector3.Distance(_lastItem.transform.position, _lastItem.RestPose.position) : float.NaN;
            Feedback?.PlayMiss(CurrentTarget);
            CompleteRepetition(false, CurrentItem, CurrentTarget, distance, Details());
        }

        protected override void OnRepetitionEnd(bool success)
        {
            foreach (SortDestination d in _destinations) d.Spot.SetHighlight(false);

            // Between two objects of a round the participant just goes on, maybe with one already in the other hand.
            bool roundOver = _waiting.Count == 0 || RepIndex + 1 >= Repetitions;
            DelayBetweenRepetitions = roundOver ? _roundPause : 0f;
            if (success && !roundOver) return;

            foreach (SortItem item in _waiting)
            {
                bool wasHeld = item.IsHeld;
                item.SetGrabbable(false); // also drops it if still held
                if (wasHeld) item.MoveTo(item.StartPose);
            }
        }

        protected override void OnPauseChanged(bool paused)
        {
            if (IsRepetitionActive) SetGrabbable(!paused);
        }

        protected override void OnExerciseEnd()
        {
            ClearTable();
            if (_panel != null) _panel.Hide();
        }

        // ---------------------------------------------------------------- helpers

        private void SetGrabbable(bool canGrab)
        {
            foreach (SortItem item in _waiting) item.SetGrabbable(canGrab);
        }

        private void ClearTable()
        {
            _waiting.Clear();
            foreach (SortItem item in _items)
            {
                item.gameObject.SetActive(false);
                item.ShowGhost(false);
            }
        }

        /// <summary>The nearest destination that would take an object released here, right or wrong. Null if there is none.</summary>
        private SortDestination DestinationAt(Vector3 position)
        {
            SortDestination nearest = null;
            foreach (SortDestination d in _destinations)
                if (d.Spot.CanSnap(position) && (nearest == null || d.Spot.DistanceTo(position) < nearest.Spot.DistanceTo(position)))
                    nearest = d;
            return nearest;
        }

        private string Details() => $"wrong={_wrongCount} drops={_dropCount}";

        private static string NameOf(SortCategory category) => category.ToString().ToLowerInvariant();
    }
}
