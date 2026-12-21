using System;
using Oculus.Interaction;
using TMPro;
using UnityEngine;

namespace ReHand.Core
{
    /// <summary>
    /// A glowing disc the participant points at to travel. The rig's hand and controller rays select it:
    /// a pinch and a trigger press both arrive as the same Select event.
    /// </summary>
    public class StationMarker : MonoBehaviour
    {
        // The sign keeps the same apparent size: it is full size at this distance and smaller when closer.
        private const float FullSizeDistance = 1.5f;
        private const float LowestSign = 0.2f;
        private const float HighestSign = 0.6f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("Receives the pointer events of the rays.")]
        [SerializeField] private PointableElement _pointable;
        [Tooltip("The disc on the floor.")]
        [SerializeField] private Renderer _disc;
        [Tooltip("Holds the text and its back plate.")]
        [SerializeField] private Transform _sign;
        [Tooltip("The text above the disc.")]
        [SerializeField] private TMP_Text _label;
        [Tooltip("Normal colour.")]
        [SerializeField] private Color _color = new Color(0.10f, 0.65f, 0.85f);
        [Tooltip("Colour while a ray points at the marker.")]
        [SerializeField] private Color _hoverColor = new Color(0.60f, 1f, 1f);

        /// <summary>Raised when the participant pinches or pulls the trigger while pointing at the marker.</summary>
        public event Action Selected;

        public bool IsShown => gameObject.activeSelf;
        public bool IsHovered { get; private set; }

        private MaterialPropertyBlock _block;

        /// <summary>Connects the parts. Used by the prefab builder.</summary>
        public void SetParts(PointableElement pointable, Renderer disc, Transform sign, TMP_Text label)
        {
            _pointable = pointable;
            _disc = disc;
            _sign = sign;
            _label = label;
        }

        /// <summary>Shows the marker at a point, with its sign turned towards the viewer's eyes.</summary>
        public void Show(Vector3 position, Vector3 eye, string text)
        {
            Vector3 away = Vector3.ProjectOnPlane(position - eye, Vector3.up);
            if (away.sqrMagnitude < 1e-6f) away = Vector3.forward;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(away, Vector3.up));
            if (_label != null) _label.text = text;
            PlaceSign(eye, away.magnitude);
            gameObject.SetActive(true);
        }

        /// <summary>Raises the sign until nothing on the table hides it.</summary>
        private void PlaceSign(Vector3 eye, float distance)
        {
            if (_sign == null || _label == null) return;
            float scale = Mathf.Clamp(distance / FullSizeDistance, 0.4f, 1f);
            _sign.localScale = Vector3.one * scale;
            Vector3 halfWidth = transform.right * (_label.rectTransform.sizeDelta.x * 0.5f * scale);

            float height = LowestSign;
            for (float h = LowestSign; h <= HighestSign; h += 0.05f)
            {
                Vector3 centre = transform.position + Vector3.up * h;
                if (IsHidden(eye, centre) || IsHidden(eye, centre - halfWidth) || IsHidden(eye, centre + halfWidth)) continue;
                height = h;
                break;
            }
            _sign.localPosition = Vector3.up * height;
        }

        private static bool IsHidden(Vector3 eye, Vector3 point) =>
            Physics.Linecast(eye, point, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        /// <summary>Don't call this from a Selected handler: the ray is still using the marker. Wait a frame.</summary>
        public void Hide() => gameObject.SetActive(false);

        protected virtual void OnEnable()
        {
            if (_pointable != null) _pointable.WhenPointerEventRaised += HandlePointerEvent;
            IsHovered = false;
            Tint();
        }

        protected virtual void OnDisable()
        {
            if (_pointable != null) _pointable.WhenPointerEventRaised -= HandlePointerEvent;
        }

        private void HandlePointerEvent(PointerEvent evt)
        {
            IsHovered = _pointable.PointsCount > 0;
            Tint();
            if (evt.Type == PointerEventType.Select) Selected?.Invoke();
        }

        private void Tint()
        {
            if (_disc == null) return;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(BaseColorId, IsHovered ? _hoverColor : _color);
            _disc.SetPropertyBlock(_block);
        }
    }
}
