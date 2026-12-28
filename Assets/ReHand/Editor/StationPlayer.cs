using System.Collections;
using System.Linq;
using ReHand.Core;
using ReHand.Exercises;
using ReHand.Session;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ReHand.EditorTools
{
    /// <summary>
    /// Menu shortcuts to try one exercise: enters Play mode and goes straight to its station, without changing the
    /// start seat in the scene, then starts the exercise. The session itself doesn't run.
    /// </summary>
    [InitializeOnLoad]
    internal static class StationPlayer
    {
        private const string Menu = "ReHand/Play/";
        private const string PendingKey = "ReHand.StationPlayer.Pending";

        static StationPlayer() => EditorApplication.playModeStateChanged += HandlePlayMode;

        [MenuItem(Menu + "Reach exercise (hallway)", priority = 1)]
        private static void PlayReach() => Play("reach");

        [MenuItem(Menu + "Sort exercise (kitchen)", priority = 2)]
        private static void PlaySort() => Play("sort");

        [MenuItem(Menu + "Grasp exercise (dining table and bathroom)", priority = 3)]
        private static void PlayGrasp() => Play("grasp");

        [MenuItem(Menu + "Reach exercise (hallway)", true)]
        [MenuItem(Menu + "Sort exercise (kitchen)", true)]
        [MenuItem(Menu + "Grasp exercise (dining table and bathroom)", true)]
        private static bool CanPlay() => !EditorApplication.isPlayingOrWillChangePlaymode;

        private static void Play(string exerciseId)
        {
            if (Object.FindAnyObjectByType<StationManager>(FindObjectsInactive.Include) == null)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene("Assets/Scenes/house.unity");
            }
            Station station = Object.FindObjectsByType<Station>(FindObjectsInactive.Include)
                .FirstOrDefault(s => s.GetComponentsInChildren<ExerciseBase>(true).Any(e => e.ExerciseId == exerciseId));
            if (station == null)
            {
                Debug.LogWarning($"[ReHand] The open scene has no '{exerciseId}' exercise at any station. Is its branch merged?");
                return;
            }
            SessionState.SetString(PendingKey, exerciseId);
            EditorApplication.EnterPlaymode();
        }

        private static void HandlePlayMode(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredPlayMode) return;
            string exerciseId = SessionState.GetString(PendingKey, "");
            SessionState.EraseString(PendingKey);
            if (exerciseId == "") return;
            var session = Object.FindAnyObjectByType<SessionManager>();
            if (session != null) session.StopSession();
            var stations = Object.FindAnyObjectByType<StationManager>();
            // For this run only: the saved session config stays as it is.
            SessionContext.Config.travel = TravelMode.Automatic;
            stations.StartCoroutine(TravelAndStart(stations, exerciseId));
        }

        private static IEnumerator TravelAndStart(StationManager stations, string exerciseId)
        {
            ExerciseBase exercise = Object.FindObjectsByType<ExerciseBase>(FindObjectsInactive.Include).First(e => e.ExerciseId == exerciseId);
            if (DataLogger.Instance != null) DataLogger.Instance.StartSession();
            yield return stations.GoTo(exercise.GetComponentInParent<Station>(true).Id);
            exercise.StartExercise();
        }
    }
}
