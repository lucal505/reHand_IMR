using ReHand.Session;
using UnityEditor;
using UnityEngine;

namespace ReHand.EditorTools
{
    /// <summary>Adds the current state and a skip button to the Inspector, for testing in Play mode.</summary>
    [CustomEditor(typeof(SessionManager))]
    internal class SessionManagerEditor : Editor
    {
        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            var manager = (SessionManager)target;
            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                EditorGUILayout.LabelField("State", manager.CurrentState.ToString());
                if (GUILayout.Button("Skip current step (N)")) manager.SkipStep();
            }
        }
    }
}
