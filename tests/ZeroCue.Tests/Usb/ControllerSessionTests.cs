using System.Diagnostics;
using ZeroCue.DataProbe.Services;
using Xunit;

namespace ZeroCue.Tests.Usb;

public class ControllerTelemetryMonitorTests
{
    private readonly Dictionary<ScufProperty, byte[]?> _properties = new()
    {
        [ScufProperty.FirmwareVersion] = new byte[] { 0x00, 0x1C, 0x85, 0x00 },
        [ScufProperty.BatteryLevel] = new byte[] { 0x8E, 0x03 },
        [ScufProperty.BatteryCharge] = new byte[] { 0x02 }
    };

    private readonly List<ScufProperty> _reads = new();
    private readonly List<ControllerTelemetry> _published = new();

    private ControllerTelemetryMonitor Create() => new(
        (property, _) =>
        {
            _reads.Add(property);
            return Task.FromResult(_properties[property]);
        },
        _published.Add,
        _ => { },
        TimeSpan.FromMinutes(1));

    [Fact]
    public async Task PublishesWhatTheControllerReportsAndReadsTheFirmwareOnce()
    {
        var monitor = Create();

        await monitor.PollAsync(CancellationToken.None);
        await monitor.PollAsync(CancellationToken.None);

        Assert.Equal(new ControllerTelemetry(91, BatteryChargeState.Discharging, "0.28.133"), _published[^1]);
        Assert.Single(_reads, ScufProperty.FirmwareVersion);
        Assert.Equal(2, _published.Count); // firmware, then battery; the second poll changed nothing
    }

    [Fact]
    public async Task ARejectedReadKeepsTheLastKnownLevel()
    {
        var monitor = Create();
        await monitor.PollAsync(CancellationToken.None);
        _properties[ScufProperty.BatteryLevel] = null;

        await monitor.PollAsync(CancellationToken.None);

        Assert.Equal(91, _published[^1].BatteryPercent);
    }

    [Fact]
    public void EventsUpdateTheLevelBetweenPolls()
    {
        var monitor = Create();

        Assert.True(monitor.Observe(ScufProperty.BatteryLevel, new byte[] { 0xF4, 0x01 }));
        Assert.True(monitor.Observe(ScufProperty.BatteryCharge, new byte[] { 0x01 }));
        Assert.False(monitor.Observe(ScufProperty.Brightness, new byte[] { 0x01, 0x00 }));

        Assert.Equal(new ControllerTelemetry(50, BatteryChargeState.Charging, null), _published[^1]);
    }

    [Fact]
    public async Task FailedReadsDoNotEndTheSessionWork()
    {
        var reads = 0;
        using var cts = new CancellationTokenSource();
        var monitor = new ControllerTelemetryMonitor(
            (_, _) =>
            {
                if (++reads == 3)
                {
                    cts.Cancel();
                }

                throw new TimeoutException();
            },
            _published.Add,
            _ => { },
            TimeSpan.Zero);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => monitor.RunAsync(cts.Token));

        Assert.Equal(3, reads);
        Assert.Empty(_published);
    }
}

public class LightingEffectTests
{
    private static LightingSettings Settings(string effect, double brightness = 1.0, int speed = 50) =>
        new(effect, 200, 100, 50, brightness, speed);

    [Fact]
    public void StaticUsesOneBlockPerColourScaledByBrightness()
    {
        var frame = LightingEffects.Render(Settings(LightingEffects.Static, brightness: 0.5), 3.0);

        Assert.Equal(27, frame.Length);
        Assert.All(frame[..9], value => Assert.Equal(100, value));
        Assert.All(frame[9..18], value => Assert.Equal(50, value));
        Assert.All(frame[18..], value => Assert.Equal(25, value));
    }

    [Fact]
    public void BreathingDimsTheChosenColourAndComesBack()
    {
        var settings = Settings(LightingEffects.Breathing);
        var period = LightingEffects.GetPeriodSeconds(settings.Speed);

        Assert.Equal(200, LightingEffects.Render(settings, 0)[0]);
        Assert.InRange(LightingEffects.Render(settings, period / 2)[0], 1, 30);
        Assert.InRange(LightingEffects.Render(settings, period)[0], 199, 200);
    }

    [Fact]
    public void WaveGivesEachLedItsOwnHue()
    {
        var frame = LightingEffects.Render(Settings(LightingEffects.Wave), 0);
        var colours = Enumerable.Range(0, 9).Select(led => (frame[led], frame[9 + led], frame[18 + led])).ToList();

        Assert.Equal(9, colours.Distinct().Count());
    }

    [Fact]
    public void SpeedShortensTheCycle()
    {
        Assert.Equal(12.0, LightingEffects.GetPeriodSeconds(1), 6);
        Assert.Equal(2.0, LightingEffects.GetPeriodSeconds(100), 6);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Disco")]
    public void UnknownEffectsFallBackToStatic(string? effect)
    {
        Assert.Equal(LightingEffects.Static, LightingEffects.Normalize(effect));
    }
}

public class LightingEffectRunnerTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task StaticStaysSilentAndSwitchingBackRestoresTheColour()
    {
        var effect = LightingEffects.Static;
        var frames = new List<byte[]>();
        var animated = new TaskCompletionSource();
        using var cts = new CancellationTokenSource();
        var runner = new LightingEffectRunner(
            () => new LightingSettings(Volatile.Read(ref effect), 10, 20, 30, 1.0, 100),
            (frame, _) =>
            {
                lock (frames)
                {
                    frames.Add(frame);
                    if (frames.Count == 3)
                    {
                        animated.TrySetResult();
                    }
                }

                return Task.CompletedTask;
            },
            _ => { },
            TimeSpan.FromMilliseconds(1));

        var run = Task.Run(() => runner.RunAsync(cts.Token));
        await Task.Delay(50);
        lock (frames) Assert.Empty(frames);

        Volatile.Write(ref effect, LightingEffects.ColorCycle);
        runner.Notify();
        await animated.Task.WaitAsync(Timeout);

        Volatile.Write(ref effect, LightingEffects.Static);
        var solid = LightingEffects.Render(new LightingSettings(LightingEffects.Static, 10, 20, 30, 1.0, 100), 0);
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < Timeout)
        {
            lock (frames)
            {
                if (frames[^1].SequenceEqual(solid)) break;
            }

            await Task.Delay(5);
        }

        lock (frames) Assert.Equal(solid, frames[^1]);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(Timeout));
    }

    [Fact]
    public async Task StopsAfterRepeatedFailures()
    {
        var writes = 0;
        var runner = new LightingEffectRunner(
            () => new LightingSettings(LightingEffects.Wave, 0, 0, 0, 1.0, 50),
            (_, _) =>
            {
                writes++;
                throw new IOException("gone");
            },
            _ => { },
            TimeSpan.Zero);

        await runner.RunAsync(CancellationToken.None).WaitAsync(Timeout);

        Assert.Equal(5, writes);
    }
}

public class StickMouseMotionTests
{
    private static readonly StickOutputSettings Mouse = StickOutputSettings.Create(StickOutputSettings.Mouse, 50, false);

    private static long At(double milliseconds) => Stopwatch.Frequency + (long)(Stopwatch.Frequency * milliseconds / 1000.0);

    private static (int Dx, int Dy) Run(StickOutputSettings settings, double x, double y, int frames, double stepMs)
    {
        var motion = new StickMouseMotion();
        int dx = 0, dy = 0;
        for (var frame = 0; frame <= frames; frame++)
        {
            var step = motion.Advance(x, y, settings, At(frame * stepMs));
            dx += step.Dx;
            dy += step.Dy;
        }

        return (dx, dy);
    }

    [Theory]
    [InlineData(1000, 1.0)]
    [InlineData(250, 4.0)]
    public void SpeedDoesNotDependOnThePollingRate(int frames, double stepMs)
    {
        var (dx, dy) = Run(Mouse, 1.0, 0.0, frames, stepMs);

        Assert.InRange(dx, 1498, 1500); // one second at 50 * 30 px/s
        Assert.Equal(0, dy);
    }

    [Fact]
    public void StickUpMovesThePointerUpUnlessInverted()
    {
        Assert.True(Run(Mouse, 0.0, 1.0, 20, 4).Dy < 0);
        Assert.True(Run(Mouse with { InvertMouseY = true }, 0.0, 1.0, 20, 4).Dy > 0);
    }

    [Fact]
    public void ALateFrameDoesNotMakeThePointerJump()
    {
        var motion = new StickMouseMotion();
        motion.Advance(1.0, 0.0, Mouse, At(0));

        Assert.InRange(motion.Advance(1.0, 0.0, Mouse, At(5000)).Dx, 1, 75);
    }

    [Fact]
    public void ReleasingTheStickDropsTheRemainder()
    {
        var motion = new StickMouseMotion();
        motion.Advance(0.1, 0.0, Mouse, At(0));
        motion.Advance(0.1, 0.0, Mouse, At(4));

        Assert.Equal((0, 0), motion.Advance(0.0, 0.0, Mouse, At(8)));
        Assert.Equal((0, 0), motion.Advance(0.1, 0.0, Mouse, At(9)));
    }

    [Fact]
    public void UnknownModesAndOutOfRangeSensitivityAreNormalized()
    {
        Assert.Equal(new StickOutputSettings(StickOutputSettings.Gamepad, 100, true), StickOutputSettings.Create("Joystick", 900, true));
    }
}
