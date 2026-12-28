using System;
using System.Collections;
using System.Collections.Generic;
using Oculus.Interaction.Input;
using ReHand.Exercises;
using ReHand.UI;
using UnityEngine;

namespace ReHand.Core
{
    /// <summary>
    /// Moves the seated participant between the stations of the house:
    /// <c>yield return stationManager.GoTo("kitchen");</c>
    ///
    /// With TravelMode.Teleport a marker appears in the current room and the trip starts when it is selected;
    /// with TravelMode.Automatic it starts at once. Only the current station's content is switched on.
    /// It also switches off the rig's own walking, turning and teleporting.
    /// </summary>
    public class StationManager : MonoBehaviour
    {
        [Tooltip("Moves the participant onto a seat. Found in the scene when empty.")]
        [SerializeField] private SeatAligner _seatAligner;
        [Tooltip("Hides the jump. Found in the scene when empty.")]
        [SerializeField] private ScreenFader _fader;
        [Tooltip("Used to count pinches and trigger presses. Found in the scene when empty.")]
        [SerializeField] private TrackedEffectors _effectors;
        [Tooltip("The marker shown to travel.")]
        [SerializeField] private StationMarker _marker;

        [Header("Marker")]
        [Tooltip("How far in front of the seat the marker appears, in metres. It comes closer when a wall or furniture would hide it.")]
        [SerializeField, Min(0.5f)] private float _markerDistance = 1.5f;
        [Tooltip("Radius of the marker, in metres. Used to find a place where it fits.")]
        [SerializeField, Min(0.05f)] private float _markerRadius = 0.25f;
        [Tooltip("Lowest expected eye height of a seated participant, in metres. The marker must be visible from here.")]
        [SerializeField, Min(0.5f)] private float _eyeHeight = 1.1f;

        [Header("Rig")]
        [Tooltip("Rig objects switched off so a seated participant can't walk, turn or teleport with them. " +
                 "ScrollLocomotionGate must be among them: it switches LocomotionControllerInteractorGroup back on.")]
        [SerializeField] private string[] _disabledRigGroups = (string[])DefaultDisabledRigGroups.Clone();

        /// <summary>The rig objects switched off by default. Used by the prefab builder.</summary>
        public static readonly string[] DefaultDisabledRigGroups =
        {
            "MicroGesturesLocomotionHandInteractorGroup",
            "LocomotionControllerInteractorGroup",
            "ScrollLocomotionGate",
        };

        /// <summary>Station the participant is at.</summary>
        public Station Current { get; private set; }

        /// <summary>Raised after arriving, when the view is clear again.</summary>
        public event Action<Station> Arrived;

        private readonly List<Station> _stations = new List<Station>();
        private int _tripId;
        private bool _markerSelected;
        private int _presses;
        private bool _leftWasPressed;
        private bool _rightWasPressed;

        /// <summary>Sets the marker from code. The rest is found in the scene.</summary>
        public void SetMarker(StationMarker marker) => _marker = marker;

        /// <summary>Adds the default rig objects that are missing from the list, keeping any added in the Inspector.</summary>
        public void AddDefaultDisabledRigGroups()
        {
            var groups = new List<string>(_disabledRigGroups ?? Array.Empty<string>());
            foreach (string name in DefaultDisabledRigGroups)
                if (!groups.Contains(name)) groups.Add(name);
            _disabledRigGroups = groups.ToArray();
        }

        protected virtual void Awake()
        {
            if (_seatAligner == null) _seatAligner = FindAnyObjectByType<SeatAligner>();
            if (_fader == null) _fader = FindAnyObjectByType<ScreenFader>();
            if (_effectors == null) _effectors = FindAnyObjectByType<TrackedEffectors>();
            if (_marker != null) _marker.Hide();

            _stations.AddRange(FindObjectsByType<Station>(FindObjectsInactive.Include));
            SeatAnchor startSeat = _seatAligner != null ? _seatAligner.StartSeat : null;
            foreach (Station station in _stations)
            {
                bool isStart = startSeat != null && station.Seat == startSeat;
                if (isStart) Current = station;
                if (station.Content != null) station.Content.SetActive(isStart);
            }

            DisableRigLocomotion();
        }

        /// <summary>
        /// Takes the participant to a station and ends when they have arrived. Run it as a coroutine.
        /// A new call replaces one that is still running.
        /// </summary>
        /// <param name="automatic">Leave out the marker, whatever the travel mode of the session is.</param>
        public IEnumerator GoTo(string stationId, bool automatic = false)
        {
            Station to = _stations.Find(s => s.Id == stationId);
            if (to == null || _seatAligner == null)
            {
                Debug.LogError($"[ReHand] StationManager: can't go to '{stationId}': " + (to == null ? "no such station." : "no SeatAligner in the scene."), this);
                yield break;
            }

            int trip = ++_tripId;
            HideMarker();
            if (to == Current)
            {
                _seatAligner.AlignTo(to.Seat);
                // A replaced trip may have left the view dark.
                if (_fader != null && _fader.Alpha > 0f) yield return _fader.FadeIn();
                yield break;
            }

            string from = Current != null ? Current.Id : "";
            automatic |= SessionContext.Config.travel == TravelMode.Automatic;
            float startTime = Time.realtimeSinceStartup;
            int attempts = 0;
            DataLogger.Instance?.LogEvent("teleport_start", item: to.Id, details: $"from={from} to={to.Id} travel={(automatic ? TravelMode.Automatic : TravelMode.Teleport)}");

            // Without a current station there is no room to show the marker in.
            if (!automatic && Current != null && _marker != null)
            {
                ShowMarker(to);
                while (!_markerSelected)
                {
                    yield return null;
                    if (trip != _tripId) yield break;
                    CountPresses();
                }
                attempts = Mathf.Max(1, _presses);
                HideMarker();
            }

            if (_fader != null) yield return _fader.FadeOut();
            if (trip != _tripId) yield break;

            SwitchContent(Current, false);
            SwitchContent(to, true);
            Current = to;
            _seatAligner.AlignTo(to.Seat);
            yield return null;
            yield return null;
            if (trip != _tripId) yield break;

            if (_fader != null) yield return _fader.FadeIn();
            if (trip != _tripId) yield break;

            float seconds = Time.realtimeSinceStartup - startTime;
            DataLogger.Instance?.LogEvent("teleport_end", item: to.Id,
                details: FormattableString.Invariant($"from={from} to={to.Id} seconds={seconds:F2} attempts={attempts}"));
            Arrived?.Invoke(to);
        }

        private static void SwitchContent(Station station, bool on)
        {
            if (station == null || station.Content == null) return;
            // Switching objects off kills their coroutines, so end a running exercise properly first.
            if (!on)
                foreach (ExerciseBase exercise in station.Content.GetComponentsInChildren<ExerciseBase>())
                    exercise.StopExercise();
            station.Content.SetActive(on);
        }

        // ---------------------------------------------------------------- marker

        private void ShowMarker(Station to)
        {
            _markerSelected = false;
            _presses = 0;
            // A pinch that is already held isn't an attempt.
            _leftWasPressed = IsPressed(true);
            _rightWasPressed = IsPressed(false);
            _marker.Selected += HandleMarkerSelected;
            Pose seat = Current.Seat.FloorPose;
            _marker.Show(MarkerPosition(seat), seat.position + Vector3.up * _eyeHeight, Texts.GoToStation(to.DisplayName));
        }

        private void HideMarker()
        {
            if (_marker == null) return;
            _marker.Selected -= HandleMarkerSelected;
            _marker.Hide();
        }

        // Only noted here: the marker can't be hidden while the ray is still handling its own event.
        private void HandleMarkerSelected() => _markerSelected = true;

        /// <summary>
        /// The furthest spot in front of the seat, up to the marker distance, where the marker lies flat on the
        /// floor or a table and can be seen. If there is none (a washbasin, say), the furthest visible spot.
        /// </summary>
        private Vector3 MarkerPosition(Pose seat)
        {
            const float closest = 0.5f, step = 0.05f;
            Vector3 forward = seat.rotation * Vector3.forward;
            Vector3 eye = seat.position + Vector3.up * _eyeHeight;

            float furthest = _markerDistance;
            if (HitsSolid(eye, forward, _markerDistance + _markerRadius, out RaycastHit wall)) furthest = wall.distance - _markerRadius;

            Vector3? visibleOnly = null;
            for (float distance = furthest; distance >= closest; distance -= step)
            {
                Vector3 spot = seat.position + forward * distance;
                bool flat = FindSurface(ref spot, seat.rotation);
                if (!IsVisible(spot, seat.rotation, eye)) continue;
                if (flat) return spot;
                visibleOnly ??= spot;
            }
            if (visibleOnly.HasValue) return visibleOnly.Value;

            Vector3 fallback = seat.position + forward * Mathf.Max(closest, furthest);
            FindSurface(ref fallback, seat.rotation);
            return fallback;
        }

        /// <summary>Moves the spot up to the highest surface under the marker. Returns true if that surface is flat.</summary>
        private bool FindSurface(ref Vector3 spot, Quaternion facing)
        {
            const float flatWithin = 0.05f;
            float lowest = float.PositiveInfinity, highest = float.NegativeInfinity;
            foreach (Vector3 offset in new[] { Vector3.zero, Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
            {
                Vector3 above = spot + facing * offset * _markerRadius;
                float height = spot.y;
                if (HitsSolid(above + Vector3.up * _eyeHeight, Vector3.down, _eyeHeight + 0.5f, out RaycastHit below)) height = below.point.y;
                lowest = Mathf.Min(lowest, height);
                highest = Mathf.Max(highest, height);
            }
            // The parquet's colliders are a little lower than what you see: never go below the seat's floor.
            spot.y = Mathf.Max(highest, spot.y) + 0.01f;
            return highest - lowest <= flatWithin;
        }

        /// <summary>Both sides must be visible; something narrow in the middle, like a vase, is fine.</summary>
        private bool IsVisible(Vector3 spot, Quaternion facing, Vector3 eye)
        {
            foreach (float side in new[] { -0.8f, 0.8f })
            {
                Vector3 to = spot + facing * Vector3.right * (side * _markerRadius) + Vector3.up * 0.02f - eye;
                if (HitsSolid(eye, to.normalized, to.magnitude, out _)) return false;
            }
            return true;
        }

        private static bool HitsSolid(Vector3 from, Vector3 direction, float distance, out RaycastHit hit) =>
            Physics.Raycast(from, direction, out hit, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        // ---------------------------------------------------------------- attempts

        private void CountPresses()
        {
            bool left = IsPressed(true);
            bool right = IsPressed(false);
            if (left && !_leftWasPressed) _presses++;
            if (right && !_rightWasPressed) _presses++;
            _leftWasPressed = left;
            _rightWasPressed = right;
        }

        private bool IsPressed(bool isLeft)
        {
            if (_effectors == null) return false;
            InputMode mode = SessionContext.ActiveMode;
            if (mode != InputMode.Controllers)
            {
                IHand hand = isLeft ? _effectors.LeftHand : _effectors.RightHand;
                if (hand != null && hand.IsTrackedDataValid && hand.GetIndexFingerIsPinching()) return true;
            }
            if (mode != InputMode.Hands)
            {
                IController controller = isLeft ? _effectors.LeftController : _effectors.RightController;
                if (controller != null && controller.IsConnected && controller.IsButtonUsageAnyActive(ControllerButtonUsage.TriggerButton)) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- rig

        private void DisableRigLocomotion()
        {
            OVRCameraRig rig = _effectors != null && _effectors.CameraRig != null ? _effectors.CameraRig : FindAnyObjectByType<OVRCameraRig>();
            if (rig == null) return;
            foreach (Transform t in rig.GetComponentsInChildren<Transform>(true))
                if (Array.IndexOf(_disabledRigGroups, t.name) >= 0) t.gameObject.SetActive(false);
        }
    }
}
