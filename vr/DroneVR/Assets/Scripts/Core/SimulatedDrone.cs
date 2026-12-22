using System;

namespace DroneVR.Core
{
    /// <summary>
    /// A rough drone for testing the app without hardware. It follows the safety rules in
    /// protocol/README.md, but its handling is only approximate: do not tune a real drone with it.
    /// Position is in meters: X east, Y up, Z north.
    /// </summary>
    public class SimulatedDrone
    {
        public const float LinkTimeout = 0.5f;

        const float Gravity = 9.81f;
        const float HoverThrottle = 0.4f;
        const float MaxTiltDeg = 35f;
        const float MaxYawRate = 180f;
        const float AttitudeResponse = 8f; // per second
        const float Drag = 0.35f;          // per second
        const float DescentRate = 0.7f;    // m/s, in failsafe
        const float StepSize = 0.005f;

        PilotCommand command;
        float sinceCommand = float.PositiveInfinity;
        float leftover;
        bool armWasSet, mustLand;
        uint telemetrySequence;
        float roll, pitch, yaw, battery = 16.8f;

        public DroneState State { get; private set; }
        public float X { get; private set; }
        public float Y { get; private set; }
        public float Z { get; private set; }
        public float VelocityX { get; private set; }
        public float VelocityY { get; private set; }
        public float VelocityZ { get; private set; }

        public void Receive(in PilotCommand c)
        {
            if (sinceCommand < LinkTimeout && !PacketCodec.IsNewer(c.Sequence, command.Sequence)) return;
            bool armEdge = c.Arm && !armWasSet;
            armWasSet = c.Arm;
            command = c;
            sinceCommand = 0f;

            if (c.Kill) { State = DroneState.Disarmed; return; }
            switch (State)
            {
                case DroneState.Disarmed:
                    if (armEdge && c.Throttle <= 0f) { State = DroneState.Armed; mustLand = false; }
                    break;
                case DroneState.Armed:
                    if (!c.Arm) { State = DroneState.Failsafe; mustLand = true; }
                    break;
                case DroneState.Failsafe:
                    if (!c.Arm) mustLand = true;
                    else if (!mustLand) State = DroneState.Armed;
                    break;
            }
        }

        public void Step(float dt)
        {
            // Fixed steps keep the behavior the same at any frame rate. The cap avoids a long catch-up.
            leftover = Math.Min(leftover + dt, 0.25f);
            while (leftover >= StepSize) { leftover -= StepSize; StepOnce(StepSize); }
        }

        void StepOnce(float dt)
        {
            sinceCommand += dt;
            if (State == DroneState.Armed && sinceCommand >= LinkTimeout) State = DroneState.Failsafe;

            float targetRoll = 0f, targetPitch = 0f, yawRate = 0f, throttle = 0f;
            if (State == DroneState.Armed)
            {
                targetRoll = Clamp(command.RollDeg, -MaxTiltDeg, MaxTiltDeg);
                targetPitch = Clamp(command.PitchDeg, -MaxTiltDeg, MaxTiltDeg);
                yawRate = Clamp(command.YawRateDegPerSec, -MaxYawRate, MaxYawRate);
                throttle = Clamp(command.Throttle, 0f, 1f);
            }
            else if (State == DroneState.Failsafe)
            {
                throttle = Clamp(HoverThrottle + 0.3f * (-DescentRate - VelocityY), 0f, 1f);
            }

            bool grounded = Y <= 0f && throttle <= HoverThrottle;
            if (State != DroneState.Disarmed && !grounded)
            {
                roll += (targetRoll - roll) * AttitudeResponse * dt;
                pitch += (targetPitch - pitch) * AttitudeResponse * dt;
                yaw = (yaw + yawRate * dt + 360f) % 360f;
            }

            // Thrust points along the drone's up axis: yaw, then pitch, then roll.
            float r = Rad(roll), p = Rad(pitch), h = Rad(yaw);
            float thrust = throttle / HoverThrottle * Gravity;
            float right = Sin(r) * thrust, up = Cos(r) * Cos(p) * thrust, forward = -Cos(r) * Sin(p) * thrust;
            VelocityX += (right * Cos(h) + forward * Sin(h) - Drag * VelocityX) * dt;
            VelocityZ += (forward * Cos(h) - right * Sin(h) - Drag * VelocityZ) * dt;
            VelocityY += (up - Gravity - Drag * VelocityY) * dt;
            X += VelocityX * dt;
            Y += VelocityY * dt;
            Z += VelocityZ * dt;

            if (Y <= 0f)
            {
                Y = 0f;
                if (VelocityY < 0f) VelocityY = 0f;
                if (grounded) { VelocityX = VelocityZ = roll = pitch = 0f; }
                if (State == DroneState.Failsafe) State = DroneState.Disarmed;
            }
            if (State != DroneState.Disarmed) battery = Math.Max(13.2f, battery - 0.012f * throttle * dt);
        }

        public Telemetry ReadTelemetry() => new Telemetry
        {
            Sequence = ++telemetrySequence,
            LastCommandSequence = command.Sequence,
            RollDeg = roll,
            PitchDeg = pitch,
            YawDeg = yaw,
            AltitudeM = Y,
            ClimbRateMps = VelocityY,
            BatteryVolts = battery,
            State = State,
        };

        static float Clamp(float v, float min, float max) => float.IsNaN(v) ? 0f : Math.Max(min, Math.Min(max, v));
        static float Rad(float deg) => deg * (float)(Math.PI / 180.0);
        static float Sin(float a) => (float)Math.Sin(a);
        static float Cos(float a) => (float)Math.Cos(a);
    }
}
