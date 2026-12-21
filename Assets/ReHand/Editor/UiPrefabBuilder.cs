using ReHand.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReHand.EditorTools
{
    /// <summary>
    /// Creates the button, panel and fader prefabs. Safe to run again: it adds what is missing and rewires
    /// the parts, and keeps the component values people changed in the Inspector.
    /// </summary>
    public static class UiPrefabBuilder
    {
        private const string PrefabFolder = "Assets/ReHand/Prefabs/UI";

        private const float TitleMeters = 0.03f;
        private const float BodyMeters = 0.02f;
        private const float SmallestLabelMeters = 0.012f;
        private const float FaderDistance = 0.3f;
        // Wide enough to cover both eyes' full view at that distance.
        private const float FaderSize = 2f;

        [MenuItem("ReHand/Build UI Prefabs")]
        public static void Build()
        {
            if (Resources.Load<TMP_Settings>("TMP Settings") == null)
            {
                Debug.LogError("[ReHand] Import the TextMeshPro essentials first: Window > TextMeshPro > Import TMP Essential Resources.");
                return;
            }
            if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder("Assets/ReHand/Prefabs", "UI");

            PokeButton button = PrefabParts.BuildPrefab<PokeButton>(PrefabFolder, "PokeButton", BuildButton);
            PrefabParts.BuildPrefab<VrPanel>(PrefabFolder, "VrPanel", panel => BuildPanel(panel, button));
            ScreenFader fader = PrefabParts.BuildPrefab<ScreenFader>(PrefabFolder, "ScreenFader", BuildFader);
            AssetDatabase.SaveAssets();
            AddFaderToOpenScene(fader);
            Debug.Log($"[ReHand] UI prefabs built in {PrefabFolder}.");
        }

        private static void BuildButton(PokeButton button)
        {
            Transform cap = PrefabParts.Child(button.transform, "Cap");
            Renderer face = PrefabParts.Primitive(cap, "Face", PrimitiveType.Cube, PrefabParts.OpaqueMaterial("M_UiButton", new Color(0.13f, 0.38f, 0.62f)));
            Renderer plate = PrefabParts.Primitive(button.transform, "Base", PrimitiveType.Cube, PrefabParts.OpaqueMaterial("M_UiButtonBase", new Color(0.75f, 0.80f, 0.85f)));

            TMP_Text label = PrefabParts.Text(cap, "Label", BodyMeters, TextAlignmentOptions.Center, FontStyles.Bold);
            label.rectTransform.localPosition = new Vector3(0f, 0f, -0.001f);
            // Long labels shrink instead of leaving the button.
            label.enableAutoSizing = true;
            label.fontSizeMax = BodyMeters * PrefabParts.FontUnitsPerMeter;
            label.fontSizeMin = SmallestLabelMeters * PrefabParts.FontUnitsPerMeter;
            label.text = Texts.Ok;

            button.SetParts(cap, face, plate.transform, label);
        }

        private static void BuildPanel(VrPanel panel, PokeButton buttonPrefab)
        {
            Transform content = PrefabParts.Child(panel.transform, "Content");
            Renderer background = PrefabParts.Primitive(content, "Background", PrimitiveType.Cube, PrefabParts.OpaqueMaterial("M_UiPanel", new Color(0.07f, 0.09f, 0.12f)));
            background.transform.localScale = new Vector3(0.5f, 0.3f, 0.01f);
            TMP_Text title = PrefabParts.Text(content, "Title", TitleMeters, TextAlignmentOptions.Top, FontStyles.Bold);
            TMP_Text body = PrefabParts.Text(content, "Body", BodyMeters, TextAlignmentOptions.Top, FontStyles.Normal);
            Transform row = PrefabParts.Child(content, "Buttons");
            panel.SetParts(content.gameObject, background.transform, title, body, row, buttonPrefab);
        }

        private static void BuildFader(ScreenFader fader)
        {
            Renderer quad = PrefabParts.Primitive(fader.transform, "Quad", PrimitiveType.Quad, FaderMaterial());
            quad.transform.localPosition = new Vector3(0f, 0f, FaderDistance);
            quad.transform.localScale = new Vector3(FaderSize, FaderSize, 1f);
            quad.enabled = false;
            fader.SetQuad(quad);
        }

        /// <summary>Puts the fader under the open scene's CenterEyeAnchor, once. Save the scene afterwards.</summary>
        private static void AddFaderToOpenScene(ScreenFader prefab)
        {
            var rig = Object.FindAnyObjectByType<OVRCameraRig>(FindObjectsInactive.Include);
            if (rig == null || rig.GetComponentInChildren<ScreenFader>(true) != null) return;
            Transform eye = rig.transform.Find("TrackingSpace/CenterEyeAnchor");
            if (eye == null)
            {
                Debug.LogWarning("[ReHand] CenterEyeAnchor not found; add the ScreenFader prefab under it by hand.", rig);
                return;
            }
            PrefabUtility.InstantiatePrefab(prefab.gameObject, eye);
            EditorSceneManager.MarkSceneDirty(rig.gameObject.scene);
            Debug.Log("[ReHand] ScreenFader added to CenterEyeAnchor. Save the scene to keep it.");
        }

        private static Material FaderMaterial()
        {
            Material material = PrefabParts.LoadOrCreateMaterial("M_ScreenFader", out _);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetShaderPassEnabled("DepthOnly", false);
            // After every other transparent object, including panel text.
            material.SetFloat("_QueueOffset", 50f);
            material.renderQueue = (int)RenderQueue.Transparent + 50;
            material.SetColor("_BaseColor", new Color(0f, 0f, 0f, 0f));
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
