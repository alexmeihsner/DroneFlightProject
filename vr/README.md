# VR app (Unity, C#)

`DroneVR/` is the Quest app. It needs Unity **2022.3.62f1** with Android Build Support.

## First run

1. Sign in to Unity Hub and make sure a license is active (Personal is free).
2. In Hub: Add > Add project from disk > `vr/DroneVR`, then open it.
3. Wait for the first import to finish.
4. Open `Assets/Scenes/Flight.unity` and press Play. Click the Game view
   so the keyboard works, then choose the simulation or the real drone.

To run on the headset: connect it by USB with developer mode on, then
File > Build and Run. `DroneVR > Build APK` only builds the file.

## Controls

| Action | Quest | Keyboard (editor only) |
|---|---|---|
| Arm | Hold both grips for 1 s | Hold Space |
| Climb / descend | Left stick up / down | W / S |
| Turn | Left stick left / right | A / D |
| Fly forward, back, sideways | Right stick | Arrow keys |
| **Emergency motor stop** | Hold B for 0.3 s | Hold K |
| Swap the main and side views | A | V |
| Start menu: simulation / real drone | X / Y | 1 / 2 |
| Back to the start menu (disarmed only) | Left menu button | M |

After arming, the motors stay at zero throttle until you push the left stick up. If it
was already up while arming, let it return to center first. The emergency stop makes a flying drone fall. To land normally, descend to the
ground, then hold B.

## Pilot room

You sit in a virtual control room. The main screen shows the drone's view, the desk
lists the controls, the left panel has flying steps, and the right screen shows the
drone from behind. `ProjectSetup.cs` builds the room; you can also edit it in the scene.

## Simulation or real drone

The simulation needs no hardware. The real drone is contacted at `Drone Address` on
"Flight App" in the scene. The menu will not open while a drone may be flying.

The drone model comes from `hardware/cad/drone_frame_assembly.step`. After changing the
CAD, run `hardware/convert_for_vr.py` (instructions are at the top of the file). Only the
looks come from the CAD: the simulated handling is still approximate.

## Code (`DroneVR/Assets/Scripts/`)

- `Core/` - message format, stick handling, simulated drone. No Unity calls, so it is easy to test.
- `Input/` - Quest controllers and keyboard
- `Comms/` - UDP link and simulated link
- `UI/` - flight display and the camera behind the drone
- `DroneModel.cs` - spins the propellers on the model
- `FlightApp.cs` - start menu and main loop; connection and control settings are on "Flight App" in the scene
- `Editor/ProjectSetup.cs` - builds the Flight scene if it is missing, and adds the `DroneVR` menu

Tests: Window > General > Test Runner > EditMode.

Messages are defined in [protocol/](../protocol/README.md). Change them there first.

## Not done yet

- Live video: the screen shows a virtual view, not a camera
- Anything on the drone or bridge to answer the app's UDP packets
- Matching `Hover Throttle` to the real drone. Do this before any real flight
