**Hands vs. Controllers in Upper-Limb Rehabilitation** — a Meta Quest 2 VR app that runs the same upper-limb rehabilitation exercises once with bare hands (hand tracking) and once with controllers, in counterbalanced order, and compares accuracy, movement smoothness, repetitions, SUS score and user preference.

The exercises are everyday activities in a virtual house: reaching for a door handle or a cabinet in the hallway, putting plates and glasses away in the kitchen, and picking up a glass of water to drink from it at the dining table. The user teleports between these stations.

📄 **Modules and user stories:** [main_modules.md](main_modules.md)

📄 **State of the Art document:** [Upper-limb rehab - State of The Art](https://docs.google.com/document/d/1BBVZG78lDgmgTwESydYuQSKIa57uikb0M7RVBRZt4mA/edit?usp=sharing)

**Team:** `Pirvan Ana-Maria` · `Leonte Luca` · `Zuzu Laura-Ioana` · `Tofan Anastasia Maria`

---

## Component diagram

```mermaid
flowchart TB
    subgraph Device["Meta Quest 2"]
        HT["Hand Tracking"]
        CT["Touch Controllers"]
    end

    subgraph Unity["Unity app"]
        SM["SessionManager<br/>(session flow / state machine)"]
        CB["CounterbalanceManager<br/>"]
        CAL["CalibrationManager<br/>(height, arm length)"]
        IM["InputModeManager<br/>(hands ↔ controllers)"]
        ST["StationManager<br/>(teleport between house stations)"]

        subgraph Exercises["Exercise modules"]
            EB["ExerciseBase"]
            GR["GraspExercise<br/>(grasp and drink)"]
            SO["SortExercise<br/>(tidy the kitchen)"]
            RE["ReachExercise<br/>(door handle, cabinet…)"]
        end

        TS["TargetSpawner"]
        FB["FeedbackManager<br/>(audio, score)"]
        Q["QuestionnaireUI<br/>(SUS)"]
        RS["ResultsScreen"]
        DL["DataLogger"]
    end

    HT --> IM
    CT --> IM
    SM --> CB
    SM --> CAL
    SM --> IM
    SM --> ST
    IM --> ST
    ST --> DL
    SM --> Exercises
    SM --> Q
    SM --> RS
    IM --> Exercises
    CAL --> TS
    TS --> RE
    EB --- GR
    EB --- SO
    EB --- RE
    Exercises --> FB
    Exercises --> DL
    Q --> DL
```

## Main components

| Component | Responsibility |
| --- | --- |
| **SessionManager** | Drives the whole session: calibration → mode 1 (stations: hallway, kitchen, dining table) → mode 2 → preference → results → exit. Implemented as a simple state machine. |
| **CounterbalanceManager** | Assigns each participant to group A (hands first) or B (controllers first) so order effects cancel out. |
| **CalibrationManager** | Measures the participant's height and arm length at the start, so handles, cabinets and objects are placed at relative distances at every station. |
| **InputModeManager** | Switches between hand tracking and controllers at runtime by enabling/disabling the matching Meta XR Interaction SDK interactors. |
| **StationManager** | Holds the house stations (hallway, kitchen, dining table). Enables only the next station's teleport hotspot (Interaction SDK teleport: point + pinch with hands, thumbstick with controllers), fades during the jump, makes the user arrive facing the station, and supports automatic travel set by the therapist. Teleport time is logged separately and not counted as exercise time. |
| **ExerciseBase** | Shared logic for all exercises: start/stop, repetition counting, timing, sending events to the logger and feedback. |
| **GraspExercise** | Dining table: pick up everyday objects (glass of water, mug, bottle, fruit, tea box) and place them on a marked spot; the drinking task is done when the glass is held at the mouth for 1 s and put back on the coaster. |
| **SortExercise** | Kitchen: put plates, glasses, mugs and cutlery away in their usual places (plate rack, glass cabinet, shelf, cutlery pot), following the rule on the panel. |
| **ReachExercise** | Hallway and kitchen: touch everyday targets (door handle, light switch, drawer and wall-cabinet handles, shelf item) at three distances, five directions and two heights; uses **TargetSpawner** to position them from calibration data. |
| **FeedbackManager** | Sound and score on every successful repetition. |
| **QuestionnaireUI** | In-VR SUS questionnaire after each mode. |
| **DataLogger** | Records hand/controller position each frame and every exercise event (station, object, accuracy = distance to target, time per repetition, repetitions), teleport and tracking-loss events, plus SUS answers. |
| **ResultsScreen** | Shows a summary of both modes at the end of the session. |
| **Analysis scripts** (Python) | Compute movement smoothness (SPARC / normalized jerk) from trajectories and compare the two modes. |

---

## Testing

There are three ways to try the app: the **Meta XR Simulator** (no headset, keyboard and mouse), **Quest Link** (real headset, still pressing Play in Unity), and **Play Mode tests**. The scene (`Assets/Scenes/house.unity`) is the same in all three; you only switch where Unity sends the image.

> Keep the project **outside OneDrive/Dropbox/Google Drive** folders. Syncing a Unity project and its `.git` folder can lock, roll back or delete files.

### The glass exercise (what you are testing)

At the dining table there is a glass of water on a coaster (`Stations/GlassExercise`, script `GlassDrinkExercise`). One repetition is:

1. pick up the glass,
2. bring it to your mouth and hold it there for 1 second: a sip sound plays, the water level drops and the ring around the coaster turns **green**,
3. put it back on the coaster and let go: it snaps into place, a chime plays and the repetition is logged as a success.

If you let go of the glass anywhere else, it jumps back onto the coaster full again and the **same** repetition continues (logged as `glass_dropped`). If a repetition takes longer than 30 s it is a **miss** (low tone, the glass returns). There are 10 repetitions with a 1.5 s pause between them. These numbers are in the Inspector of `GlassExercise`. If the glass or coaster is ever missing or misplaced, run **ReHand → Build Glass Exercise** to rebuild it.

### Meta XR Simulator (no headset)

**Install (once).** Meta's SDK installs it. In Unity open **Edit → Project Settings → Meta XR**. If the Project Setup Tool lists *"Newest Meta XR Simulator not installed"*, click **Fix**: it downloads `meta_xr_simulator.msi` to your Downloads folder. Run it. You can also download it from <https://developers.meta.com/horizon/downloads/package/meta-xr-simulator-windows>. Do **not** add a `com.meta.xr.simulator` package to the project.

**Start.**
1. Open `Assets/Scenes/house.unity`.
2. Turn the simulator on: click the Meta XR Simulator icon next to the Play button, or **Window → Meta → Meta XR Simulator → Activate**. The console prints *"Meta XR Simulator is activated"*.
3. Press **Play** in Unity. The *Meta XR Simulator* window opens and shows the house from the dining-table seat. If it says *"No frames received from the OpenXR application"*, click once in Unity's Game view. (*Run In Background* is on in Player settings so that Unity keeps running while the simulator window has focus; without it the two wait for each other and Unity freezes.)
4. Click inside the simulator window and play from there. Stop with Play in Unity; the simulator window can stay open between runs.

The toggle at the top of the simulator window may say *"XR Simulator runtime disabled"* while it works: Unity switches the runtime only for the Editor, and the toggle shows the system-wide setting. Leave it alone.

**Controls** (simulator defaults. The full list, and the place to change any key, is the simulator's **Input bindings** panel in its left-hand menu):

| Action | Keys |
| --- | --- |
| Move (walk) | `W` `A` `S` `D` |
| Look around | hold **right mouse button** and move the mouse |
| Turn | arrow keys |
| Move the controller forward / back | **scroll wheel** |
| Move the controller up / down / sideways | **hold the scroll wheel** and move the mouse |
| Grab the glass (grip button) | **double-click the scroll wheel**: the grip stays held |
| Release the glass | **double-click the scroll wheel** again |
| Bring the glass to the mouth | while holding it, scroll back toward you and raise it to face height (hold the scroll wheel and move the mouse up) until the sip sound plays and the ring turns green (about 1 s) |
| Put the glass back | move the controller over the coaster (scroll forward, hold the wheel and move down) and release |
| Hands instead of controllers | in the simulator's *Inputs* panel set *Left/Right input* to **Hand**. Then the **left mouse button** pinches (grabs) while held and lets go when released. Keys `1`–`4` choose the hand pose (aim, poke, pinch, grab) |

The simulator starts with *Inputs follow: Head*, so the controllers move with your view: look at the glass first, then reach for it with the scroll wheel.

**Check the data.** Every Play session writes two CSV files to
`%USERPROFILE%\AppData\LocalLow\DefaultCompany\reHand_repo\Sessions\` (the exact path is printed in the Console as `[ReHand] Logging session to ...`). In `Ptest_<date>_<time>_events.csv` each finished repetition is a row with `event = repetition`, `item = glass_water`, `rep_index`, `duration_s`, `success` (1 or 0), `final_distance_m` and `details` (`drunk`, `drops`, `time_to_grab_s`). The rows `rep_start`, `glass_grabbed`, `glass_at_mouth`, `drink_done` and `glass_dropped` show the steps in between.

**Switch it off** before using a headset: **Window → Meta → Meta XR Simulator → Deactivate** (or click the toolbar icon again).

### Quest Link (real headset, Play in the Editor)

Use it for what the simulator can't show well: real hand tracking and how a grip feels.

1. Install the **Meta Horizon Link** app on Windows (<https://www.meta.com/help/quest/articles/headsets-and-accessories/oculus-rift-s/install-app-for-link/>) and sign in with the same account as the headset.
2. In the Link app: **Settings → General → OpenXR Runtime → Set Meta Horizon Link as active**. Also turn on **Settings → Beta → Developer runtime features**.
3. On the headset turn on hand tracking: **Settings → Movement tracking → Hand and body tracking**.
4. Connect the headset with a USB-C cable (or Air Link) and accept **Link** on the headset.
5. In Unity, **deactivate the Meta XR Simulator** (see above). Otherwise Unity keeps talking to the simulator instead of the headset.
6. Press **Play**. The scene runs in the headset. Put the controllers down to use your hands (pinch or close your hand around the glass), pick them up to use the grip button. Nothing in the scene changes between simulator and headset.

### Play Mode tests

Tests use the Unity Test Framework: **Window → General → Test Runner → PlayMode → Run All**. All tests must be green before merging. (The glass-exercise tests are being added next; they simulate the grab by sending pointer events to the glass's `Grabbable`, the same events the hand or controller sends.)
