# ReHand: project rules

## Versions
- Unity 6000.6.4f1, Meta XR SDK v209, URP, Quest 2. Never change package versions.
- Unity 6.6 makes `GetInstanceID()` and `FindObjectsSortMode` errors: avoid both.

## Code
- Code goes in `Assets/ReHand/Scripts/{Core,Exercises,UI,Session}`, in the namespaces `ReHand.Core`, `ReHand.Exercises`, `ReHand.UI` and `ReHand.Session`.
- Serialized fields are private with a tooltip. Numbers people may tune are in the Inspector.
- Read fingertip and controller positions only through `TrackedEffectors`.
- Log only through `DataLogger`.
- Session state lives in `SessionContext`.
- Anything random is seeded from the participant ID, so both input-mode blocks are identical.

## Scenes and prefabs
- Each feature is a prefab in `Assets/ReHand/Prefabs`, created by an idempotent Editor menu command "ReHand/Build ..." in `Assets/ReHand/Editor`. `house.unity` only holds instances of those prefabs.
- Edit scenes and prefabs through the Unity Editor, never by hand-editing YAML. Commit every `.meta` file.
- Don't use the Interaction SDK wizards (internal). Add the runtime components in code with their `Inject...` methods.

## Testing
- Test on Windows with the Meta XR Simulator. On Linux, Play mode logs missing Meta plugins; that is expected.
