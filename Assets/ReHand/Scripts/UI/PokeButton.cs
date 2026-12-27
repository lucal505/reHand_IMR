using System;
using Oculus.Interaction;
using ReHand.Core;
using ReHand.Exercises;
using TMPro;
using UnityEngine;

namespace ReHand.UI
{
    /// <summary>
    /// A 3D button pressed by pushing an index fingertip or a controller tip through its front face,
    /// or by pointing at it and pinching or pulling the trigger.
    /// The front face is the local XY plane at z = 0 and looks along -Z, so its label reads correctly
    /// to someone looking along +Z. The face stays where it is; only the cap moves in.
    /// </summary>
    public class PokeButton : MonoBehaviour
    {
        // A tip that moves further than this in one frame was teleported or re-tracked, not pushed.
        private const float MaxStepMeters = 0.3f;
        private const float CapThickness = 0.015f;
        private const float BasePlateMargin = 0.005f;
        private const float BasePlateThickness = 0.005f;
        private const float BasePlateZ = 0.0155f;
        private const float LabelMargin = 0.008f;
        private const float FlashSeconds = 0.12f;
        private const float CapSpeed = 0.2f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static AudioClip _generatedClick;

        [Tooltip("Where the finger and controller tips come from. Found in the scene when empty.")]
        [SerializeField] private TrackedEffectors _effectors;

        [Header("Press")]
        [Tooltip("Width and height of the front face, in metres.")]
        [SerializeField] private Vector2 _size = new Vector2(0.12f, 0.08f);
        [Tooltip("How far past the front face a tip must go to press, in metres. The cap also moves in this far.")]
        [SerializeField, Range(0.001f, 0.012f)] private float _pressDepth = 0.01f;
        [Tooltip("Shortest time between two presses, in seconds.")]
        [SerializeField, Min(0f)] private float _cooldownSeconds = 0.4f;
        [Tooltip("Turn off to ignore every press.")]
        [SerializeField] private bool _interactable = true;

        [Header("Look")]
        [Tooltip("The button brightens when a tip is this close to its face, in metres.")]
        [SerializeField, Min(0f)] private float _hoverDistance = 0.05f;
        [Tooltip("Normal colour.")]
        [SerializeField] private Color _color = new Color(0.13f, 0.38f, 0.62f);
        [Tooltip("Colour while a tip is close.")]
        [SerializeField] private Color _hoverColor = new Color(0.25f, 0.60f, 0.90f);
        [Tooltip("Colour while the button is not interactable.")]
        [SerializeField] private Color _disabledColor = new Color(0.30f, 0.32f, 0.35f);

        [Header("Sound")]
        [Tooltip("Played on every press. A generated click is used when empty.")]
        [SerializeField] private AudioClip _clickClip;
        [Tooltip("Volume of the click.")]
        [SerializeField, Range(0f, 1f)] private float _clickVolume = 0.6f;

        [Header("Parts")]
        [Tooltip("The part that moves in when pressed. Its face is at its local z = 0.")]
        [SerializeField] private Transform _cap;
        [Tooltip("The coloured front of the cap.")]
        [SerializeField] private Renderer _capRenderer;
        [Tooltip("The plate behind the cap.")]
        [SerializeField] private Transform _basePlate;
        [Tooltip("The text on the cap.")]
        [SerializeField] private TMP_Text _label;
        [Tooltip("Receives the pointer events of the hand and controller rays.")]
        [SerializeField] private PointableElement _pointable;
        [Tooltip("What the rays hit. Follows the size of the button.")]
        [SerializeField] private BoxCollider _rayTarget;

        /// <summary>Raised once per press.</summary>
        public event Action Pressed;

        public bool Interactable
        {
            get => _interactable;
            set => _interactable = value;
        }

        public string Label
        {
            get => _label != null ? _label.text : "";
            set { if (_label != null) _label.text = value; }
        }

        /// <summary>Width and height of the front face, in metres.</summary>
        public Vector2 Size
        {
            get => _size;
            set
            {
                _size = value;
                ApplySize();
            }
        }

        /// <summary>True while a tip is within the hover distance or a ray points at the button, and it can be pressed.</summary>
        public bool IsHovered { get; private set; }

        private struct Tip
        {
            public bool Known;
            public string Source;
            public Vector3 World;
            /// <summary>Came in through the front face and has not left yet.</summary>
            public bool Inside;
        }

        private Tip _left;
        private Tip _right;
        private bool _waitingForLeave;
        private bool _raySelected;
        private float _nextPressTime;
        private float _flashUntil;
        private MaterialPropertyBlock _block;

        /// <summary>Connects the parts. Used by the prefab builder.</summary>
        public void SetParts(Transform cap, Renderer capRenderer, Transform basePlate, TMP_Text label)
        {
            _cap = cap;
            _capRenderer = capRenderer;
            _basePlate = basePlate;
            _label = label;
            ApplySize();
        }

        /// <summary>Connects what the rays use. Used by the prefab builder.</summary>
        public void SetRayParts(PointableElement pointable, BoxCollider rayTarget)
        {
            _pointable = pointable;
            _rayTarget = rayTarget;
            ApplySize();
        }

        /// <summary>Presses the button from code, for example in tests. Ignored when not interactable.</summary>
        public void Press()
        {
            if (!_interactable) return;
            _flashUntil = Time.unscaledTime + FlashSeconds;
            // Not an AudioSource on this object: a press often hides the panel, which would cut the sound.
            AudioSource.PlayClipAtPoint(ClickClip(), transform.position, _clickVolume);
            Pressed?.Invoke();
        }

        protected virtual void Awake()
        {
            if (_effectors == null) _effectors = FindAnyObjectByType<TrackedEffectors>();
            if (_effectors == null) Debug.LogWarning("[ReHand] PokeButton: no TrackedEffectors in the scene, so it can't be poked.", this);
            ApplySize();
        }

        protected virtual void OnEnable()
        {
            // A tip that is already inside when the button appears must not press it.
            _left = default;
            _right = default;
            _waitingForLeave = false;
            _raySelected = false;
            if (_pointable != null) _pointable.WhenPointerEventRaised += HandlePointerEvent;
            _flashUntil = 0f;
            IsHovered = false;
            MoveCap(0f);
            Tint();
        }

        protected virtual void OnDisable()
        {
            if (_pointable != null) _pointable.WhenPointerEventRaised -= HandlePointerEvent;
        }

        // The press waits for Update: a listener may hide the button, which must not happen while the ray is still using it.
        private void HandlePointerEvent(PointerEvent evt)
        {
            if (evt.Type == PointerEventType.Select) _raySelected = true;
        }

        protected virtual void Update()
        {
            bool pushed = false;
            float distance = float.PositiveInfinity;
            float depth = 0f;
            if (_effectors != null)
            {
                pushed |= Track(true, ref _left, ref distance, ref depth);
                pushed |= Track(false, ref _right, ref distance, ref depth);
            }

            bool press = ((pushed && !_waitingForLeave) || _raySelected) && _interactable && Time.unscaledTime >= _nextPressTime;
            _raySelected = false;
            if (press)
            {
                _waitingForLeave = true;
                _nextPressTime = Time.unscaledTime + _cooldownSeconds;
            }
            if (!_left.Inside && !_right.Inside) _waitingForLeave = false;

            bool pointedAt = _pointable != null && _pointable.PointsCount > 0;
            IsHovered = _interactable && (distance <= _hoverDistance || pointedAt);
            float travel = 0f;
            if (_interactable) travel = Time.unscaledTime < _flashUntil ? _pressDepth : Mathf.Clamp(depth, 0f, _pressDepth);
            if (_cap != null) MoveCap(Mathf.MoveTowards(_cap.localPosition.z, travel, CapSpeed * Time.unscaledDeltaTime));
            Tint();

            // Last, because a listener may hide or destroy this button.
            if (press) Press();
        }

        /// <summary>Follows one tip. Returns true in the frame it passes the press depth after coming in from the front.</summary>
        private bool Track(bool isLeft, ref Tip tip, ref float nearest, ref float deepest)
        {
            EffectorSample sample = _effectors.GetEffector(isLeft, SessionContext.ActiveMode);
            if (!sample.Valid)
            {
                tip = default;
                return false;
            }

            Vector3 now = ToFace(sample.WorldPosition);
            nearest = Mathf.Min(nearest, DistanceToFace(now));

            bool continuous = tip.Known && tip.Source == sample.Source
                && (sample.WorldPosition - tip.World).sqrMagnitude <= MaxStepMeters * MaxStepMeters;
            // Both positions are measured against where the button is now, so moving the button never presses it.
            Vector3 before = ToFace(tip.World);

            bool inside = false;
            bool pushed = false;
            if (continuous && now.z >= 0f)
            {
                inside = before.z < 0f ? InRectangle(PointAtDepth(before, now, 0f)) : tip.Inside;
                // Checked where the tip passes the press depth, so a quick push in one frame counts too.
                pushed = inside && before.z < _pressDepth && now.z >= _pressDepth
                    && InRectangle(PointAtDepth(before, now, _pressDepth));
                inside = inside && InRectangle(now);
            }
            if (inside) deepest = Mathf.Max(deepest, now.z);

            tip = new Tip { Known = true, Source = sample.Source, World = sample.WorldPosition, Inside = inside };
            return pushed;
        }

        // In metres whatever the scale; z grows from the front face into the button.
        private Vector3 ToFace(Vector3 world) => Quaternion.Inverse(transform.rotation) * (world - transform.position);

        private bool InRectangle(Vector3 p) => Mathf.Abs(p.x) <= _size.x * 0.5f && Mathf.Abs(p.y) <= _size.y * 0.5f;

        private float DistanceToFace(Vector3 p)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(p.x) - _size.x * 0.5f);
            float dy = Mathf.Max(0f, Mathf.Abs(p.y) - _size.y * 0.5f);
            return new Vector3(dx, dy, p.z).magnitude;
        }

        private static Vector3 PointAtDepth(Vector3 from, Vector3 to, float depth) =>
            Vector3.Lerp(from, to, Mathf.InverseLerp(from.z, to.z, depth));

        private void MoveCap(float depth)
        {
            if (_cap != null) _cap.localPosition = new Vector3(0f, 0f, depth);
        }

        private void Tint()
        {
            if (_capRenderer == null) return;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(BaseColorId, !_interactable ? _disabledColor : IsHovered ? _hoverColor : _color);
            _capRenderer.SetPropertyBlock(_block);
        }

        private void ApplySize()
        {
            if (_capRenderer != null)
            {
                _capRenderer.transform.localPosition = new Vector3(0f, 0f, CapThickness * 0.5f);
                _capRenderer.transform.localScale = new Vector3(_size.x, _size.y, CapThickness);
            }
            if (_basePlate != null)
            {
                _basePlate.localPosition = new Vector3(0f, 0f, BasePlateZ);
                _basePlate.localScale = new Vector3(_size.x + 2f * BasePlateMargin, _size.y + 2f * BasePlateMargin, BasePlateThickness);
            }
            if (_rayTarget != null)
            {
                _rayTarget.center = new Vector3(0f, 0f, CapThickness * 0.5f);
                _rayTarget.size = new Vector3(_size.x, _size.y, CapThickness);
            }
            if (_label != null)
                _label.rectTransform.sizeDelta = new Vector2(_size.x - 2f * LabelMargin, _size.y - 2f * LabelMargin);
        }

        private AudioClip ClickClip()
        {
            if (_clickClip != null) return _clickClip;
            if (_generatedClick == null) _generatedClick = FeedbackTones.Click();
            return _generatedClick;
        }
    }
}
