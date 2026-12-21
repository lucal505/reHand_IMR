using UnityEngine;

namespace ReHand.Core
{
    /// <summary>A place in the house where the participant sits and exercises.</summary>
    public class Station : MonoBehaviour
    {
        [Tooltip("Name shown to the participant, as in 'Go to the kitchen'.")]
        [SerializeField] private string _displayName = "station";
        [Tooltip("Where the participant sits. Its station id is this station's id.")]
        [SerializeField] private SeatAnchor _seat;
        [Tooltip("Parent of everything used only at this station. Switched off while the participant is somewhere else.")]
        [SerializeField] private GameObject _content;

        /// <summary>Id written to the logs, e.g. "dining_table". It comes from the seat, so the two can't differ.</summary>
        public string Id => _seat != null ? _seat.StationId : "";
        public string DisplayName => _displayName;
        public SeatAnchor Seat => _seat;
        public GameObject Content => _content;

        /// <summary>Sets the station up from code.</summary>
        public void SetUp(string displayName, SeatAnchor seat, GameObject content)
        {
            _displayName = displayName;
            _seat = seat;
            _content = content;
        }
    }
}
