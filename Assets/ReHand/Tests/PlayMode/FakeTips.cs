using System;
using Oculus.Interaction.Input;
using UnityEngine;

namespace ReHand.Tests
{
    /// <summary>A hand that only has an index fingertip.</summary>
    public class FakeHand : IHand
    {
        public Vector3 Tip;
        public bool Tracked = true;

        public Handedness Handedness => Handedness.Right;
        public bool IsConnected => Tracked;
        public bool IsHighConfidence => Tracked;
        public bool IsDominantHand => true;
        public float Scale => 1f;
        public bool IsPointerPoseValid => false;
        public bool IsTrackedDataValid => Tracked;
        public int CurrentDataVersion => 0;
        public event Action WhenHandUpdated { add { } remove { } }

        public bool GetJointPose(HandJointId handJointId, out Pose pose)
        {
            pose = new Pose(Tip, Quaternion.identity);
            return Tracked && handJointId == HandJointId.HandIndexTip;
        }

        public bool GetFingerIsPinching(HandFinger finger) => false;
        public bool GetIndexFingerIsPinching() => false;
        public bool GetFingerIsHighConfidence(HandFinger finger) => Tracked;
        public float GetFingerPinchStrength(HandFinger finger) => 0f;
        public bool GetPointerPose(out Pose pose) => None(out pose);
        public bool GetJointPoseLocal(HandJointId handJointId, out Pose pose) => None(out pose);
        public bool GetJointPoseFromWrist(HandJointId handJointId, out Pose pose) => None(out pose);
        public bool GetPalmPoseLocal(out Pose pose) => None(out pose);
        public bool GetRootPose(out Pose pose) => None(out pose);
        public bool GetJointPosesLocal(out ReadOnlyHandJointPoses poses) => None(out poses);
        public bool GetJointPosesFromWrist(out ReadOnlyHandJointPoses poses) => None(out poses);

        private static bool None<T>(out T value)
        {
            value = default;
            return false;
        }
    }

    /// <summary>A controller that only has a pose.</summary>
    public class FakeController : IController
    {
        public Pose Pose = Pose.identity;

        public Handedness Handedness => Handedness.Right;
        public float Scale => 1f;
        public bool IsConnected => true;
        public bool IsPoseValid => true;
        public ControllerInput ControllerInput => default;
        public event Action WhenUpdated { add { } remove { } }

        public bool TryGetPose(out Pose pose)
        {
            pose = Pose;
            return true;
        }

        public bool TryGetPointerPose(out Pose pose) => TryGetPose(out pose);
        public bool IsButtonUsageAnyActive(ControllerButtonUsage buttonUsage) => false;
        public bool IsButtonUsageAllActive(ControllerButtonUsage buttonUsage) => false;
    }
}
