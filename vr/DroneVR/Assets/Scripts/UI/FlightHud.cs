using DroneVR.Core;
using UnityEngine;

namespace DroneVR
{
    /// <summary>Text over the FPV screen, and the start menu.</summary>
    public class FlightHud : MonoBehaviour
    {
        [SerializeField] TextMesh status;
        [SerializeField] TextMesh readings;
        [SerializeField] GameObject menu;
        [SerializeField] TextMesh menuMessage;
        [SerializeField] float lowBatteryVolts = 14.0f; // 3.5 V per cell on a 4S pack

        public void Assign(TextMesh statusText, TextMesh readingsText, GameObject startMenu, TextMesh startMenuMessage)
        {
            status = statusText;
            readings = readingsText;
            menu = startMenu;
            menuMessage = startMenuMessage;
        }

        public void ShowMenu(bool inputReady, string droneAddress, string error)
        {
            menu.SetActive(true);
            status.text = readings.text = "";
            menuMessage.color = error != null || !inputReady ? Color.red : Color.white;
            menuMessage.text = !inputReady ? NotReady : error ?? $"The real drone is expected at {droneAddress}";
        }

        static string NotReady => Application.isEditor ? "CLICK THE GAME VIEW TO START" : "CONTROLLERS NOT READY";

        public void Show(string sourceName, bool inputReady, bool linked, bool armRequested, in Telemetry t)
        {
            menu.SetActive(false);
            if (!inputReady) Set(Application.isEditor ? "CLICK THE GAME VIEW TO FLY" : "CONTROLLERS NOT READY - NOT SENDING", Color.red);
            else if (!linked) Set("NO LINK", Color.red);
            else if (t.State == DroneState.Failsafe) Set("FAILSAFE - LANDING", Color.red);
            else if (t.State == DroneState.Armed) Set("ARMED", Color.yellow);
            else Set(armRequested ? "ARMING..." : Application.isEditor ? "DISARMED - hold both grips or Space to arm" : "DISARMED - hold both grips to arm", Color.green);

            if (!linked)
            {
                readings.text = sourceName; // never show old numbers as if they were current
                return;
            }
            string battery = t.BatteryVolts < lowBatteryVolts ? "LOW BATTERY" : "BAT";
            readings.text = $"{sourceName}\nALT {t.AltitudeM:0.0} m   CLIMB {t.ClimbRateMps:+0.0;-0.0;0.0} m/s   HDG {t.YawDeg:000}   {battery} {t.BatteryVolts:0.0} V";
        }

        void Set(string text, Color color)
        {
            status.text = text;
            status.color = color;
        }
    }
}
