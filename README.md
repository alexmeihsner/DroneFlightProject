# DroneFlightProject
Includes VR and flight control project

A drone built from scratch, with custom flight control software, flown from a Meta Quest.

## Layout

| Folder | Contents | Language |
|---|---|---|
| `firmware/` | Flight controller: sensors, attitude estimation, PID, motors, failsafes | C++ |
| `ground/` | Bridge between headset and drone, plus log and tuning tools | Python |
| `sim/` | Drone physics simulation for testing control ideas before flying | Python |
| `vr/` | Meta Quest app | C# (Unity) |
| `protocol/` | Message definitions shared by all of the above | Markdown |
| `hardware/` | CAD, wiring, parts list | - |
| `docs/` | Design notes, test and flight logs | - |

## Control path

    Quest (C#) --Wi-Fi/UDP--> ground bridge (Python) --radio--> flight controller (C++) --> ESCs/motors
    Quest      <------------- telemetry ---------------------- flight controller

The headset sends what the pilot wants (tilt, yaw rate, throttle). Only the
flight controller stabilizes the drone, and it must stay safe if every link drops.
