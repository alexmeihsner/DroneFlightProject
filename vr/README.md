# VR app (Unity, C#)

`DroneVR/` is the Quest app. It needs Unity **2022.3.62f1** with Android Build Support.

## First run

1. Sign in to Unity Hub and make sure a license is active (Personal is free).
2. In Hub: Add > Add project from disk > `vr/DroneVR`, then open it.
3. On first open, `ProjectSetup` creates `Assets/Scenes/Flight.unity`, turns on
   OpenXR for Quest and switches to Android. Wait for it to finish.
4. Open the Flight scene and press Play. It flies a simulated drone.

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

After arming, the motors stay at zero throttle until you first push the left stick
up. The emergency stop makes a flying drone fall. To land normally, descend to the
ground, then hold B.

## Code (`DroneVR/Assets/Scripts/`)

- `Core/` - message format, stick handling, simulated drone. No Unity calls, so it is easy to test.
- `Input/` - Quest controllers and keyboard
- `Comms/` - UDP link and simulated link
- `UI/` - flight display
- `FlightApp.cs` - main loop; connection and control settings are on "Flight App" in the scene
- `Editor/ProjectSetup.cs` - first-open setup and the `DroneVR` menu

Tests: Window > General > Test Runner > EditMode.

Messages are defined in [protocol/](../protocol/README.md). Change them there first.

## Not done yet

- Live video: the screen shows a virtual view, not a camera
- Anything on the drone or bridge to answer the app's UDP packets
- Matching `Hover Throttle` to the real drone. Do this before any real flight
