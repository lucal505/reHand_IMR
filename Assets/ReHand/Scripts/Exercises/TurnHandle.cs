using Oculus.Interaction;
using UnityEngine;

namespace ReHand.Exercises
{
    /// <summary>
    /// The lever of a tap. It turns around its own vertical axis; 0 degrees is its local rotation of zero.
    /// Turned far enough the water runs, and it stops when the lever is almost back.
    /// Put it next to the GraspObject.
    /// </summary>
    [RequireComponent(typeof(GraspObject), typeof(OneGrabRotateTransformer))]
    public class TurnHandle : MonoBehaviour
    {
        [Tooltip("The lever can't be turned further than this, in degrees.")]
        [SerializeField, Range(1f, 170f)] private float _limit = 90f;
        [Tooltip("The water runs once the lever is past this angle, in degrees.")]
        [SerializeField, Range(1f, 170f)] private float _onAngle = 60f;
        [Tooltip("The water stops once the lever is back below this angle, in degrees.")]
        [SerializeField, Range(0f, 170f)] private float _offAngle = 10f;
        [Tooltip("Shown while the water runs. Optional.")]
        [SerializeField] private GameObject _water;
        [Tooltip("Plays while the water runs. A generated sound is used when it has no clip. Optional.")]
        [SerializeField] private AudioSource _sound;

        /// <summary>Current angle in degrees.</summary>
        public float Angle => Mathf.DeltaAngle(0f, transform.localEulerAngles.y);
        /// <summary>Largest angle since the last reset.</summary>
        public float MaxAngle { get; private set; }
        /// <summary>True while the water runs.</summary>
        public bool IsOn { get; private set; }
        /// <summary>True once the water ran and was turned off again, until the next reset.</summary>
        public bool WasTurnedOnAndOff { get; private set; }

        private OneGrabRotateTransformer _transformer;
        // What the transformer calls 0 degrees: it goes on counting when the lever is reset.
        private float _transformerZero;
        private GraspObject _grasp;
        private bool _resetPending;

        /// <summary>Sets the parts. Used by the prefab builder and tests.</summary>
        public void SetParts(GameObject water, AudioSource sound)
        {
            _water = water;
            _sound = sound;
        }

        protected virtual void Awake()
        {
            _transformer = GetComponent<OneGrabRotateTransformer>();
            _grasp = GetComponent<GraspObject>();
            SetLimits();
            if (_sound != null)
            {
                if (_sound.clip == null) _sound.clip = FeedbackTones.Water();
                _sound.loop = true;
            }
            ShowWater(false);
        }

        protected virtual void Update() => Refresh();

        /// <summary>Checks the angle now instead of at the next Update.</summary>
        public void Refresh()
        {
            if (_resetPending)
            {
                if (_grasp.IsHeld) return;
                ResetHandle();
            }
            float angle = Angle;
            MaxAngle = Mathf.Max(MaxAngle, angle);
            if (!IsOn && angle > _onAngle) ShowWater(true);
            else if (IsOn && angle < _offAngle)
            {
                ShowWater(false);
                WasTurnedOnAndOff = true;
            }
        }

        /// <summary>Turns the water off and the lever back to 0. A lever that is still held turns back once it is let go.</summary>
        public void ResetHandle()
        {
            ShowWater(false);
            MaxAngle = 0f;
            WasTurnedOnAndOff = false;
            // While it is held the transformer would turn it again, and the limits would no longer fit.
            _resetPending = _grasp.IsHeld;
            if (_resetPending) return;
            _transformerZero += Angle;
            SetLimits();
            transform.localRotation = Quaternion.identity;
        }

        private void SetLimits() => _transformer.InjectOptionalConstraints(new OneGrabRotateTransformer.OneGrabRotateConstraints
        {
            MinAngle = new FloatConstraint { Constrain = true, Value = _transformerZero },
            MaxAngle = new FloatConstraint { Constrain = true, Value = _transformerZero + _limit },
        });

        private void ShowWater(bool on)
        {
            IsOn = on;
            if (_water != null) _water.SetActive(on);
            if (_sound == null) return;
            if (on) _sound.Play();
            else _sound.Stop();
        }
    }
}
