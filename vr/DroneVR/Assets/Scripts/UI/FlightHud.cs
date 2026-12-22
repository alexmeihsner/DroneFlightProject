using DroneVR.Core;
using UnityEngine;

namespace DroneVR
{
    /// <summary>Text over the FPV screen.</summary>
    public class FlightHud : MonoBehaviour
    {
        [SerializeField] TextMesh status;
        [SerializeField] TextMesh readings;
        [SerializeField] float lowBatteryVolts = 14.0f; // 3.5 V per cell on a 4S pack

        public void Assign(TextMesh statusText, TextMesh readingsText)
        {
            status = statusText;
            readings = readingsText;
        }

        public void Show(string sourceName, bool inputReady, bool linked, bool armRequested, in Telemetry t)
        {
            if (!inputReady) Set("CONTROLLERS NOT READY - NOT SENDING", Color.red);
            else if (!linked) Set("NO LINK", Color.red);
            else if (t.State == DroneState.Failsafe) Set("FAILSAFE - LANDING", Color.red);
            else if (t.State == DroneState.Armed) Set("ARMED", Color.yellow);
            else Set(armRequested ? "ARMING..." : "DISARMED - hold both grips to arm", Color.green);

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
