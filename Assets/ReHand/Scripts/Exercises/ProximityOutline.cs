using System;
using ReHand.Core;
using UnityEngine;

namespace ReHand.Exercises
{
    /// <summary>An outline around an object that brightens when a fingertip or controller tip comes close.</summary>
    public class ProximityOutline : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("Where the finger and controller tips come from. Found in the scene when empty.")]
        [SerializeField] private TrackedEffectors _effectors;
        [Tooltip("The outline: slightly larger copies of the object's parts.")]
        [SerializeField] private Renderer[] _outlines = Array.Empty<Renderer>();
        [Tooltip("The distance to a tip is measured to this collider.")]
        [SerializeField] private Collider _collider;
        [Tooltip("It brightens when a tip is this close, in metres.")]
        [SerializeField, Min(0.01f)] private float _nearDistance = 0.10f;
        [Tooltip("Colour while nothing is close.")]
        [SerializeField] private Color _restColor = new Color(0.20f, 0.45f, 0.70f, 0.35f);
        [Tooltip("Colour while a tip is close.")]
        [SerializeField] private Color _nearColor = new Color(0.45f, 0.95f, 1f, 1f);

        public bool IsBright { get; private set; }

        private MaterialPropertyBlock _block;

        /// <summary>Sets the parts. Used by the prefab builder and tests.</summary>
        public void SetParts(Renderer[] outlines, Collider measuredCollider)
        {
            _outlines = outlines;
            _collider = measuredCollider;
        }

        protected virtual void Awake()
        {
            if (_effectors == null) _effectors = FindAnyObjectByType<TrackedEffectors>();
        }

        protected virtual void OnEnable() => SetBright(false);

        protected virtual void Update()
        {
            bool bright = IsNear(true) || IsNear(false);
            if (bright != IsBright) SetBright(bright);
        }

        private bool IsNear(bool isLeft)
        {
            if (_effectors == null || _collider == null) return false;
            EffectorSample tip = _effectors.GetEffector(isLeft, SessionContext.ActiveMode);
            return tip.Valid && Vector3.Distance(_collider.ClosestPoint(tip.WorldPosition), tip.WorldPosition) <= _nearDistance;
        }

        private void SetBright(bool bright)
        {
            IsBright = bright;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(BaseColorId, bright ? _nearColor : _restColor);
            foreach (Renderer outline in _outlines) outline.SetPropertyBlock(_block);
        }
    }
}
