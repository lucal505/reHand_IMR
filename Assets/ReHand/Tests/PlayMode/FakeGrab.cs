using Oculus.Interaction;
using UnityEngine;

namespace ReHand.Tests
{
    /// <summary>Stands in for a hand: sends a Grabbable the pointer events a real interactor would send.</summary>
    public class FakeGrab
    {
        private const int PointerId = 4242;

        private readonly Grabbable _grabbable;
        private Pose _hand;

        public FakeGrab(Grabbable grabbable) => _grabbable = grabbable;

        /// <summary>Grabs it at a point away from the pivot, such as the end of a lever.</summary>
        public void GrabAt(Vector3 point)
        {
            _hand = new Pose(point, _grabbable.transform.rotation);
            Send(PointerEventType.Hover);
            Send(PointerEventType.Select);
        }

        /// <summary>Grabs the object at its pivot, so moving the hand moves the pivot to the same point.</summary>
        public void Grab()
        {
            Transform t = _grabbable.transform;
            _hand = new Pose(t.position, t.rotation);
            Send(PointerEventType.Hover);
            Send(PointerEventType.Select);
        }

        public void MoveTo(Vector3 position)
        {
            _hand.position = position;
            Send(PointerEventType.Move);
        }

        public void Release()
        {
            Send(PointerEventType.Unselect);
            Send(PointerEventType.Unhover);
        }

        private void Send(PointerEventType type) =>
            _grabbable.ProcessPointerEvent(new PointerEvent(PointerId, type, _hand));
    }
}
