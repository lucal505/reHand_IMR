using System.Collections.Generic;
using System.Linq;
using ReHand.Core;
using ReHand.Exercises;

namespace ReHand.Session
{
    /// <summary>Which exercises are done in a block, in which order, and where.</summary>
    public static class ExerciseSequence
    {
        // Which shuffle it is. Different from the ones inside the exercises.
        private const int ExerciseShuffle = 21;

        // The grasp exercise also visits the bathroom by itself.
        private static readonly Dictionary<string, string> Stations = new Dictionary<string, string>
        {
            { "reach", "hallway" },
            { "sort", "kitchen" },
            { "grasp", "dining_table" },
        };

        /// <summary>The exercise ids in the order they are done. Build it once per session and use it for both blocks.</summary>
        public static List<string> Build(SessionConfig config)
        {
            List<string> ids = config.exercises.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).ToList();
            if (config.stepOrder == StepOrder.Fixed) return ids;
            return SortRounds.Order(config.Seed, 0, ExerciseShuffle, ids.Count).Select(i => ids[i]).ToList();
        }

        /// <summary>The station of an exercise, or null for an unknown exercise.</summary>
        public static string StationOf(string exerciseId) => Stations.TryGetValue(exerciseId, out string station) ? station : null;
    }
}
