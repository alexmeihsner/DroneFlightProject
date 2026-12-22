using System;
using System.Net;
using System.Net.Sockets;
using DroneVR.Core;

namespace DroneVR
{
    public interface IDroneLink : IDisposable
    {
        void Send(in PilotCommand command);

        /// <summary>Call every frame. Returns true if new telemetry arrived.</summary>
        bool Poll(float dt, out Telemetry telemetry);
    }

    /// <summary>Talks to the drone (or the bridge) over Wi-Fi.</summary>
    public sealed class UdpDroneLink : IDroneLink
    {
        readonly Socket socket;
        readonly byte[] outgoing = new byte[PacketCodec.CommandSize];
        readonly byte[] incoming = new byte[256];
        uint lastSequence;
        float sinceTelemetry = float.PositiveInfinity;

        public UdpDroneLink(IPAddress address, int port)
        {
            socket = new Socket(address.AddressFamily, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
            socket.Connect(address, port); // also drops packets from any other sender
        }

        public void Send(in PilotCommand command)
        {
            PacketCodec.WriteCommand(command, outgoing);
            // Errors here mean the network is down. The drone's failsafe and our telemetry timeout cover that.
            try { socket.Send(outgoing); }
            catch (SocketException) { }
        }

        public bool Poll(float dt, out Telemetry telemetry)
        {
            telemetry = default;
            sinceTelemetry += dt;
            bool received = false;
            for (int i = 0; i < 32; i++) // bounded, so a flood of packets cannot freeze the app
            {
                int size;
                try
                {
                    if (socket.Available == 0) break;
                    size = socket.Receive(incoming);
                }
                catch (SocketException) { break; }

                if (!PacketCodec.TryReadTelemetry(new ReadOnlySpan<byte>(incoming, 0, size), out Telemetry t)) continue;
                if (sinceTelemetry < SimulatedDrone.LinkTimeout && !PacketCodec.IsNewer(t.Sequence, lastSequence)) continue;
                lastSequence = t.Sequence;
                sinceTelemetry = 0f;
                telemetry = t;
                received = true;
            }
            return received;
        }

        public void Dispose() => socket.Dispose();
    }

    /// <summary>Flies the built-in simulated drone, using real packets so the format gets tested too.</summary>
    public sealed class SimulatedDroneLink : IDroneLink
    {
        readonly byte[] buffer = new byte[PacketCodec.TelemetrySize];

        public SimulatedDrone Drone { get; } = new SimulatedDrone();

        public void Send(in PilotCommand command)
        {
            PacketCodec.WriteCommand(command, buffer);
            if (PacketCodec.TryReadCommand(new ReadOnlySpan<byte>(buffer, 0, PacketCodec.CommandSize), out PilotCommand c))
                Drone.Receive(c);
        }

        public bool Poll(float dt, out Telemetry telemetry)
        {
            Drone.Step(dt);
            PacketCodec.WriteTelemetry(Drone.ReadTelemetry(), buffer);
            return PacketCodec.TryReadTelemetry(buffer, out telemetry);
        }

        public void Dispose() { }
    }
}
