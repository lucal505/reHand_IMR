using UnityEngine;

namespace ReHand.Core
{
    /// <summary>Heights the exercises place things at.</summary>
    public enum HeightLevel
    {
        Table = 0,
        Shoulder = 1,
    }

    /// <summary>Places things at a share of the participant's calibrated reach, so every exercise is equally hard for everyone.</summary>
    public static class ReachSpace
    {
        public const float TableHeight = 0.80f;

        /// <param name="seat">Where the participant sits.</param>
        /// <param name="reachFraction">Horizontal distance from the seat as a share of the arm reach; 1 = fully stretched.</param>
        /// <param name="azimuthDegrees">Direction from the seat's forward; right is positive.</param>
        /// <param name="level">Height above the seat's floor.</param>
        /// <returns>A point in world space.</returns>
        public static Vector3 Point(SeatAnchor seat, float reachFraction, float azimuthDegrees, HeightLevel level)
        {
            CalibrationResult calibration = SessionContext.Calibration;
            Pose floor = seat.FloorPose;
            Vector3 direction = floor.rotation * Quaternion.Euler(0f, azimuthDegrees, 0f) * Vector3.forward;
            float height = level == HeightLevel.Table ? TableHeight : calibration.shoulderHeight;
            return floor.position + direction * (reachFraction * calibration.armReach) + Vector3.up * height;
        }
    }
}
