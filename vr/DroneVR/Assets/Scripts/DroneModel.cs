using System;
using UnityEngine;

namespace DroneVR
{
    /// <summary>Spins the model's propellers. For looks only: it plays no part in flight.</summary>
    public class DroneModel : MonoBehaviour
    {
        const float DegreesPerSecond = 1600f; // far below real speed, which would only flicker

        [SerializeField] Transform[] clockwise = Array.Empty<Transform>();
        [SerializeField] Transform[] counterclockwise = Array.Empty<Transform>();

        public bool Spinning { get; set; }

        public void Assign(Transform[] clockwisePropellers, Transform[] counterclockwisePropellers)
        {
            clockwise = clockwisePropellers;
            counterclockwise = counterclockwisePropellers;
        }

        void Update()
        {
            if (!Spinning) return;
            float turn = DegreesPerSecond * Time.deltaTime;
            foreach (Transform propeller in clockwise) propeller.Rotate(0f, turn, 0f);
            foreach (Transform propeller in counterclockwise) propeller.Rotate(0f, -turn, 0f);
        }
    }
}
