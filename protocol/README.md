# Protocol v1

The single source of truth for messages between the VR app, bridge and firmware.
Change it here first, then update each implementation (currently only
`vr/DroneVR/Assets/Scripts/Core/`).

Transport: UDP. The app sends commands to port **14650**; telemetry goes back to
the address and port the commands came from. All fields are little-endian.
Packets with the wrong size, magic, version, type or CRC are dropped.

## Conventions

Roll: right side down is positive. Pitch: nose up is positive. Yaw: clockwise
seen from above is positive. "Centidegrees" are 1/100 degree.

CRC is CRC-16/CCITT-FALSE (poly 0x1021, init 0xFFFF) over every byte before it.
Check value: `"123456789"` gives `0x29B1`.

## Command: app to drone, 50 per second, 20 bytes

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | Magic `0x5644` |
| 2 | u8 | Version = 1 |
| 3 | u8 | Type = 1 |
| 4 | u32 | Sequence, +1 per packet |
| 8 | i16 | Roll angle, centidegrees |
| 10 | i16 | Pitch angle, centidegrees |
| 12 | i16 | Yaw rate, centidegrees per second |
| 14 | u16 | Throttle, 0 to 10000 |
| 16 | u16 | Flags: bit 0 ARM, bit 1 KILL |
| 18 | u16 | CRC |

## Telemetry: drone to app, 28 bytes

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | Magic `0x5644` |
| 2 | u8 | Version = 1 |
| 3 | u8 | Type = 2 |
| 4 | u32 | Sequence, +1 per packet |
| 8 | u32 | Sequence of the last command accepted |
| 12 | i16 | Roll, centidegrees |
| 14 | i16 | Pitch, centidegrees |
| 16 | u16 | Yaw, centidegrees, 0 to 35999 |
| 18 | i16 | Altitude above takeoff, centimeters |
| 20 | i16 | Climb rate, centimeters per second |
| 22 | u16 | Battery, millivolts |
| 24 | u8 | State: 0 disarmed, 1 armed, 2 failsafe |
| 25 | u8 | Reserved, 0 |
| 26 | u16 | CRC |

## Safety rules the drone must follow

1. **Limits:** clamp every command to the drone's own limits.
2. **Stale packets:** ignore a sequence that is not newer than the last one, unless
   no command has been accepted for 500 ms (the app may have restarted).
3. **Arming:** only when ARM changes from clear to set while disarmed, with
   throttle at 0 and KILL clear.
4. **KILL:** stop the motors at once, in any state. A flying drone will fall.
5. **Failsafe:** entered after 500 ms without a command, or if ARM is cleared
   without KILL. Level out, descend slowly, then disarm on landing.
6. **Leaving failsafe:** the pilot regains control only if commands return with ARM
   still set. Once a command arrives with ARM clear, the drone lands regardless.
   (A restarted app has ARM clear and zero throttle, so it must not take over.)

The link is unauthenticated: anyone on the same Wi-Fi could send commands. Use a
private, password-protected network, and add authentication before flying near others.
