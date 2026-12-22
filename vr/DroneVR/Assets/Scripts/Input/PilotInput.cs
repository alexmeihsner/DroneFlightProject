using System;
using DroneVR.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

namespace DroneVR
{
    /// <summary>Reads the Quest controllers, or the keyboard when running in the Unity editor.</summary>
    public sealed class PilotInput : IDisposable
    {
        readonly InputActionMap map = new InputActionMap("Pilot");
        readonly InputAction leftStick, rightStick, leftGrip, rightGrip, kill, simulation, realDrone, menu, swapViews;

        public PilotInput()
        {
            leftStick = Stick("LeftStick", "{LeftHand}", "w", "s", "a", "d");
            rightStick = Stick("RightStick", "{RightHand}", "upArrow", "downArrow", "leftArrow", "rightArrow");
            leftGrip = Button("LeftGrip", "<XRController>{LeftHand}/gripPressed", "space");
            rightGrip = Button("RightGrip", "<XRController>{RightHand}/gripPressed", "space");
            kill = Button("Kill", "<XRController>{RightHand}/secondaryButton", "k"); // B button
            simulation = Button("Simulation", "<XRController>{LeftHand}/primaryButton", "1"); // X button
            realDrone = Button("RealDrone", "<XRController>{LeftHand}/secondaryButton", "2"); // Y button
            menu = Button("Menu", "<XRController>{LeftHand}/menu", "m");
            swapViews = Button("SwapViews", "<XRController>{RightHand}/primaryButton", "v"); // A button
            map.Enable();
        }

        /// <summary>False if a controller is missing. Commands must not be sent in that case.</summary>
        public bool Available =>
            (XRController.leftHand != null && XRController.rightHand != null)
            || (Application.isEditor && Keyboard.current != null);

        public bool SimulationPressed => simulation.WasPressedThisFrame();
        public bool RealDronePressed => realDrone.WasPressedThisFrame();
        public bool MenuPressed => menu.WasPressedThisFrame();
        public bool SwapViewsPressed => swapViews.WasPressedThisFrame();

        public PilotInputState Read()
        {
            Vector2 left = leftStick.ReadValue<Vector2>();
            Vector2 right = rightStick.ReadValue<Vector2>();
            return new PilotInputState
            {
                LeftX = left.x,
                LeftY = left.y,
                RightX = right.x,
                RightY = right.y,
                ArmHeld = leftGrip.IsPressed() && rightGrip.IsPressed(),
                KillHeld = kill.IsPressed(),
            };
        }

        public void Dispose()
        {
            map.Disable();
            map.Dispose();
        }

        InputAction Stick(string name, string hand, string up, string down, string left, string right)
        {
            InputAction action = map.AddAction(name, InputActionType.Value);
            action.AddBinding($"<XRController>{hand}/thumbstick");
            if (Application.isEditor)
                action.AddCompositeBinding("2DVector")
                    .With("Up", $"<Keyboard>/{up}")
                    .With("Down", $"<Keyboard>/{down}")
                    .With("Left", $"<Keyboard>/{left}")
                    .With("Right", $"<Keyboard>/{right}");
            return action;
        }

        InputAction Button(string name, string path, string key)
        {
            InputAction action = map.AddAction(name, InputActionType.Button, path);
            if (Application.isEditor) action.AddBinding($"<Keyboard>/{key}");
            return action;
        }
    }
}
