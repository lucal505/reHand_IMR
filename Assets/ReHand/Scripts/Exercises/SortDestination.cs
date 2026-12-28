using UnityEngine;

namespace ReHand.Exercises
{
    /// <summary>A place where one category of things is put away: the plate rack, the shelf, the tray, the cutlery pot.</summary>
    public class SortDestination : MonoBehaviour
    {
        [Tooltip("What belongs here.")]
        [SerializeField] private SortCategory _category;
        [Tooltip("Where an object has to be released.")]
        [SerializeField] private PlacementSpot _spot;
        [Tooltip("Half the size of the base, in metres. Keeps all of it away from the edges of the island.")]
        [SerializeField, Min(0f)] private float _footprint = 0.08f;

        public SortCategory Category => _category;
        public PlacementSpot Spot => _spot;
        public float Footprint => _footprint;

        /// <summary>Sets the destination up from code.</summary>
        public void SetUp(SortCategory category, PlacementSpot spot, float footprint)
        {
            _category = category;
            _spot = spot;
            _footprint = footprint;
        }
    }
}
