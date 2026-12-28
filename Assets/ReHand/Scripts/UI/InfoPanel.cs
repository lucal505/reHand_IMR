using TMPro;
using UnityEngine;

namespace ReHand.UI
{
    /// <summary>A sign that stays in one place and explains the current exercise.</summary>
    public class InfoPanel : MonoBehaviour
    {
        [Tooltip("Everything visible. Switched on and off by Show and Hide.")]
        [SerializeField] private GameObject _content;
        [Tooltip("The title text.")]
        [SerializeField] private TMP_Text _title;
        [Tooltip("The body text.")]
        [SerializeField] private TMP_Text _body;

        public string Title => _title.text;
        public string Body => _body.text;
        public bool IsShown => _content.activeSelf;

        /// <summary>Connects the parts. Used by the prefab builder.</summary>
        public void SetParts(GameObject content, TMP_Text title, TMP_Text body)
        {
            _content = content;
            _title = title;
            _body = body;
        }

        public void Show(string title, string body)
        {
            _title.text = title;
            _body.text = body;
            _content.SetActive(true);
        }

        public void Hide() => _content.SetActive(false);
    }
}
