using Xunit;
using ZeroCue.DataProbe.Models;
using ZeroCue.DataProbe.Services;

namespace ZeroCue.Tests.Input;

public class ToggleHoldTargetTests
{
    [Fact]
    public void CreateAndUnwrapRoundTrip()
    {
        var target = ToggleHoldTarget.Create("KeyF");

        Assert.Equal("Toggle:KeyF", target);
        Assert.True(ToggleHoldTarget.IsToggleTarget(target));
        Assert.Equal("KeyF", ToggleHoldTarget.GetOutput(target));
        Assert.Equal("KeyF", ToggleHoldTarget.Unwrap(target));
        Assert.Equal("KeyF", ToggleHoldTarget.Unwrap("KeyF"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Toggle:")]
    [InlineData("KeyF")]
    [InlineData("Macro:abc")]
    public void IsToggleTargetRejectsOtherTargets(string? target)
    {
        Assert.False(ToggleHoldTarget.IsToggleTarget(target));
    }

    [Theory]
    [InlineData("KeyF")]
    [InlineData("LeftShift")]
    [InlineData("F5")]
    [InlineData("MouseLeft")]
    [InlineData("A")]
    [InlineData("LeftTrigger@50")]
    public void CanToggleHoldableOutputs(string output)
    {
        Assert.True(ToggleHoldTarget.CanToggle(output));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Sin Mapeo")]
    [InlineData("Original")]
    [InlineData("Shift")]
    [InlineData("ScrollUp")]
    [InlineData("ScrollDown")]
    [InlineData("MouseMoveUp")]
    [InlineData("Action:EcoMode")]
    [InlineData("Macro:standard:G5:Simple")]
    [InlineData("Toggle:KeyF")]
    public void CannotToggleCommandsOrMomentaryOutputs(string? output)
    {
        Assert.False(ToggleHoldTarget.CanToggle(output));
    }
}

public class ToggleHoldLatchTests
{
    private const string ToggleF = "Toggle:KeyF";

    private static HashSet<string> Frame(params string[] targets) => new(targets, StringComparer.Ordinal);

    [Fact]
    public void FirstPressLatchesAndSecondPressReleases()
    {
        var latch = new ToggleHoldLatch();
        var changes = new List<(string Output, bool IsHeld)>();

        // Press G5: the toggle target is present while the button is down.
        var frame = Frame(ToggleF);
        latch.Process(frame, changes);
        Assert.Equal(new[] { "KeyF" }, frame);
        Assert.Equal(("KeyF", true), Assert.Single(changes));

        // Still holding G5: no new edge, F stays held.
        frame = Frame(ToggleF);
        latch.Process(frame, changes);
        Assert.Equal(new[] { "KeyF" }, frame);
        Assert.Single(changes);

        // Release G5: F stays held for as long as needed.
        for (var i = 0; i < 1000; i++)
        {
            frame = Frame();
            latch.Process(frame, changes);
            Assert.Equal(new[] { "KeyF" }, frame);
        }

        Assert.Single(changes);

        // Press G5 again: F is released.
        frame = Frame(ToggleF);
        latch.Process(frame, changes);
        Assert.Empty(frame);
        Assert.Equal(("KeyF", false), changes[^1]);

        // Release G5: nothing is pressed.
        frame = Frame();
        latch.Process(frame, changes);
        Assert.Empty(frame);
        Assert.Equal(2, changes.Count);
    }

    [Fact]
    public void ToggleTargetsNeverReachTheOutputStage()
    {
        var latch = new ToggleHoldLatch();
        var frame = Frame(ToggleF, "Toggle:Macro:x", "A");

        latch.Process(frame);

        Assert.DoesNotContain(frame, ToggleHoldTarget.IsToggleTarget);
        Assert.Contains("A", frame);
        Assert.Contains("KeyF", frame);
        Assert.False(latch.IsLatched("Macro:x"));
    }

    [Fact]
    public void IndependentTogglesLatchSeparately()
    {
        var latch = new ToggleHoldLatch();

        latch.Process(Frame(ToggleF));
        latch.Process(Frame());
        latch.Process(Frame("Toggle:LeftShift"));
        var frame = Frame();
        latch.Process(frame);

        Assert.Equal(new[] { "KeyF", "LeftShift" }, frame.Order());

        latch.Process(Frame(ToggleF));
        frame = Frame();
        latch.Process(frame);

        Assert.Equal(new[] { "LeftShift" }, frame);
    }

    [Fact]
    public void LatchedOutputMergesWithTheSameDirectMapping()
    {
        var latch = new ToggleHoldLatch();
        latch.Process(Frame(ToggleF));

        // Another button mapped directly to F is pressed and released meanwhile.
        var frame = Frame("KeyF");
        latch.Process(frame);
        Assert.Equal(new[] { "KeyF" }, frame);

        frame = Frame();
        latch.Process(frame);
        Assert.Equal(new[] { "KeyF" }, frame);
    }

    [Fact]
    public void PulsedToggleFlipsOncePerPulse()
    {
        // Press-start/press-release gestures pulse a target for ~55 ms, i.e. several frames.
        var latch = new ToggleHoldLatch();
        for (var i = 0; i < 14; i++)
        {
            latch.Process(Frame(ToggleF));
        }

        latch.Process(Frame());
        Assert.True(latch.IsLatched("KeyF"));

        for (var i = 0; i < 14; i++)
        {
            latch.Process(Frame(ToggleF));
        }

        Assert.False(latch.IsLatched("KeyF"));
    }

    [Fact]
    public void ReleaseAllDropsEveryLatchedOutput()
    {
        var latch = new ToggleHoldLatch();
        latch.Process(Frame(ToggleF, "Toggle:MouseLeft"));

        Assert.Equal(2, latch.ReleaseAll());
        Assert.Equal(0, latch.LatchedCount);

        var frame = Frame();
        latch.Process(frame);
        Assert.Empty(frame);
        Assert.Equal(0, latch.ReleaseAll());
    }

    [Fact]
    public void ButtonHeldDuringReleaseDoesNotLatchAgainUntilPressedAnew()
    {
        var latch = new ToggleHoldLatch();
        latch.Process(Frame(ToggleF));

        // Profile switch or teardown while G5 is still down.
        latch.ReleaseAll();
        var frame = Frame(ToggleF);
        latch.Process(frame);
        Assert.Empty(frame);

        // Release and press again: it latches.
        latch.Process(Frame());
        frame = Frame(ToggleF);
        latch.Process(frame);
        Assert.Equal(new[] { "KeyF" }, frame);
    }

    [Fact]
    public async Task ReleaseAllIsSafeWhileFramesAreProcessed()
    {
        var latch = new ToggleHoldLatch();
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var worker = Task.Run(() =>
        {
            var pressed = false;
            while (!cts.IsCancellationRequested)
            {
                pressed = !pressed;
                latch.Process(pressed ? Frame(ToggleF) : Frame());
            }
        });

        while (!worker.IsCompleted)
        {
            latch.ReleaseAll();
        }

        await worker;
        latch.ReleaseAll();
        Assert.Equal(0, latch.LatchedCount);
    }
}

public class KeyboardSimulatorKeyTests
{
    [Theory]
    [InlineData("F1", 0x70)]
    [InlineData("F5", 0x74)]
    [InlineData("F12", 0x7B)]
    [InlineData("F13", 0x7C)]
    [InlineData("F24", 0x87)]
    [InlineData("LeftShift", 0xA0)]
    [InlineData("RightShift", 0xA1)]
    [InlineData("LeftCtrl", 0xA2)]
    [InlineData("RightCtrl", 0xA3)]
    [InlineData("LeftAlt", 0xA4)]
    [InlineData("RightAlt", 0xA5)]
    [InlineData("LShift", 0xA0)]
    [InlineData("KeyF", 0x46)]
    [InlineData("Space", 0x20)]
    public void MapsKeysOfferedByTheMappingUi(string keyName, int expected)
    {
        Assert.Equal((ushort)expected, KeyboardSimulator.GetVirtualKey(keyName));
    }

    // Every key of the remap dialog's keyboard (RemappingOverlayView.axaml) must send something.
    public static IEnumerable<object[]> MappingUiKeys() =>
        new[]
        {
            "Add", "Backspace", "Capital", "Delete", "Divide", "Escape", "Home", "Insert", "LWin",
            "LeftAlt", "LeftCtrl", "LeftShift", "Multiply", "NumLock", "NumpadDecimal",
            "OemCloseBrackets", "OemComma", "OemOpenBrackets", "OemPeriod", "OemPipe", "OemQuestion",
            "OemQuotes", "OemSemicolon", "OemTilde", "PageUp", "Return", "RightAlt", "RightCtrl",
            "RightShift", "Space", "Subtract", "Tab"
        }
        .Concat(Enumerable.Range(0, 10).Select(i => $"D{i}"))
        .Concat(Enumerable.Range(0, 10).Select(i => $"NumPad{i}"))
        .Concat(Enumerable.Range(1, 12).Select(i => $"F{i}"))
        .Concat(Enumerable.Range('A', 26).Select(c => $"Key{(char)c}"))
        .Select(key => new object[] { key });

    [Theory]
    [MemberData(nameof(MappingUiKeys))]
    public void EveryMappingUiKeyHasAVirtualKey(string keyName)
    {
        Assert.NotEqual((ushort)0, KeyboardSimulator.GetVirtualKey(keyName));
    }

    [Theory]
    [InlineData("F0")]
    [InlineData("F25")]
    [InlineData("Fx")]
    [InlineData("Toggle:KeyF")]
    public void UnknownNamesMapToNoKey(string keyName)
    {
        Assert.Equal((ushort)0, KeyboardSimulator.GetVirtualKey(keyName));
    }
}
