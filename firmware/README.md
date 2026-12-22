# Firmware (C++)

Runs on the drone's microcontroller.

- `src/` - entry point and main loop
- `include/` - shared headers, pin and build configuration
- `lib/drivers/` - IMU, barometer, ESC output
- `lib/estimation/` - sensor fusion (attitude, altitude)
- `lib/control/` - PID loops and motor mixing
- `lib/comms/` - command and telemetry link
- `lib/safety/` - arming, failsafes, limits
- `test/` - unit tests

Keep `estimation`, `control` and `safety` free of hardware calls so they can be
tested on a computer.
