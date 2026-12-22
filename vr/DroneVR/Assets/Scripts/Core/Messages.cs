using System;

namespace DroneVR.Core
{
    [Flags]
    public enum CommandFlags : ushort { None = 0, Arm = 1, Kill = 2 }

    public enum DroneState : byte { Disarmed = 0, Armed = 1, Failsafe = 2 }

    /// <summary>What the pilot wants. Signs and units are defined in protocol/README.md.</summary>
    public struct PilotCommand
    {
        public uint Sequence;
        public float RollDeg;
        public float PitchDeg;
        public float YawRateDegPerSec;
        public float Throttle; // 0 to 1
        public CommandFlags Flags;

        public bool Arm => (Flags & CommandFlags.Arm) != 0;
        public bool Kill => (Flags & CommandFlags.Kill) != 0;
    }

    public struct Telemetry
    {
        public uint Sequence;
        public uint LastCommandSequence;
        public float RollDeg;
        public float PitchDeg;
        public float YawDeg; // 0 to 360
        public float AltitudeM;
        public float ClimbRateMps;
        public float BatteryVolts;
        public DroneState State;
    }
}
