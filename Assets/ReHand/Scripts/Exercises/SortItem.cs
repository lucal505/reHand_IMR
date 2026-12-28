using UnityEngine;

namespace ReHand.Exercises
{
    /// <summary>Where a thing belongs in the kitchen.</summary>
    public enum SortCategory
    {
        Plate = 0,
        Glass = 1,
        Mug = 2,
        Cutlery = 3,
    }

    /// <summary>A graspable object that has to be put away in the place for its category.</summary>
    public class SortItem : GraspObject
    {
        [Tooltip("Decides which destination is the right one.")]
        [SerializeField] private SortCategory _category;
        [Tooltip("See-through copy of the object. It shows where the object goes, and that is also where it snaps to.")]
        [SerializeField] private Transform _ghost;
        [Tooltip("How far in front of the seat the object lies at the start, in metres. Long objects lie further from the edge.")]
        [SerializeField] private float _startForward = 0.4f;

        public SortCategory Category => _category;
        public float StartForward => _startForward;
        /// <summary>Where the object ends up when it is put away.</summary>
        public Pose RestPose => new Pose(_ghost.position, _ghost.rotation);
        public bool IsGhostShown => _ghost.gameObject.activeSelf;
        /// <summary>Where the object lies at the start, and where it returns to.</summary>
        public Pose StartPose { get; private set; }

        /// <summary>Sets the item up from code.</summary>
        public void SetUp(SortCategory category, Transform ghost, float startForward)
        {
            _category = category;
            _ghost = ghost;
            _startForward = startForward;
        }

        /// <param name="facing">The direction the participant looks in.</param>
        public void SetStart(Vector3 position, Quaternion facing) => StartPose = new Pose(position, facing);

        public void ShowGhost(bool on) => _ghost.gameObject.SetActive(on);
    }
}
