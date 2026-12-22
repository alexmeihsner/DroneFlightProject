using System;

namespace DroneVR.Core
{
    /// <summary>Raw controller state for one frame. Sticks run from -1 to 1.</summary>
    public struct PilotInputState
    {
        public float LeftX, LeftY, RightX, RightY;
        public bool ArmHeld;
        public bool KillHeld;
    }

    [Serializable]
    public class ControlSettings
    {
        public float MaxTiltDeg = 20f;
        public float MaxYawRateDegPerSec = 90f;
        /// <summary>Throttle with the stick centered. Must be set close to the real drone's hover throttle.</summary>
        public float HoverThrottle = 0.4f;
        public float MaxThrottle = 0.7f;
        public float Deadzone = 0.08f;
        /// <summary>0 is linear; 1 is softest around the center.</summary>
        public float Expo = 0.4f;
        public float ArmHoldSeconds = 1f;
        public float KillHoldSeconds = 0.3f;
    }

    /// <summary>Turns stick and button input into commands, including the arm and kill gestures.</summary>
    public class PilotControls
    {
        const float KillSendSeconds = 1f;
        const float ArmReplySeconds = 1f;

        readonly ControlSettings settings;
        float armHeldFor, killHeldFor, killTimeLeft, armedFor;
        bool armGestureUsed, droneConfirmedArm, readyToLaunch;

        public PilotControls(ControlSettings settings) => this.settings = settings;

        public bool ArmRequested { get; private set; }

        /// <summary>
        /// Quest sticks spring back to center, which means hover throttle. To stop the motors
        /// spinning up on arming, throttle stays at 0 until the pilot pushes the stick up. If it was
        /// already up while arming, it must come back to center first.
        /// </summary>
        public bool Launched { get; private set; }

        /// <param name="droneState">Latest state from telemetry, or null if the link is down.</param>
        public PilotCommand Update(in PilotInputState input, DroneState? droneState, float dt)
        {
            UpdateKill(input.KillHeld, dt);
            UpdateArm(input.ArmHeld, droneState, dt);

            float climb = Shape(input.LeftY);
            if (ArmRequested && droneState == DroneState.Armed)
            {
                if (climb <= 0f) readyToLaunch = true;
                else if (readyToLaunch && climb > 0.1f) Launched = true;
            }

            var command = new PilotCommand
            {
                RollDeg = Shape(input.RightX) * settings.MaxTiltDeg,
                PitchDeg = -Shape(input.RightY) * settings.MaxTiltDeg, // stick forward = nose down
                YawRateDegPerSec = Shape(input.LeftX) * settings.MaxYawRateDegPerSec,
                Throttle = Launched ? ThrottleFor(climb) : 0f,
            };
            if (killTimeLeft > 0f) command.Flags = CommandFlags.Kill;
            else if (ArmRequested) command.Flags = CommandFlags.Arm;
            return command;
        }

        void UpdateKill(bool held, float dt)
        {
            killTimeLeft = Math.Max(0f, killTimeLeft - dt);
            killHeldFor = held ? killHeldFor + dt : 0f;
            if (killHeldFor < settings.KillHoldSeconds) return;
            killTimeLeft = KillSendSeconds; // repeated, in case packets are lost
            ClearArm();
        }

        void UpdateArm(bool held, DroneState? droneState, float dt)
        {
            armHeldFor = held ? armHeldFor + dt : 0f;
            if (!held) armGestureUsed = false;

            if (ArmRequested)
            {
                armedFor += dt;
                if (droneState == DroneState.Armed) droneConfirmedArm = true;
                bool refused = !droneConfirmedArm && armedFor > ArmReplySeconds;
                bool stoppedItself = droneConfirmedArm && droneState == DroneState.Disarmed;
                if (refused || stoppedItself) ClearArm();
            }
            else if (armHeldFor >= settings.ArmHoldSeconds && !armGestureUsed
                     && killTimeLeft <= 0f && droneState == DroneState.Disarmed)
            {
                ArmRequested = true;
                armGestureUsed = true;
            }
        }

        void ClearArm()
        {
            ArmRequested = Launched = droneConfirmedArm = readyToLaunch = false;
            armedFor = 0f;
            armGestureUsed = true; // the pilot must let go and hold again
        }

        float ThrottleFor(float climb) => climb >= 0f
            ? settings.HoverThrottle + climb * (settings.MaxThrottle - settings.HoverThrottle)
            : settings.HoverThrottle * (1f + climb);

        float Shape(float x)
        {
            if (float.IsNaN(x)) return 0f;
            float size = Math.Min(Math.Abs(x), 1f);
            if (size <= settings.Deadzone) return 0f;
            size = (size - settings.Deadzone) / (1f - settings.Deadzone);
            size = size * (1f - settings.Expo) + size * size * size * settings.Expo;
            return x < 0f ? -size : size;
        }
    }
}
