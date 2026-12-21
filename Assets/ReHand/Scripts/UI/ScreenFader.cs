using System.Collections;
using UnityEngine;

namespace ReHand.UI
{
    /// <summary>
    /// Fades the view to black and back with a quad in front of the eyes. Lives under CenterEyeAnchor.
    /// Use it from a coroutine: <c>yield return fader.FadeOut();</c>. The view stays black until FadeIn.
    /// If a new fade starts during another one, the new one wins.
    /// </summary>
    public class ScreenFader : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("The quad in front of the eyes.")]
        [SerializeField] private Renderer _quad;
        [Tooltip("Colour of the faded view. Its alpha is ignored.")]
        [SerializeField] private Color _color = Color.black;

        /// <summary>0 = clear view, 1 = fully faded.</summary>
        public float Alpha { get; private set; }

        private MaterialPropertyBlock _block;
        private int _fadeId;

        /// <summary>Connects the quad. Used by the prefab builder.</summary>
        public void SetQuad(Renderer quad) => _quad = quad;

        protected virtual void Awake() => SetAlpha(Alpha);

        public IEnumerator FadeOut(float seconds = 0.25f) => FadeTo(1f, seconds);

        public IEnumerator FadeIn(float seconds = 0.25f) => FadeTo(0f, seconds);

        private IEnumerator FadeTo(float target, float seconds)
        {
            int id = ++_fadeId;
            float start = Alpha;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                SetAlpha(Mathf.Lerp(start, target, t / seconds));
                yield return null;
                if (id != _fadeId) yield break;
            }
            SetAlpha(target);
        }

        private void SetAlpha(float alpha)
        {
            Alpha = alpha;
            if (_quad == null) return;
            // Off when clear: a full-screen transparent quad is expensive on Quest.
            _quad.enabled = alpha > 0f;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(BaseColorId, new Color(_color.r, _color.g, _color.b, alpha));
            _quad.SetPropertyBlock(_block);
        }
    }
}
