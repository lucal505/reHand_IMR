using System;
using ReHand.Core;
using UnityEngine;

namespace ReHand.Exercises
{
    /// <summary>
    /// A real object of the house to touch, such as the kitchen drawer. It takes the place of the original model and
    /// looks the same until it is the active target: then the part to touch glows. When the fingertip or controller
    /// tip of a trained arm reaches that part it raises Touched and reacts (opens, hops, lights up).
    /// </summary>
    public class ReachTarget : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Tooltip("Where the finger and controller tips come from. Found in the scene when empty.")]
        [SerializeField] private TrackedEffectors _effectors;
        [Tooltip("Name written to the logs, e.g. 'kitchen_drawer'.")]
        [SerializeField] private string _itemId = "";

        [Header("Touch")]
        [Tooltip("Centre of the part to touch. Its blue arrow (Z) points at the participant.")]
        [SerializeField] private Transform _touchPoint;
        [Tooltip("Size of the part to touch, in metres, along the axes of the touch point.")]
        [SerializeField] private Vector3 _touchSize;
        [Tooltip("A tip this close to the part counts as a touch, in metres.")]
        [SerializeField, Min(0.005f)] private float _touchRadius = 0.02f;

        [Header("Glow")]
        [Tooltip("The part that glows.")]
        [SerializeField] private Renderer _glowing;
        [Tooltip("Material of the glowing part while it is the target or reacts.")]
        [SerializeField] private Material _glowMaterial;
        [Tooltip("Colour while it is the target.")]
        [SerializeField] private Color _targetColor = new Color(0.10f, 0.65f, 1f);
        [Tooltip("Colour while it reacts to the touch.")]
        [SerializeField] private Color _touchedColor = new Color(0.25f, 0.90f, 0.35f);

        [Header("Reaction")]
        [Tooltip("The part that moves when touched. Optional.")]
        [SerializeField] private Transform _movingPart;
        [Tooltip("How far the part moves, in metres, along the object's own axes.")]
        [SerializeField] private Vector3 _move;
        [Tooltip("How far the part turns, in degrees.")]
        [SerializeField] private Vector3 _turn;
        [Tooltip("Switched on during the reaction. Optional.")]
        [SerializeField] private Light _light;
        [Tooltip("How long the reaction takes, in seconds.")]
        [SerializeField, Min(0.1f)] private float _reactionSeconds = 1f;
        [Tooltip("The reaction over its duration: 0 = at rest, 1 = fully moved.")]
        [SerializeField] private AnimationCurve _reaction = ThereAndBack();

        /// <summary>Raised once when a trained arm touches the active target. It is no longer active then.</summary>
        public event Action Touched;

        public string ItemId => _itemId;
        public bool IsActiveTarget { get; private set; }
        public bool IsReacting => _reactionTime >= 0f;
        /// <summary>Centre of the part to touch, with forward pointing at the participant.</summary>
        public Pose TouchPose => _touchPoint != null
            ? new Pose(_touchPoint.position, _touchPoint.rotation)
            : new Pose(transform.position, transform.rotation);

        private bool _leftMustLeave;
        private bool _rightMustLeave;
        private float _reactionTime = -1f;
        private Vector3 _restPosition;
        private Quaternion _restRotation;
        private Material[] _ownMaterials;
        private Material[] _glowMaterials;
        private MaterialPropertyBlock _block;

        /// <summary>Quickly out, stays there, and back at the end.</summary>
        public static AnimationCurve ThereAndBack() =>
            new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.2f, 1f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0f));

        /// <summary>Up and straight back down.</summary>
        public static AnimationCurve Hop() =>
            new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0f));

        /// <summary>Sets the name and what to touch. Used by the prefab builder.</summary>
        public void SetTouch(string itemId, Transform touchPoint, Vector3 touchSize)
        {
            _itemId = itemId;
            _touchPoint = touchPoint;
            _touchSize = touchSize;
        }

        /// <summary>Sets the parts. Used by the prefab builder.</summary>
        public void SetParts(Renderer glowing, Material glowMaterial, Transform movingPart, Light reactionLight)
        {
            _glowing = glowing;
            _glowMaterial = glowMaterial;
            _movingPart = movingPart;
            _light = reactionLight;
        }

        /// <summary>Sets what the reaction looks like. Used by the prefab builder.</summary>
        public void SetReaction(Vector3 move, Vector3 turn, AnimationCurve curve)
        {
            _move = move;
            _turn = turn;
            _reaction = curve;
        }

        protected virtual void Awake()
        {
            if (_effectors == null) _effectors = FindAnyObjectByType<TrackedEffectors>();
            if (_movingPart != null)
            {
                _restPosition = _movingPart.localPosition;
                _restRotation = _movingPart.localRotation;
            }
            if (_glowing != null)
            {
                _ownMaterials = _glowing.sharedMaterials;
                _glowMaterials = new Material[_ownMaterials.Length];
                Array.Fill(_glowMaterials, _glowMaterial);
            }
            ShowReaction(0f);
        }

        protected virtual void OnDisable()
        {
            IsActiveTarget = false;
            _reactionTime = -1f;
            ShowReaction(0f);
            ShowGlow();
        }

        /// <summary>Makes it glow and wait for a touch, or stops that. A reaction that already started goes on.</summary>
        public void SetActiveTarget(bool active)
        {
            IsActiveTarget = active;
            if (active)
            {
                _reactionTime = -1f;
                ShowReaction(0f);
                // The participant may arrive with a hand already there: that isn't a reach, so it has to leave first.
                _leftMustLeave = TipDistance(true) <= _touchRadius;
                _rightMustLeave = TipDistance(false) <= _touchRadius;
            }
            ShowGlow();
        }

        /// <summary>Distance from the part to touch to the nearest tip of a trained arm, in metres. Infinity if none is tracked.</summary>
        public float NearestTipDistance() => Mathf.Min(TipDistance(true), TipDistance(false));

        protected virtual void Update()
        {
            if (IsReacting)
            {
                _reactionTime += Time.deltaTime;
                if (_reactionTime >= _reactionSeconds) _reactionTime = -1f;
                ShowReaction(IsReacting ? _reaction.Evaluate(_reactionTime / _reactionSeconds) : 0f);
                if (!IsReacting) ShowGlow();
            }

            if (!IsActiveTarget) return;
            // Both are checked every frame, so each hand is known to have left.
            bool left = IsTouching(true, ref _leftMustLeave);
            bool right = IsTouching(false, ref _rightMustLeave);
            if (!left && !right) return;

            IsActiveTarget = false;
            _reactionTime = 0f;
            ShowGlow();
            Touched?.Invoke();
        }

        private bool IsTouching(bool isLeft, ref bool mustLeave)
        {
            float distance = TipDistance(isLeft);
            // Losing the tracking is not leaving.
            if (float.IsPositiveInfinity(distance)) return false;
            if (distance > _touchRadius) mustLeave = false;
            return distance <= _touchRadius && !mustLeave;
        }

        private float TipDistance(bool isLeft)
        {
            if (_effectors == null || !SessionContext.IsTrained(isLeft)) return float.PositiveInfinity;
            EffectorSample tip = _effectors.GetEffector(isLeft, SessionContext.ActiveMode);
            if (!tip.Valid) return float.PositiveInfinity;

            // To the nearest point of the part, so a long handle can be touched anywhere.
            Pose touch = TouchPose;
            Vector3 local = Quaternion.Inverse(touch.rotation) * (tip.WorldPosition - touch.position);
            Vector3 half = _touchSize * 0.5f;
            var nearest = new Vector3(Mathf.Clamp(local.x, -half.x, half.x), Mathf.Clamp(local.y, -half.y, half.y), Mathf.Clamp(local.z, -half.z, half.z));
            return Vector3.Distance(local, nearest);
        }

        private void ShowReaction(float amount)
        {
            if (_movingPart != null)
            {
                _movingPart.localPosition = _restPosition + _move * amount;
                _movingPart.localRotation = _restRotation * Quaternion.Euler(_turn * amount);
            }
            if (_light != null) _light.enabled = amount > 0.5f;
        }

        private void ShowGlow()
        {
            if (_glowing == null || _glowMaterial == null || _ownMaterials == null) return;
            if (!IsActiveTarget && !IsReacting)
            {
                _glowing.sharedMaterials = _ownMaterials;
                _glowing.SetPropertyBlock(null);
                return;
            }
            Color color = IsReacting ? _touchedColor : _targetColor;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(BaseColorId, color);
            _block.SetColor(EmissionColorId, color * 0.6f);
            _glowing.sharedMaterials = _glowMaterials;
            _glowing.SetPropertyBlock(_block);
        }

        protected virtual void OnDrawGizmosSelected()
        {
            Pose touch = TouchPose;
            Gizmos.color = Color.cyan;
            Gizmos.matrix = Matrix4x4.TRS(touch.position, touch.rotation, Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, _touchSize + Vector3.one * (2f * _touchRadius));
            Gizmos.DrawLine(Vector3.zero, Vector3.forward * 0.3f);
        }
    }
}
