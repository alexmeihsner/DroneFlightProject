using System.Net;
using System.Net.Sockets;
using DroneVR.Core;
using UnityEngine;

namespace DroneVR
{
    /// <summary>Main loop: read the pilot, send commands, show what the drone reports.</summary>
    public class FlightApp : MonoBehaviour
    {
        const float SendInterval = 1f / 50f;

        [Header("Connection")]
        [Tooltip("Used when the pilot picks the real drone on the start menu.")]
        [SerializeField] string droneAddress = "192.168.4.1";
        [SerializeField] int dronePort = 14650;

        [Header("Controls")]
        [SerializeField] ControlSettings controls = new ControlSettings();

        [Header("Scene")]
        [SerializeField] DroneModel virtualDrone;
        [SerializeField] FlightHud hud;
        [SerializeField] Camera fpvCamera, outsideCamera;

        PilotInput input;
        PilotControls pilot;
        IDroneLink link; // null while the start menu is showing
        string sourceName, menuError;
        Telemetry telemetry;
        float sinceTelemetry = float.PositiveInfinity;
        float sinceSend;
        uint sequence;
        bool focused = true, paused;

        public void Assign(DroneModel drone, FlightHud flightHud, Camera fpv, Camera outside)
        {
            virtualDrone = drone;
            hud = flightHud;
            fpvCamera = fpv;
            outsideCamera = outside;
        }

        void OnEnable()
        {
            input = new PilotInput();
            OpenMenu();
        }

        void OnDisable()
        {
            input?.Dispose();
            link?.Dispose();
            link = null;
        }

        void OpenMenu()
        {
            link?.Dispose();
            link = null;
            menuError = null;
            virtualDrone.Spinning = false;
            virtualDrone.transform.localPosition = Vector3.zero;
            virtualDrone.transform.localRotation = Quaternion.identity;
        }

        void Connect(bool simulation)
        {
            if (simulation)
            {
                link = new SimulatedDroneLink();
                sourceName = "SIMULATION";
            }
            else if (IPAddress.TryParse(droneAddress, out IPAddress address))
            {
                try { link = new UdpDroneLink(address, dronePort); }
                catch (SocketException e)
                {
                    menuError = $"Could not open a connection to {droneAddress}: {e.SocketErrorCode}";
                    return;
                }
                sourceName = $"REAL DRONE {droneAddress} - VIRTUAL VIEW, NOT LIVE VIDEO";
            }
            else
            {
                menuError = $"'{droneAddress}' is not a valid IP address";
                return;
            }
            pilot = new PilotControls(controls); // nothing carries over from the last flight
            telemetry = default;
            sinceTelemetry = float.PositiveInfinity;
            sinceSend = 0f;
        }

        void OnApplicationFocus(bool hasFocus) => focused = hasFocus;
        void OnApplicationPause(bool isPaused) => paused = isPaused;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            bool inputReady = focused && !paused && input.Available;
            if (link == null)
            {
                hud.ShowMenu(inputReady, droneAddress, menuError);
                if (!inputReady) return;
                if (input.SimulationPressed) Connect(simulation: true);
                else if (input.RealDronePressed) Connect(simulation: false);
                return;
            }

            sinceTelemetry += dt;
            if (link.Poll(dt, out Telemetry latest))
            {
                telemetry = latest;
                sinceTelemetry = 0f;
            }
            bool linked = sinceTelemetry < SimulatedDrone.LinkTimeout;

            // With the headset off, a menu open or a controller missing, the sticks read as centered.
            // Sending that would hold the drone in the air with nobody flying it, so send nothing
            // and let the drone's failsafe land it.
            if (inputReady)
            {
                PilotCommand command = pilot.Update(input.Read(), linked ? telemetry.State : (DroneState?)null, dt);
                sinceSend += dt;
                if (sinceSend >= SendInterval)
                {
                    sinceSend = Mathf.Min(sinceSend - SendInterval, SendInterval);
                    command.Sequence = ++sequence;
                    link.Send(command);
                }

                if (input.SwapViewsPressed)
                    (fpvCamera.targetTexture, outsideCamera.targetTexture) = (outsideCamera.targetTexture, fpvCamera.targetTexture);

                // Never leave a drone that may be flying: it would lose its pilot.
                if (input.MenuPressed && !pilot.ArmRequested && (!linked || telemetry.State == DroneState.Disarmed))
                {
                    OpenMenu();
                    return;
                }
            }

            virtualDrone.Spinning = linked && telemetry.State != DroneState.Disarmed;
            if (linked) MoveVirtualDrone();
            hud.Show(sourceName, inputReady, linked, pilot.ArmRequested, telemetry);
        }

        void MoveVirtualDrone()
        {
            // A real drone does not report where it is, only its height, so it stays in place on the map.
            virtualDrone.transform.localPosition = link is SimulatedDroneLink sim
                ? new Vector3(sim.Drone.X, sim.Drone.Y, sim.Drone.Z)
                : new Vector3(0f, telemetry.AltitudeM, 0f);
            // Unity's X and Z rotations run opposite to our pitch and roll.
            virtualDrone.transform.localRotation = Quaternion.Euler(-telemetry.PitchDeg, telemetry.YawDeg, -telemetry.RollDeg);
        }
    }
}
