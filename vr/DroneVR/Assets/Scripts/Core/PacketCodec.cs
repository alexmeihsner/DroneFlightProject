using System;
using System.Buffers.Binary;

namespace DroneVR.Core
{
    /// <summary>Packs and unpacks protocol v1 packets (see protocol/README.md).</summary>
    public static class PacketCodec
    {
        public const int CommandSize = 20;
        public const int TelemetrySize = 28;

        const ushort Magic = 0x5644;
        const byte Version = 1;
        const byte CommandType = 1;
        const byte TelemetryType = 2;

        public static void WriteCommand(in PilotCommand c, Span<byte> b)
        {
            b = b.Slice(0, CommandSize);
            WriteHeader(b, CommandType, c.Sequence);
            WriteI16(b, 8, c.RollDeg * 100f);
            WriteI16(b, 10, c.PitchDeg * 100f);
            WriteI16(b, 12, c.YawRateDegPerSec * 100f);
            WriteU16(b, 14, Math.Min(c.Throttle, 1f) * 10000f);
            BinaryPrimitives.WriteUInt16LittleEndian(b.Slice(16), (ushort)c.Flags);
            WriteCrc(b);
        }

        public static bool TryReadCommand(ReadOnlySpan<byte> b, out PilotCommand c)
        {
            c = default;
            if (!IsValid(b, CommandSize, CommandType)) return false;
            c.Sequence = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(4));
            c.RollDeg = ReadI16(b, 8) / 100f;
            c.PitchDeg = ReadI16(b, 10) / 100f;
            c.YawRateDegPerSec = ReadI16(b, 12) / 100f;
            c.Throttle = Math.Min(ReadU16(b, 14) / 10000f, 1f);
            c.Flags = (CommandFlags)ReadU16(b, 16);
            return true;
        }

        public static void WriteTelemetry(in Telemetry t, Span<byte> b)
        {
            b = b.Slice(0, TelemetrySize);
            WriteHeader(b, TelemetryType, t.Sequence);
            BinaryPrimitives.WriteUInt32LittleEndian(b.Slice(8), t.LastCommandSequence);
            WriteI16(b, 12, t.RollDeg * 100f);
            WriteI16(b, 14, t.PitchDeg * 100f);
            int yaw = (int)Math.Round(t.YawDeg * 100f) % 36000;
            WriteU16(b, 16, yaw < 0 ? yaw + 36000 : yaw);
            WriteI16(b, 18, t.AltitudeM * 100f);
            WriteI16(b, 20, t.ClimbRateMps * 100f);
            WriteU16(b, 22, t.BatteryVolts * 1000f);
            b[24] = (byte)t.State;
            b[25] = 0;
            WriteCrc(b);
        }

        public static bool TryReadTelemetry(ReadOnlySpan<byte> b, out Telemetry t)
        {
            t = default;
            if (!IsValid(b, TelemetrySize, TelemetryType)) return false;
            if (b[24] > (byte)DroneState.Failsafe) return false;
            t.Sequence = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(4));
            t.LastCommandSequence = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(8));
            t.RollDeg = ReadI16(b, 12) / 100f;
            t.PitchDeg = ReadI16(b, 14) / 100f;
            t.YawDeg = ReadU16(b, 16) / 100f;
            t.AltitudeM = ReadI16(b, 18) / 100f;
            t.ClimbRateMps = ReadI16(b, 20) / 100f;
            t.BatteryVolts = ReadU16(b, 22) / 1000f;
            t.State = (DroneState)b[24];
            return true;
        }

        /// <summary>True if a is newer than b, allowing for the counter wrapping around.</summary>
        public static bool IsNewer(uint a, uint b) => unchecked((int)(a - b)) > 0;

        /// <summary>CRC-16/CCITT-FALSE.</summary>
        public static ushort Crc16(ReadOnlySpan<byte> data)
        {
            ushort crc = 0xFFFF;
            foreach (byte value in data)
            {
                crc ^= (ushort)(value << 8);
                for (int i = 0; i < 8; i++)
                    crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1);
            }
            return crc;
        }

        static void WriteHeader(Span<byte> b, byte type, uint sequence)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(b, Magic);
            b[2] = Version;
            b[3] = type;
            BinaryPrimitives.WriteUInt32LittleEndian(b.Slice(4), sequence);
        }

        static bool IsValid(ReadOnlySpan<byte> b, int size, byte type) =>
            b.Length == size
            && ReadU16(b, 0) == Magic
            && b[2] == Version
            && b[3] == type
            && ReadU16(b, size - 2) == Crc16(b.Slice(0, size - 2));

        static void WriteCrc(Span<byte> b) =>
            BinaryPrimitives.WriteUInt16LittleEndian(b.Slice(b.Length - 2), Crc16(b.Slice(0, b.Length - 2)));

        static void WriteI16(Span<byte> b, int offset, float value) =>
            BinaryPrimitives.WriteInt16LittleEndian(b.Slice(offset), (short)ClampRound(value, short.MinValue, short.MaxValue));

        static void WriteU16(Span<byte> b, int offset, float value) =>
            BinaryPrimitives.WriteUInt16LittleEndian(b.Slice(offset), (ushort)ClampRound(value, 0, ushort.MaxValue));

        // NaN becomes 0 so a bad reading can never turn into an extreme command.
        static double ClampRound(float value, int min, int max) =>
            float.IsNaN(value) ? 0 : Math.Round(Math.Max(min, Math.Min(max, value)));

        static short ReadI16(ReadOnlySpan<byte> b, int offset) => BinaryPrimitives.ReadInt16LittleEndian(b.Slice(offset));
        static ushort ReadU16(ReadOnlySpan<byte> b, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(b.Slice(offset));
    }
}
