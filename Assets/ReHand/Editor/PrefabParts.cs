using System;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ReHand.EditorTools
{
    /// <summary>Helpers for the prefab builders. All of them reuse what already exists, so builders can run again.</summary>
    internal static class PrefabParts
    {
        private const string MaterialFolder = "Assets/ReHand/Materials";
        // A 3D TextMeshPro text of size 10 is 1 m tall.
        public const float FontUnitsPerMeter = 10f;

        public static T BuildPrefab<T>(string folder, string name, Action<T> build) where T : Component
        {
            string path = $"{folder}/{name}.prefab";
            bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
            GameObject root = exists ? PrefabUtility.LoadPrefabContents(path) : new GameObject(name);
            try
            {
                build(GetOrAdd<T>(root));
                return PrefabUtility.SaveAsPrefabAsset(root, path).GetComponent<T>();
            }
            finally
            {
                if (exists) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }
        }

        public static T GetOrAdd<T>(GameObject go) where T : Component =>
            go.TryGetComponent(out T existing) ? existing : go.AddComponent<T>();

        public static Transform Child(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child != null) return child;
            child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        public static Renderer Primitive(Transform parent, string name, PrimitiveType type, Material material)
        {
            Transform child = parent.Find(name);
            if (child == null)
            {
                child = GameObject.CreatePrimitive(type).transform;
                child.name = name;
                child.SetParent(parent, false);
                // Presses are measured from the tip position, not with physics.
                Object.DestroyImmediate(child.GetComponent<Collider>());
            }
            var renderer = child.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        public static TMP_Text Text(Transform parent, string name, float meters, TextAlignmentOptions alignment, FontStyles style)
        {
            Transform child = parent.Find(name);
            if (child == null)
            {
                child = new GameObject(name, typeof(RectTransform)).transform;
                child.SetParent(parent, false);
            }
            var text = GetOrAdd<TextMeshPro>(child.gameObject);
            text.fontSize = meters * FontUnitsPerMeter;
            text.alignment = alignment;
            text.fontStyle = style;
            text.color = Color.white;
            text.textWrappingMode = TextWrappingModes.Normal;
            return text;
        }

        public static Material OpaqueMaterial(string name, Color color)
        {
            Material material = LoadOrCreateMaterial(name, out bool created);
            if (created) material.SetColor("_BaseColor", color);
            return material;
        }

        /// <param name="queueOffset">-50 to 50: higher is drawn later, over the others.</param>
        public static Material TransparentMaterial(string name, Color color, int queueOffset)
        {
            Material material = LoadOrCreateMaterial(name, out bool created);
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
            material.SetFloat("_QueueOffset", queueOffset);
            material.renderQueue = (int)RenderQueue.Transparent + queueOffset;
            if (created) material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material LoadOrCreateMaterial(string name, out bool created)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            created = material == null;
            if (!created) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
