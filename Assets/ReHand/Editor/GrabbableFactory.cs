using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using ReHand.Exercises;
using UnityEditor;
using UnityEngine;

namespace ReHand.EditorTools
{
    /// <summary>Makes objects grabbable with hands and controllers, with the same components and settings as the glass.</summary>
    public static class GrabbableFactory
    {
        /// <summary>
        /// Adds the missing grab components to <paramref name="go"/> and wires them. Safe to call again on the same object.
        /// The object needs a collider, on itself or a child; without one it cannot be grabbed.
        /// </summary>
        public static GraspObject Make(GameObject go)
        {
            if (go.GetComponentInChildren<Collider>(true) == null)
                Debug.LogWarning($"[ReHand] GrabbableFactory: '{go.name}' has no collider, so it can't be grabbed.", go);

            // Kinematic, no gravity: a released object stays put until the exercise moves it.
            var body = GetOrAdd<Rigidbody>(go);
            body.isKinematic = true;
            body.useGravity = false;

            var transformer = GetOrAdd<GrabFreeTransformer>(go);

            var grabbable = GetOrAdd<Grabbable>(go);
            grabbable.InjectOptionalOneGrabTransformer(transformer);
            grabbable.InjectOptionalTwoGrabTransformer(transformer);
            grabbable.InjectOptionalRigidbody(body);
            grabbable.InjectOptionalKinematicWhileSelected(true);
            grabbable.InjectOptionalThrowWhenUnselected(false);

            var handGrab = GetOrAdd<HandGrabInteractable>(go);
            handGrab.InjectRigidbody(body);
            handGrab.InjectOptionalPointableElement(grabbable);

            var controllerGrab = GetOrAdd<GrabInteractable>(go);
            controllerGrab.InjectAllGrabInteractable(body);
            controllerGrab.InjectOptionalPointableElement(grabbable);

            var grasp = GetOrAdd<GraspObject>(go);

            // The Inject methods set fields directly, so tell the Editor (and any prefab instance) about the change.
            foreach (Component c in new Component[] { body, transformer, grabbable, handGrab, controllerGrab, grasp })
            {
                EditorUtility.SetDirty(c);
                if (PrefabUtility.IsPartOfPrefabInstance(c)) PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            }
            return grasp;
        }

        private static T GetOrAdd<T>(GameObject go) where T : Component =>
            go.TryGetComponent(out T existing) ? existing : go.AddComponent<T>();
    }
}
