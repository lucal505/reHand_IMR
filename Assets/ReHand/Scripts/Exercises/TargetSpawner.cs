using System;
using System.Collections.Generic;
using ReHand.Core;
using UnityEngine;

namespace ReHand.Exercises
{
    /// <summary>How far away a reach target is, compared with the participant's own reach.</summary>
    public enum ReachDistance
    {
        Near = 0,
        Medium = 1,
        Far = 2,
    }

    /// <summary>One reach: which object, how far away and in which direction.</summary>
    [Serializable]
    public struct ReachPlacement
    {
        public ReachDistance Distance;
        /// <summary>Share of the arm reach.</summary>
        public float ReachFraction;
        /// <summary>Degrees from straight ahead; right is positive.</summary>
        public float Azimuth;
        /// <summary>Which of the objects to touch.</summary>
        public int TargetIndex;
    }

    /// <summary>
    /// Decides which object to reach for, and from where. The objects are part of the house and stay where they are,
    /// so the seat is what moves: PoseFor gives the spot from which the object is at the wanted distance and direction.
    /// The order depends only on the seed, so a participant gets the same list in both input-mode blocks.
    /// </summary>
    public class TargetSpawner : MonoBehaviour
    {
        [Tooltip("Near, medium and far on Easy, as a share of the participant's reach.")]
        [SerializeField] private Vector3 _easyFractions = new Vector3(0.45f, 0.60f, 0.75f);
        [Tooltip("Near, medium and far on Normal, as a share of the participant's reach.")]
        [SerializeField] private Vector3 _normalFractions = new Vector3(0.50f, 0.75f, 0.95f);
        [Tooltip("Near, medium and far on Hard, as a share of the participant's reach.")]
        [SerializeField] private Vector3 _hardFractions = new Vector3(0.60f, 0.80f, 1.00f);
        [Tooltip("Directions of the object from straight ahead, in degrees. Right is positive.")]
        [SerializeField] private float[] _azimuths = { -60f, -30f, 0f, 30f, 60f };
        [Tooltip("Repetitions in a row at the same object, so the participant doesn't change rooms every time.")]
        [SerializeField, Min(1)] private int _repetitionsPerVisit = 2;

        /// <summary>
        /// The reaches in the order they are used: every distance in every direction, twice. The distances take turns
        /// (near, medium, far, near…), so also a short exercise covers them evenly.
        /// </summary>
        public List<ReachPlacement> BuildList(int seed, Difficulty difficulty, int targetCount)
        {
            const int rounds = 2;
            // System.Random gives the same numbers for a seed on every device.
            var random = new System.Random(seed);
            Vector3 fractions = difficulty == Difficulty.Easy ? _easyFractions
                : difficulty == Difficulty.Hard ? _hardFractions : _normalFractions;

            var azimuths = new List<float>[3];
            for (int d = 0; d < azimuths.Length; d++)
            {
                azimuths[d] = new List<float>();
                for (int round = 0; round < rounds; round++) azimuths[d].AddRange(_azimuths);
                Shuffle(azimuths[d], random);
            }

            var targets = new List<int>();
            for (int i = 0; i < targetCount; i++) targets.Add(i);
            Shuffle(targets, random);

            var list = new List<ReachPlacement>();
            for (int i = 0; i < azimuths[0].Count * 3; i++)
            {
                int d = i % 3;
                list.Add(new ReachPlacement
                {
                    Distance = (ReachDistance)d,
                    ReachFraction = fractions[d],
                    Azimuth = azimuths[d][i / 3],
                    TargetIndex = targetCount > 0 ? targets[i / _repetitionsPerVisit % targetCount] : 0,
                });
            }
            return list;
        }

        /// <summary>
        /// Where to sit for a reach: straight in front of the object, at the wanted share of the participant's reach,
        /// turned so that the object is in the wanted direction.
        /// </summary>
        /// <param name="touch">Centre of the part to touch, with forward pointing at the participant.</param>
        public static Pose SeatPoseFor(in Pose touch, float floorHeight, in ReachPlacement placement)
        {
            Vector3 front = Vector3.ProjectOnPlane(touch.rotation * Vector3.forward, Vector3.up).normalized;
            Vector3 position = touch.position + front * (placement.ReachFraction * SessionContext.Calibration.armReach);
            position.y = floorHeight;
            return new Pose(position, Quaternion.LookRotation(-front) * Quaternion.Euler(0f, -placement.Azimuth, 0f));
        }

        private static void Shuffle<T>(List<T> list, System.Random random)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
