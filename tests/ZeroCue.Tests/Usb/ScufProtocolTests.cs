using ZeroCue.DataProbe.Services;
using Xunit;

namespace ZeroCue.Tests.Usb;

/// <summary>Acknowledges every command and records it; reads return the configured property values.</summary>
internal sealed class AcknowledgingTransport : IScufRawTransport
{
    private readonly Queue<byte[]> _replies = new();

    public List<byte[]> Written { get; } = new();
    public List<string> Log { get; } = new();
    public Dictionary<ScufProperty, byte[]> Properties { get; } = new();

    public Task WriteReportAsync(byte[] report, CancellationToken ct)
    {
        Written.Add(report);
        var ack = new byte[64];
        ack[0] = 0x01;
        ack[1] = (byte)(report[1] == 0x08 ? 0x00 : 0x01);
        ack[2] = report[2];
        if (report[2] == ScufCommands.ReadOpcode)
        {
            if (Properties.TryGetValue((ScufProperty)report[3], out var value))
            {
                value.CopyTo(ack, 4);
            }
            else
            {
                ack[3] = 0x05; // What the firmware answers for an unsupported property.
            }
        }

        _replies.Enqueue(ack);
        return Task.CompletedTask;
    }

    public Task<(bool Success, int BytesRead)> ReadReportAsync(byte[] buffer, int timeoutMs, CancellationToken ct)
    {
        if (_replies.Count == 0)
        {
            return Task.FromResult((false, 0));
        }

        _replies.Dequeue().CopyTo(buffer, 0);
        return Task.FromResult((true, 64));
    }

    public Task DrainAsync() => Task.CompletedTask;
    public void LogTransport(string message) => Log.Add(message);
}

public class AnalogConfigurationTests
{
    private static string Hex(byte[] report, int length) => Convert.ToHexString(report.AsSpan(0, length));

    [Fact]
    public void ReproducesTheCapturedIcueSequence()
    {
        var sticks = new (byte, byte)[] { (0, 0), (20, 35), (40, 45), (60, 55), (80, 70), (100, 100) };
        var triggers = new (byte, byte)[] { (0, 0), (20, 20), (40, 40), (60, 60), (80, 80), (100, 100) };
        var captured = new AnalogConfiguration(
            new AnalogChannelConfiguration(3, 8, 13, sticks),
            new AnalogChannelConfiguration(3, 8, 13, sticks),
            new AnalogChannelConfiguration(2, 2, 2, triggers),
            new AnalogChannelConfiguration(2, 2, 2, triggers));

        var reports = captured.BuildReports(0x08);

        Assert.All(reports, report => Assert.Equal(64, report.Length));
        Assert.Equal(
            new[]
            {
                "020801800003", "0208017C0008", "020801DD000D",
                "020801810003", "0208017D0008", "020801DE000D",
                "0208017E0002", "0208017A0002", "020801DB0002",
                "0208017F0002", "0208017B0002", "020801DC0002",
                "02080D012B00", "020809010000"
            },
            reports.Take(14).Select(report => Hex(report, 6)));
        Assert.Equal(
            "020806013B00000026000400060000142328" + "2D3C375046646401060000142328" + "2D3C375046646402060000141428"
            + "283C3C5050646403060000141428283C3C50",
            Hex(reports[14], 64));
        Assert.Equal("0208070150646400", Hex(reports[15], 8));
        Assert.Equal("0208050101", Hex(reports[16], 5));
        Assert.Equal(17, reports.Count);
    }

    [Fact]
    public void NeutralLeavesTheInnerTravelAndTheCurveToTheApp()
    {
        var reports = AnalogConfiguration.Neutral.BuildReports(0x09);

        Assert.All(reports, report => Assert.Equal(0x09, report[1]));
        foreach (var property in new[]
        {
            ScufProperty.LeftStickDeadzoneMin, ScufProperty.RightStickDeadzoneMin,
            ScufProperty.LeftTriggerDeadzoneMin, ScufProperty.RightTriggerDeadzoneMin
        })
        {
            Assert.Equal(0, Assert.Single(reports, report => report[2] == 0x01 && report[3] == (byte)property)[5]);
        }

        // Both chunks joined: four channels, six points each, output equal to input.
        var data = reports[14].Skip(8).Concat(reports[15].Skip(4).Take(3)).ToArray();
        Assert.Equal(new byte[] { 0x26, 0x00, 0x04 }, data[..3]);
        for (var channel = 0; channel < 4; channel++)
        {
            var entry = data.AsSpan(3 + (channel * 14), 14).ToArray();
            Assert.Equal(channel, entry[0]);
            Assert.Equal(6, entry[1]);
            for (var point = 0; point < 6; point++)
            {
                Assert.Equal(point * 20, entry[2 + (point * 2)]);
                Assert.Equal(point * 20, entry[3 + (point * 2)]);
            }
        }
    }

    [Fact]
    public void RejectsCurvesTheFirmwareCannotStore()
    {
        var valid = new AnalogChannelConfiguration(2, 0, 0, new (byte, byte)[6]);

        Assert.Throws<ArgumentException>(() => new AnalogConfiguration(
            valid, valid, valid, valid with { Curve = new (byte, byte)[5] }));
    }
}

public class ScufReportsTests
{
    // Responses recorded from an Envision Pro V2 over the receiver.
    private static readonly byte[] BatteryResponse = { 0x01, 0x01, 0x02, 0x00, 0x8E, 0x03, 0x00, 0x00 };
    private static readonly byte[] FirmwareResponse = { 0x01, 0x01, 0x02, 0x00, 0x00, 0x1C, 0x85, 0x00 };

    [Fact]
    public void DecodesRecordedResponses()
    {
        Assert.Equal(91, ScufReports.DecodeBatteryLevel(ScufReports.GetPropertyValue(BatteryResponse)));
        Assert.Equal("0.28.133", ScufReports.DecodeFirmwareVersion(ScufReports.GetPropertyValue(FirmwareResponse)));
    }

    [Fact]
    public void RejectedReadsHaveNoValue()
    {
        byte[] rejected = { 0x01, 0x01, 0x02, 0x05, 0x8E, 0x03, 0x00, 0x00 };

        Assert.True(ScufReports.GetPropertyValue(rejected).IsEmpty);
        Assert.Null(ScufReports.CopyPropertyValue(rejected));
        Assert.Null(ScufReports.DecodeBatteryLevel(ScufReports.GetPropertyValue(rejected)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0xFF, 0xFF)]
    public void ImpossibleBatteryLevelsAreIgnored(byte low, byte high)
    {
        Assert.Null(ScufReports.DecodeBatteryLevel(new[] { low, high }));
    }

    [Theory]
    [InlineData(0, BatteryChargeState.Discharging)]
    [InlineData(1, BatteryChargeState.Charging)]
    [InlineData(2, BatteryChargeState.Discharging)]
    [InlineData(3, BatteryChargeState.Full)]
    [InlineData(9, BatteryChargeState.Unknown)]
    public void DecodesChargeStates(byte value, BatteryChargeState expected)
    {
        Assert.Equal(expected, ScufReports.DecodeChargeState(new[] { value }));
    }

    [Fact]
    public void ReadsPropertyEvents()
    {
        byte[] frame = { 0x03, 0x01, 0x01, 0x0F, 0x00, 0x8E, 0x03, 0x00 };

        Assert.True(ScufReports.TryReadPropertyEvent(frame, out var property, out var value));
        Assert.Equal(ScufProperty.BatteryLevel, property);
        Assert.Equal(91, ScufReports.DecodeBatteryLevel(value));
    }

    [Theory]
    [InlineData(new byte[] { 0x03, 0x01, 0x02, 0x00, 0x00, 0x00, 0x40, 0x00 })] // G5 button event
    [InlineData(new byte[] { 0x03, 0x01, 0x0A, 0x00, 0xFF, 0x03, 0x00, 0x00 })] // trigger event
    [InlineData(new byte[] { 0x06, 0x01, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00 })] // input state
    [InlineData(new byte[] { 0x01, 0x01, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00 })] // ACK
    [InlineData(new byte[] { 0x03, 0x01, 0x01, 0x0F })]                         // cut short
    public void OtherFramesAreNotPropertyEvents(byte[] frame)
    {
        Assert.False(ScufReports.TryReadPropertyEvent(frame, out _, out _));
    }
}

public class DPadHatTests
{
    [Theory]
    [InlineData(0x00, DPadDirections.Up, "Up")]
    [InlineData(0x10, DPadDirections.Up | DPadDirections.Right, "UpRight")]
    [InlineData(0x20, DPadDirections.Right, "Right")]
    [InlineData(0x30, DPadDirections.Right | DPadDirections.Down, "DownRight")]
    [InlineData(0x40, DPadDirections.Down, "Down")]
    [InlineData(0x50, DPadDirections.Down | DPadDirections.Left, "DownLeft")]
    [InlineData(0x60, DPadDirections.Left, "Left")]
    [InlineData(0x70, DPadDirections.Left | DPadDirections.Up, "UpLeft")]
    [InlineData(0x80, DPadDirections.None, "Neutral")]
    [InlineData(0xF0, DPadDirections.None, "Neutral")]
    public void DecodesEveryPosition(byte hat, DPadDirections expected, string name)
    {
        // The low nibble belongs to the right trigger and must not matter.
        Assert.Equal(expected, DPadHat.Decode((byte)(hat | 0x0F)));
        Assert.Equal(name, DPadHat.GetName((byte)(hat | 0x0F)));
    }
}

public class WirelessLinkGateTests
{
    [Fact]
    public void SkipsWhileNoControllerIsLinkedButStillTriesNowAndThen()
    {
        var gate = new WirelessLinkGate();
        var attempts = Enumerable.Range(0, WirelessLinkGate.FullAttemptEvery * 2)
            .Select(_ => gate.ShouldHandshake(WirelessLinkGate.NotLinked))
            .ToList();

        Assert.Equal(2, attempts.Count(attempted => attempted));
        Assert.True(attempts[WirelessLinkGate.FullAttemptEvery - 1]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData((byte)0x01)]
    [InlineData((byte)0x02)]
    public void AnythingElseStartsTheHandshake(byte? linkState)
    {
        Assert.True(new WirelessLinkGate().ShouldHandshake(linkState));
    }
}

public class DeviceModeControllerTests
{
    private static DeviceModeController Create(AcknowledgingTransport transport, ScufProtocolProfile profile) =>
        new(new SemaphoreSlim(1, 1), new ScufAckReader(transport), transport, _ => { }, profile);

    private static string[] Sent(AcknowledgingTransport transport, int length) =>
        transport.Written.Select(report => Convert.ToHexString(report.AsSpan(0, length))).ToArray();

    [Fact]
    public async Task AutoOffWritesTheTimeoutBeforeEnablingIt()
    {
        var transport = new AcknowledgingTransport();

        await Create(transport, ScufProtocolProfile.Wireless).SetSleepTimeoutAsync(5, CancellationToken.None);

        // 300000 ms, the value the controller itself reported for five minutes.
        Assert.Equal(new[] { "0209010E00E0930400", "0209010D0001000000" }, Sent(transport, 9));
    }

    [Fact]
    public async Task NeverOnlyDisablesAutoOff()
    {
        var transport = new AcknowledgingTransport();

        await Create(transport, ScufProtocolProfile.Wired).SetSleepTimeoutAsync(0, CancellationToken.None);

        Assert.Equal(new[] { "0208010D0000" }, Sent(transport, 6));
    }

    [Fact]
    public async Task EachMotorHasItsOwnStrength()
    {
        var transport = new AcknowledgingTransport();

        await Create(transport, ScufProtocolProfile.Wired).SetRumbleIntensityAsync(40, 90, CancellationToken.None);

        Assert.Equal(new[] { "020801840028", "02080185005A" }, Sent(transport, 6));
    }

    [Fact]
    public async Task PropertyReadsReturnTheValueAndDoNotFloodTheLog()
    {
        var transport = new AcknowledgingTransport();
        transport.Properties[ScufProperty.BatteryLevel] = new byte[] { 0x8E, 0x03 };
        var controller = Create(transport, ScufProtocolProfile.Wireless);

        var value = await controller.ReadPropertyAsync(ScufProperty.BatteryLevel, CancellationToken.None);

        Assert.Equal(91, ScufReports.DecodeBatteryLevel(value));
        Assert.Null(await controller.ReadPropertyAsync(ScufProperty.FirmwareVersion, CancellationToken.None));
        Assert.Empty(transport.Log);
    }

    [Fact]
    public async Task MaskingG5NoLongerRewritesTheAnalogResponse()
    {
        var transport = new AcknowledgingTransport();

        await Create(transport, ScufProtocolProfile.Wireless).SuppressG5HardwareEcoToggleAsync(CancellationToken.None);

        Assert.Equal(new[] { "02090D0102", "0209060120", "0209050101" }, Sent(transport, 5));
        var mask = transport.Written[1].AsSpan(8, 32).ToArray();
        Assert.Equal(new[] { 30 }, Enumerable.Range(0, 32).Where(index => mask[index] == 0));
    }

    [Fact]
    public async Task StaticColourFillsOneBlockPerChannel()
    {
        var transport = new AcknowledgingTransport();

        await Create(transport, ScufProtocolProfile.Wireless).SetStaticRgbAsync(1, 2, 3, CancellationToken.None);

        var report = Assert.Single(transport.Written);
        Assert.Equal("020906001B000000", Convert.ToHexString(report.AsSpan(0, 8)));
        Assert.Equal(
            Enumerable.Repeat((byte)1, 9).Concat(Enumerable.Repeat((byte)2, 9)).Concat(Enumerable.Repeat((byte)3, 9)),
            report.Skip(8).Take(27));
    }

    [Fact]
    public async Task WiredInitializationLeavesTheAnalogResponseToTheSettings()
    {
        var transport = new AcknowledgingTransport();

        await Create(transport, ScufProtocolProfile.Wired).InitializeIcueSessionAsync(CancellationToken.None);

        // 0x2B is the curve endpoint; 7A..81 and DB..DE are the deadzone properties.
        Assert.DoesNotContain(transport.Written, report => report[2] == 0x0D && report[3] == 0x01 && report[4] == 0x2B);
        Assert.DoesNotContain(transport.Written, report => report[2] == 0x01 && report[3] is (>= 0x7A and <= 0x81) or (>= 0xDB and <= 0xDE));
        Assert.Contains(transport.Written, report => report[2] == 0x01 && report[3] == 0x03 && report[5] == ScufCommands.SoftwareMode);
    }
}
