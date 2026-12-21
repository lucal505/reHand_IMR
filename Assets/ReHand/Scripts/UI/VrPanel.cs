using System;
using System.Collections.Generic;
using ReHand.Core;
using TMPro;
using UnityEngine;

namespace ReHand.UI
{
    /// <summary>
    /// A message in front of the user: title, body and a row of buttons. It appears in front of the head
    /// and then stays still. Its height follows the body text and its width follows the number of buttons.
    /// A button does not close the panel by itself; call Hide() in its action if it should.
    /// </summary>
    public class VrPanel : MonoBehaviour
    {
        private const float BackThickness = 0.01f;
        // From the panel's face to the buttons' faces: the whole depth of a button.
        private const float ButtonDepth = 0.018f;
        private const float TextLift = 0.001f;

        [Tooltip("Where the head position comes from. Found in the scene when empty.")]
        [SerializeField] private TrackedEffectors _effectors;

        [Header("Placement")]
        [Tooltip("Horizontal distance from the head, in metres.")]
        [SerializeField, Min(0.1f)] private float _distance = 0.5f;
        [Tooltip("How far the middle of the panel is below eye level, in metres.")]
        [SerializeField] private float _belowEyes = 0.15f;

        [Header("Layout")]
        [Tooltip("Smallest width of the panel, in metres. More buttons make it wider.")]
        [SerializeField, Min(0.1f)] private float _minWidth = 0.5f;
        [Tooltip("Empty border around the content, in metres.")]
        [SerializeField, Min(0f)] private float _margin = 0.025f;
        [Tooltip("Vertical space between title, body and buttons, in metres.")]
        [SerializeField, Min(0f)] private float _spacing = 0.015f;
        [Tooltip("Space between two buttons, in metres.")]
        [SerializeField, Min(0f)] private float _buttonGap = 0.025f;

        [Header("Parts")]
        [Tooltip("Everything visible. Switched on and off by Show and Hide.")]
        [SerializeField] private GameObject _content;
        [Tooltip("The panel's back plate.")]
        [SerializeField] private Transform _background;
        [Tooltip("The title text.")]
        [SerializeField] private TMP_Text _title;
        [Tooltip("The body text.")]
        [SerializeField] private TMP_Text _body;
        [Tooltip("Parent of the buttons.")]
        [SerializeField] private Transform _buttonRow;
        [Tooltip("Prefab used for every button.")]
        [SerializeField] private PokeButton _buttonPrefab;

        // Buttons are reused between calls to Show; the first _actions.Length ones are visible.
        private readonly List<PokeButton> _buttons = new List<PokeButton>();
        private (string label, Action onPressed)[] _actions = Array.Empty<(string, Action)>();

        public bool IsShown { get; private set; }

        /// <summary>Horizontal distance from the head, in metres. Used by the next Show.</summary>
        public float Distance { get => _distance; set => _distance = Mathf.Max(0.1f, value); }

        /// <summary>Connects the parts. Used by the prefab builder.</summary>
        public void SetParts(GameObject content, Transform background, TMP_Text title, TMP_Text body, Transform buttonRow, PokeButton buttonPrefab)
        {
            _content = content;
            _background = background;
            _title = title;
            _body = body;
            _buttonRow = buttonRow;
            _buttonPrefab = buttonPrefab;
        }

        protected virtual void Awake()
        {
            if (_effectors == null) _effectors = FindAnyObjectByType<TrackedEffectors>();
            if (!IsShown) _content.SetActive(false);
        }

        /// <summary>Shows the panel in front of the head, replacing whatever it showed before.</summary>
        public void Show(string title, string body, params (string label, Action onPressed)[] buttons)
        {
            IsShown = true;
            gameObject.SetActive(true);
            _content.SetActive(true);

            _actions = buttons ?? Array.Empty<(string, Action)>();
            _title.text = title ?? "";
            _body.text = body ?? "";
            while (_buttons.Count < _actions.Length) AddButton();
            for (int i = 0; i < _buttons.Count; i++)
            {
                bool used = i < _actions.Length;
                _buttons[i].gameObject.SetActive(used);
                if (used) _buttons[i].Label = _actions[i].label;
            }

            Layout();
            PlaceInFrontOfHead();
        }

        /// <summary>Changes the body text without moving the panel.</summary>
        public void SetBody(string body)
        {
            _body.text = body ?? "";
            Layout();
        }

        public void Hide()
        {
            IsShown = false;
            _content.SetActive(false);
        }

        private void AddButton()
        {
            int index = _buttons.Count;
            PokeButton button = Instantiate(_buttonPrefab, _buttonRow);
            button.name = "Button " + (index + 1);
            button.Pressed += () =>
            {
                if (index < _actions.Length) _actions[index].onPressed?.Invoke();
            };
            _buttons.Add(button);
        }

        private void Layout()
        {
            Vector2 buttonSize = _buttonPrefab.Size;
            int count = _actions.Length;
            float rowWidth = count == 0 ? 0f : count * buttonSize.x + (count - 1) * _buttonGap;
            float width = Mathf.Max(_minWidth, rowWidth + 2f * _margin);
            float textWidth = width - 2f * _margin;

            float titleHeight = TextHeight(_title, textWidth);
            float bodyHeight = TextHeight(_body, textWidth);
            float rowHeight = count == 0 ? 0f : buttonSize.y;

            int blocks = (titleHeight > 0f ? 1 : 0) + (bodyHeight > 0f ? 1 : 0) + (rowHeight > 0f ? 1 : 0);
            float height = 2f * _margin + titleHeight + bodyHeight + rowHeight + Mathf.Max(0, blocks - 1) * _spacing;

            _background.localPosition = new Vector3(0f, 0f, BackThickness * 0.5f);
            _background.localScale = new Vector3(width, height, BackThickness);

            float y = height * 0.5f - _margin;
            y = PlaceText(_title, textWidth, titleHeight, y);
            PlaceText(_body, textWidth, bodyHeight, y);

            _buttonRow.localPosition = new Vector3(0f, -height * 0.5f + _margin + rowHeight * 0.5f, -ButtonDepth);
            for (int i = 0; i < count; i++)
                _buttons[i].transform.localPosition = new Vector3((i - (count - 1) * 0.5f) * (buttonSize.x + _buttonGap), 0f, 0f);
        }

        private static float TextHeight(TMP_Text text, float width) =>
            string.IsNullOrEmpty(text.text) ? 0f : text.GetPreferredValues(text.text, width, 0f).y;

        /// <summary>Returns the top of the next block.</summary>
        private float PlaceText(TMP_Text text, float width, float height, float top)
        {
            text.rectTransform.sizeDelta = new Vector2(width, height);
            text.rectTransform.localPosition = new Vector3(0f, top - height * 0.5f, -TextLift);
            return height > 0f ? top - height - _spacing : top;
        }

        private void PlaceInFrontOfHead()
        {
            Transform head = _effectors != null ? _effectors.Head : null;
            if (head == null && Camera.main != null) head = Camera.main.transform;
            if (head == null)
            {
                Debug.LogWarning("[ReHand] VrPanel: no head found, so the panel stays where it is.", this);
                return;
            }

            // Only the direction the user faces, so looking down doesn't put the panel in their lap.
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(head.forward.y < 0f ? head.up : -head.up, Vector3.up);

            Vector3 position = head.position + forward.normalized * _distance + Vector3.down * _belowEyes;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(position - head.position, Vector3.up));
        }
    }
}
