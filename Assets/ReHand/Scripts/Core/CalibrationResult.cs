using System;

namespace ReHand.Core
{
    /// <summary>What calibration measured about the participant, in metres.</summary>
    [Serializable]
    public struct CalibrationResult
    {
        /// <summary>Height of the eyes above the floor.</summary>
        public float headHeight;
        /// <summary>Horizontal distance from the head to the fingertip or controller tip, with the arm stretched forward.</summary>
        public float armReach;
        /// <summary>Estimated from the head height.</summary>
        public float shoulderHeight;

        /// <summary>Used until the participant has been calibrated.</summary>
        public static CalibrationResult Default => new CalibrationResult { headHeight = 1.20f, armReach = 0.60f, shoulderHeight = 0.95f };
    }
}
