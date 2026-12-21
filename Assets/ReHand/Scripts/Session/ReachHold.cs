using ReHand.Core;
using UnityEngine;

namespace ReHand.Session
{
    /// <summary>
    /// Measures the reach while the arm is held still: feed it the head and the effector every frame.
    /// All positions are in tracking space, whose origin is on the real floor.
    /// </summary>
    public class ReachHold
    {
        public const float ShortestReach = 0.40f;
        public const float LongestReach = 0.85f;
        /// <summary>From the eyes down to the shoulders.</summary>
        public const float EyesToShoulder = 0.25f;

        private readonly float _holdSeconds;
        private readonly float _minReach;
        private readonly float _stillRadius;

        private bool _holding;
        private Vector3 _anchor;
        private float _seconds;
        private int _samples;
        private float _reachSum;
        private float _headHeightSum;

        /// <param name="holdSeconds">How long the arm must be held still.</param>
        /// <param name="minReach">The hold counts only while the reach is above this.</param>
        /// <param name="stillRadius">How far the effector may move from where the hold started.</param>
        public ReachHold(float holdSeconds, float minReach, float stillRadius)
        {
            _holdSeconds = holdSeconds;
            _minReach = minReach;
            _stillRadius = stillRadius;
        }

        /// <summary>0..1, for the progress shown to the participant.</summary>
        public float Progress => Mathf.Clamp01(_seconds / _holdSeconds);

        public bool IsDone => _seconds >= _holdSeconds;

        /// <summary>The measurement. Only valid once the hold is done.</summary>
        public CalibrationResult Result
        {
            get
            {
                float headHeight = _headHeightSum / _samples;
                return new CalibrationResult
                {
                    armReach = Mathf.Clamp(_reachSum / _samples, ShortestReach, LongestReach),
                    headHeight = headHeight,
                    shoulderHeight = headHeight - EyesToShoulder,
                };
            }
        }

        /// <summary>Adds one frame. Moving, or pulling the arm back, starts the hold again.</summary>
        public void Add(Vector3 head, Vector3 effector, float deltaTime)
        {
            Vector3 toEffector = effector - head;
            toEffector.y = 0f;
            float reach = toEffector.magnitude;
            if (reach <= _minReach)
            {
                Restart();
                return;
            }

            if (!_holding || Vector3.Distance(effector, _anchor) > _stillRadius)
            {
                Restart();
                _holding = true;
                _anchor = effector;
            }
            else
            {
                _seconds += deltaTime;
            }
            _samples++;
            _reachSum += reach;
            _headHeightSum += head.y;
        }

        /// <summary>Call this when the effector is not tracked.</summary>
        public void Restart()
        {
            _holding = false;
            _seconds = 0f;
            _samples = 0;
            _reachSum = 0f;
            _headHeightSum = 0f;
        }
    }
}
