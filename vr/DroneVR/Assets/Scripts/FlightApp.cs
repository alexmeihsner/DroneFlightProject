using System.Net;
using DroneVR.Core;
using UnityEngine;

namespace DroneVR
{
    /// <summary>Main loop: read the pilot, send commands, show what the drone reports.</summary>
    public class FlightApp : MonoBehaviour
    {
        const float SendInterval = 1f / 50f;

        [Header("Connection")]
        [Tooltip("On: fly the built-in simulated drone. Off: connect to the address below.")]
        [SerializeField] bool useSimulatedDrone = true;
        [SerializeField] string droneAddress = "192.168.4.1";
        [SerializeField] int dronePort = 14650;

        [Header("Controls")]
        [SerializeField] ControlSettings controls = new ControlSettings();

        [Header("Scene")]
        [SerializeField] Transform virtualDrone;
        [SerializeField] FlightHud hud;

        PilotInput input;
        PilotControls pilot;
        IDroneLink link;
        Telemetry telemetry;
        float sinceTelemetry = float.PositiveInfinity;
        float sinceSend;
        uint sequence;
        bool focused = true, paused;

        public void Assign(Transform drone, FlightHud flightHud)
        {
            virtualDrone = drone;
            hud = flightHud;
        }

        void OnEnable()
        {
            input = new PilotInput();
            pilot = new PilotControls(controls);
            if (useSimulatedDrone) link = new SimulatedDroneLink();
            else if (IPAddress.TryParse(droneAddress, out IPAddress address)) link = new UdpDroneLink(address, dronePort);
            else Debug.LogError($"'{droneAddress}' is not a valid IP address.", this);
        }

        void OnDisable()
        {
            input?.Dispose();
            link?.Dispose();
            link = null;
        }

        void OnApplicationFocus(bool hasFocus) => focused = hasFocus;
        void OnApplicationPause(bool isPaused) => paused = isPaused;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            sinceTelemetry += dt;
            if (link != null && link.Poll(dt, out Telemetry latest))
            {
                telemetry = latest;
                sinceTelemetry = 0f;
            }
            bool linked = sinceTelemetry < SimulatedDrone.LinkTimeout;

            // With the headset off, a menu open or a controller missing, the sticks read as centered.
            // Sending that would hold the drone in the air with nobody flying it, so send nothing
            // and let the drone's failsafe land it.
            bool inputReady = focused && !paused && input.Available;
            if (inputReady)
            {
                PilotCommand command = pilot.Update(input.Read(), linked ? telemetry.State : (DroneState?)null, dt);
                sinceSend += dt;
                if (sinceSend >= SendInterval)
                {
                    sinceSend = Mathf.Min(sinceSend - SendInterval, SendInterval);
                    command.Sequence = ++sequence;
                    link?.Send(command);
                }
            }

            if (linked) MoveVirtualDrone();
            hud.Show(useSimulatedDrone ? "SIMULATED DRONE" : "VIRTUAL VIEW - NOT LIVE VIDEO", inputReady, linked, pilot.ArmRequested, telemetry);
        }

        void MoveVirtualDrone()
        {
            // A real drone does not report where it is, only its height, so it stays in place on the map.
            virtualDrone.localPosition = link is SimulatedDroneLink sim
                ? new Vector3(sim.Drone.X, sim.Drone.Y, sim.Drone.Z)
                : new Vector3(0f, telemetry.AltitudeM, 0f);
            // Unity's X and Z rotations run opposite to our pitch and roll.
            virtualDrone.localRotation = Quaternion.Euler(-telemetry.PitchDeg, telemetry.YawDeg, -telemetry.RollDeg);
        }
    }
}
