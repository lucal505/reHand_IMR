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
        public static GraspObject Make(GameObject go) => Make<GrabFreeTransformer>(go);

        /// <summary>The same for something that only turns around its own vertical axis. TurnHandle sets the limits.</summary>
        public static GraspObject MakeTurning(GameObject go) => Make<OneGrabRotateTransformer>(go);

        private static GraspObject Make<T>(GameObject go) where T : Component, ITransformer
        {
            if (go.GetComponentInChildren<Collider>(true) == null)
                Debug.LogWarning($"[ReHand] GrabbableFactory: '{go.name}' has no collider, so it can't be grabbed.", go);

            // Kinematic, no gravity: a released object stays put until the exercise moves it.
            var body = GetOrAdd<Rigidbody>(go);
            body.isKinematic = true;
            body.useGravity = false;

            var transformer = GetOrAdd<T>(go);

            var grabbable = GetOrAdd<Grabbable>(go);
            grabbable.InjectOptionalOneGrabTransformer(transformer);
            grabbable.InjectOptionalTwoGrabTransformer(transformer is OneGrabRotateTransformer ? null : transformer);
            grabbable.InjectOptionalRigidbody(body);
            grabbable.InjectOptionalKinematicWhileSelected(true);
            grabbable.InjectOptionalThrowWhenUnselected(false);
            // A second hand would restart the turning.
            if (transformer is OneGrabRotateTransformer) grabbable.MaxGrabPoints = 1;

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

        private static C GetOrAdd<C>(GameObject go) where C : Component =>
            go.TryGetComponent(out C existing) ? existing : go.AddComponent<C>();
    }
}
