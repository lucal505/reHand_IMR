using System;
using TMPro;
using UnityEngine;

namespace ReHand.UI
{
    /// <summary>
    /// A short text that floats above an object and faces the participant. While the object is held the text stays
    /// where it was, so it never gets in front of the eyes.
    /// </summary>
    public class FloatingLabel : MonoBehaviour
    {
        [Tooltip("Everything visible. Switched on and off by Show and Hide.")]
        [SerializeField] private GameObject _content;
        [Tooltip("The text.")]
        [SerializeField] private TMP_Text _text;
        [Tooltip("Height above the object, in metres.")]
        [SerializeField, Min(0f)] private float _height = 0.25f;
        [Tooltip("The participant's head. Found on the OVRCameraRig when empty.")]
        [SerializeField] private Transform _head;

        public string Text => _text.text;
        public bool IsShown => _content.activeSelf;

        private Transform _target;
        private Func<bool> _isHeld;

        /// <summary>Connects the parts. Used by the prefab builder.</summary>
        public void SetParts(GameObject content, TMP_Text text)
        {
            _content = content;
            _text = text;
        }

        protected virtual void Awake()
        {
            if (_head != null) return;
            var rig = FindAnyObjectByType<OVRCameraRig>();
            if (rig != null) _head = rig.centerEyeAnchor;
        }

        /// <param name="isHeld">Tells whether the target is in the hand.</param>
        public void Show(Transform target, string text, Func<bool> isHeld)
        {
            _target = target;
            _isHeld = isHeld;
            _text.text = text;
            _content.SetActive(true);
            transform.position = target.position + Vector3.up * _height;
            FaceHead();
        }

        public void Hide()
        {
            _target = null;
            _content.SetActive(false);
        }

        protected virtual void LateUpdate()
        {
            if (_target == null) return;
            if (!_isHeld())
            {
                Vector3 above = _target.position + Vector3.up * _height;
                transform.position = Vector3.Lerp(transform.position, above, 1f - Mathf.Exp(-6f * Time.deltaTime));
            }
            FaceHead();
        }

        private void FaceHead()
        {
            if (_head == null) return;
            Vector3 away = Vector3.ProjectOnPlane(transform.position - _head.position, Vector3.up);
            if (away.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(away, Vector3.up);
        }
    }
}
