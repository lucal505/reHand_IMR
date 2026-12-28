using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ReHand.Core
{
    // The enums are saved as numbers in session_config.json: don't renumber them.

    public enum AgeGroup
    {
        Under30 = 0,
        From30To49 = 1,
        From50To64 = 2,
        Over65 = 3,
    }

    public enum DominantHand
    {
        Left = 0,
        Right = 1,
    }

    public enum Posture
    {
        Seated = 0,
        Standing = 1,
    }

    /// <summary>Which input mode comes first. Auto decides from the participant ID.</summary>
    public enum OrderOverride
    {
        Auto = 0,
        HandsFirst = 1,
        ControllersFirst = 2,
    }

    public enum Difficulty
    {
        Easy = 0,
        Normal = 1,
        Hard = 2,
    }

    /// <summary>Order of the exercises, and of the scenarios inside the grasp exercise.</summary>
    public enum StepOrder
    {
        Fixed = 0,
        Shuffled = 1,
    }

    /// <summary>How the participant moves between stations.</summary>
    public enum TravelMode
    {
        Teleport = 0,
        Automatic = 1,
    }

    /// <summary>
    /// What the therapist sets up before a session. Saved as JSON in persistentDataPath/session_config.json,
    /// so the field names are the JSON keys.
    /// </summary>
    [Serializable]
    public class SessionConfig
    {
        public string participantId = "1";
        public AgeGroup ageGroup = AgeGroup.Under30;
        public DominantHand dominantHand = DominantHand.Right;
        public TrainedArm trainedArm = TrainedArm.Both;
        public bool hasVrExperience;
        public Posture posture = Posture.Seated;
        public OrderOverride orderOverride = OrderOverride.Auto;
        public Difficulty difficulty = Difficulty.Normal;
        /// <summary>Exercise ids, in the order they are done.</summary>
        public List<string> exercises = new List<string> { "reach", "sort", "grasp" };
        public int repetitions = 10;
        public StepOrder stepOrder = StepOrder.Shuffled;
        public TravelMode travel = TravelMode.Automatic;

        public static string FilePath => Path.Combine(Application.persistentDataPath, "session_config.json");

        /// <summary>
        /// Seed for everything random in the session. Depends only on the participant ID and is the same on every
        /// device and run (string.GetHashCode isn't), so both input-mode blocks get identical layouts.
        /// </summary>
        public int Seed
        {
            get
            {
                // FNV-1a hash
                unchecked
                {
                    uint hash = 2166136261;
                    foreach (char c in TrimmedId)
                    {
                        hash ^= c;
                        hash *= 16777619;
                    }
                    return (int)hash;
                }
            }
        }

        /// <summary>
        /// Input mode of the first block: the override if set, else hands for odd IDs and controllers for even ones.
        /// Only the last character matters ("P12" is even); an ID that doesn't end in a digit starts with hands.
        /// </summary>
        public InputMode FirstMode
        {
            get
            {
                if (orderOverride == OrderOverride.HandsFirst) return InputMode.Hands;
                if (orderOverride == OrderOverride.ControllersFirst) return InputMode.Controllers;

                string id = TrimmedId;
                char last = id.Length > 0 ? id[id.Length - 1] : '1';
                bool even = last >= '0' && last <= '9' && (last - '0') % 2 == 0;
                return even ? InputMode.Controllers : InputMode.Hands;
            }
        }

        private string TrimmedId => (participantId ?? "").Trim();

        /// <summary>Reads the saved config. Returns the defaults if there is none or it can't be read.</summary>
        public static SessionConfig Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return new SessionConfig();
                return JsonUtility.FromJson<SessionConfig>(File.ReadAllText(FilePath)) ?? new SessionConfig();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ReHand] Could not read {FilePath}, using the default config: {e.Message}");
                return new SessionConfig();
            }
        }

        public void Save() => File.WriteAllText(FilePath, JsonUtility.ToJson(this, prettyPrint: true));
    }
}
