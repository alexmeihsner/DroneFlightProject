using System.Text;
using DroneVR.Core;
using NUnit.Framework;

public class PacketCodecTests
{
    [Test]
    public void CrcMatchesPublishedCheckValue() =>
        Assert.AreEqual(0x29B1, PacketCodec.Crc16(Encoding.ASCII.GetBytes("123456789")));

    [Test]
    public void CommandRoundTripsAndRejectsDamage()
    {
        var sent = new PilotCommand { Sequence = 7, RollDeg = -12.5f, PitchDeg = 8.25f, YawRateDegPerSec = -90f, Throttle = 0.4f, Flags = CommandFlags.Arm };
        var b = new byte[PacketCodec.CommandSize];
        PacketCodec.WriteCommand(sent, b);
        Assert.IsTrue(PacketCodec.TryReadCommand(b, out var got));
        Assert.AreEqual(sent, got);
        Assert.AreEqual(0x44, b[0]);
        for (int i = 0; i < b.Length; i++)
        {
            b[i] ^= 0x10;
            Assert.IsFalse(PacketCodec.TryReadCommand(b, out _), $"byte {i}");
            b[i] ^= 0x10;
        }
        Assert.IsFalse(PacketCodec.TryReadTelemetry(b, out _));
    }

    [Test]
    public void TelemetryRoundTrips()
    {
        var b = new byte[PacketCodec.TelemetrySize];
        PacketCodec.WriteTelemetry(new Telemetry { Sequence = 3, LastCommandSequence = 9, RollDeg = -1.5f, YawDeg = 359.999f, AltitudeM = 12.34f, ClimbRateMps = -0.7f, BatteryVolts = 16.1f, State = DroneState.Failsafe }, b);
        Assert.IsTrue(PacketCodec.TryReadTelemetry(b, out var t));
        Assert.AreEqual(9, t.LastCommandSequence);
        Assert.AreEqual(-1.5f, t.RollDeg, 0.01f);
        Assert.AreEqual(0f, t.YawDeg, 0.01f);
        Assert.AreEqual(12.34f, t.AltitudeM, 0.01f);
        Assert.AreEqual(16.1f, t.BatteryVolts, 0.001f);
        Assert.AreEqual(DroneState.Failsafe, t.State);
    }

    [Test]
    public void BadNumbersBecomeZero()
    {
        var b = new byte[PacketCodec.CommandSize];
        PacketCodec.WriteCommand(new PilotCommand { RollDeg = float.NaN, Throttle = float.NaN }, b);
        Assert.IsTrue(PacketCodec.TryReadCommand(b, out var c));
        Assert.AreEqual(0f, c.RollDeg);
        Assert.AreEqual(0f, c.Throttle);
    }

    [Test]
    public void SequenceComparisonSurvivesWrapping()
    {
        Assert.IsTrue(PacketCodec.IsNewer(0, uint.MaxValue));
        Assert.IsFalse(PacketCodec.IsNewer(5, 5));
    }
}

public class FlightTests
{
    const float Dt = 0.02f;
    PilotControls controls;
    SimulatedDrone drone;
    uint sequence;

    [SetUp]
    public void SetUp()
    {
        controls = new PilotControls(new ControlSettings());
        drone = new SimulatedDrone();
        sequence = 0;
    }

    PilotCommand Fly(float seconds, PilotInputState input = default)
    {
        PilotCommand c = default;
        for (int i = 0; i < seconds / Dt; i++)
        {
            c = controls.Update(input, drone.State, Dt);
            c.Sequence = ++sequence;
            drone.Receive(c);
            drone.Step(Dt);
        }
        return c;
    }

    void Coast(float seconds) { for (int i = 0; i < seconds / Dt; i++) drone.Step(Dt); }

    void ArmAndClimb()
    {
        Fly(1.2f, new PilotInputState { ArmHeld = true });
        Assert.AreEqual(DroneState.Armed, drone.State);
        Fly(2f, new PilotInputState { LeftY = 0.6f });
        Assert.Greater(drone.Y, 1f);
    }

    [Test]
    public void ArmingNeedsAHold()
    {
        Fly(0.5f, new PilotInputState { ArmHeld = true });
        Assert.AreEqual(DroneState.Disarmed, drone.State);
    }

    [Test]
    public void ArmingDoesNotSpinUpUntilStickIsRaised()
    {
        Fly(1.2f, new PilotInputState { ArmHeld = true });
        Assert.AreEqual(0f, Fly(1f).Throttle);
        Assert.AreEqual(0f, drone.Y);
    }

    [Test]
    public void ArmingWithStickRaisedDoesNotLaunchUntilItIsRecentered()
    {
        Assert.AreEqual(0f, Fly(2f, new PilotInputState { ArmHeld = true, LeftY = 1f }).Throttle);
        Assert.AreEqual(DroneState.Armed, drone.State);
        Assert.AreEqual(0f, drone.Y);
        Fly(0.1f);
        Assert.Greater(Fly(1f, new PilotInputState { LeftY = 1f }).Throttle, 0f);
        Assert.Greater(drone.Y, 0f);
    }

    [Test]
    public void SticksMoveTheDroneTheRightWay()
    {
        ArmAndClimb();
        Fly(1f, new PilotInputState { RightY = 1f });
        Assert.Greater(drone.Z, 0.5f, "forward");
        Assert.Less(drone.ReadTelemetry().PitchDeg, 0f, "nose down");
        float x = drone.X;
        Fly(1f, new PilotInputState { RightX = 1f });
        Assert.Greater(drone.X, x + 0.5f, "right");
        Fly(1f, new PilotInputState { LeftX = 1f });
        Assert.That(drone.ReadTelemetry().YawDeg, Is.InRange(45f, 135f), "clockwise");
    }

    [Test]
    public void ForwardFollowsHeading()
    {
        ArmAndClimb();
        Fly(1f, new PilotInputState { LeftX = 1f }); // about 90 degrees: facing east
        Fly(1f, new PilotInputState { RightY = 1f });
        Assert.Greater(drone.X, 0.5f);
        Assert.Less(System.Math.Abs(drone.Z), 0.3f);
    }

    [Test]
    public void KillStopsMotorsAndNeedsANewArmGesture()
    {
        ArmAndClimb();
        Fly(0.5f, new PilotInputState { KillHeld = true, ArmHeld = true });
        Assert.AreEqual(DroneState.Disarmed, drone.State);
        Fly(4f, new PilotInputState { ArmHeld = true });
        Assert.AreEqual(DroneState.Disarmed, drone.State);
    }

    [Test]
    public void LostLinkLandsGentlyAndDisarms()
    {
        ArmAndClimb();
        Coast(1.5f);
        Assert.AreEqual(DroneState.Failsafe, drone.State);
        float worst = 0f;
        for (int i = 0; i < 3000 && drone.State != DroneState.Disarmed; i++)
        {
            drone.Step(Dt);
            worst = System.Math.Min(worst, drone.VelocityY);
        }
        Assert.AreEqual(DroneState.Disarmed, drone.State);
        Assert.AreEqual(0f, drone.Y);
        Assert.Greater(worst, -1.5f);
    }

    [Test]
    public void PilotRegainsControlAfterAShortDropout()
    {
        ArmAndClimb();
        Coast(1f);
        Fly(0.2f);
        Assert.AreEqual(DroneState.Armed, drone.State);
    }

    [Test]
    public void RestartedAppCannotTakeOverAFlyingDrone()
    {
        ArmAndClimb();
        Coast(1f);
        controls = new PilotControls(new ControlSettings());
        sequence = 0;
        Fly(1.5f, new PilotInputState { ArmHeld = true });
        Assert.AreEqual(DroneState.Failsafe, drone.State);
        Assert.IsFalse(controls.ArmRequested);
    }

    [Test]
    public void OldPacketsAreIgnored()
    {
        ArmAndClimb();
        drone.Receive(new PilotCommand { Sequence = 1, Flags = CommandFlags.Kill });
        Assert.AreEqual(DroneState.Armed, drone.State);
    }

    [Test]
    public void UnansweredArmRequestIsDropped()
    {
        controls.Update(new PilotInputState { ArmHeld = true }, DroneState.Disarmed, 1.1f);
        Assert.IsTrue(controls.ArmRequested);
        controls.Update(default, null, 1.1f);
        Assert.IsFalse(controls.ArmRequested);
    }
}
