using Avalonia.Input;
using Material.Icons;
using Xunit;
using ZeroCue.DataProbe.Models;
using ZeroCue.DataProbe.Services;

namespace ZeroCue.Tests.Input;

public class MediaKeyTests
{
    public static IEnumerable<object[]> MediaTargets() =>
        MediaKeyTarget.All.Select(key => new object[] { key.Target });

    [Theory]
    [InlineData("MediaPlayPause", 0xB3)]
    [InlineData("MediaNextTrack", 0xB0)]
    [InlineData("MediaPreviousTrack", 0xB1)]
    [InlineData("MediaStop", 0xB2)]
    [InlineData("VolumeMute", 0xAD)]
    [InlineData("VolumeDown", 0xAE)]
    [InlineData("VolumeUp", 0xAF)]
    public void MediaTargetsResolveToTheirVirtualKey(string target, int expected)
    {
        Assert.True(MediaKeyTarget.IsMediaKey(target));
        Assert.Equal((ushort)expected, KeyboardSimulator.GetVirtualKey(target));
    }

    [Fact]
    public void CatalogHoldsTheSevenMediaKeys()
    {
        Assert.Equal(7, MediaKeyTarget.All.Select(key => key.Target).Distinct().Count());
        Assert.False(MediaKeyTarget.IsMediaKey("KeyM"));
        Assert.False(MediaKeyTarget.IsMediaKey(null));
    }

    [Theory]
    [MemberData(nameof(MediaTargets))]
    public void MediaTargetsHaveAnIconInsteadOfTheirRawName(string target)
    {
        var text = MappingIconCatalog.GetFallbackText(target);

        Assert.StartsWith("Icon:", text);
        Assert.True(Enum.TryParse<MaterialIconKind>(text["Icon:".Length..], out _));
        Assert.Null(MappingIconCatalog.GetIconUri(target));
    }

    [Theory]
    [MemberData(nameof(MediaTargets))]
    public void MediaKeysAreNotLatched(string target)
    {
        Assert.False(ToggleHoldTarget.CanToggle(target));

        // A hand-edited profile may still hold such a toggle: it must not leave the key down.
        var latch = new ToggleHoldLatch();
        var frame = new HashSet<string> { ToggleHoldTarget.Create(target) };
        latch.Process(frame);
        Assert.Empty(frame);
        Assert.Equal(0, latch.LatchedCount);
    }

    [Theory]
    [InlineData(Key.MediaPlayPause, "MediaPlayPause")]
    [InlineData(Key.MediaNextTrack, "MediaNextTrack")]
    [InlineData(Key.MediaPreviousTrack, "MediaPreviousTrack")]
    [InlineData(Key.MediaStop, "MediaStop")]
    [InlineData(Key.VolumeMute, "VolumeMute")]
    [InlineData(Key.VolumeDown, "VolumeDown")]
    [InlineData(Key.VolumeUp, "VolumeUp")]
    [InlineData(Key.M, "KeyM")]
    [InlineData(Key.D7, "D7")]
    [InlineData(Key.Back, "Backspace")]
    [InlineData(Key.Return, "Return")]
    public void RecorderUsesTheTargetNames(Key key, string expected)
    {
        Assert.Equal(expected, MacroKeyNames.FromKey(key));
    }

    [Theory]
    [InlineData(Key.OemTilde, 0xC0)]
    [InlineData(Key.OemOpenBrackets, 0xDB)]
    [InlineData(Key.OemCloseBrackets, 0xDD)]
    [InlineData(Key.OemPlus, 0xBB)]
    [InlineData(Key.OemMinus, 0xBD)]
    [InlineData(Key.OemBackslash, 0xE2)]
    [InlineData(Key.PrintScreen, 0x2C)]
    [InlineData(Key.Scroll, 0x91)]
    [InlineData(Key.Pause, 0x13)]
    [InlineData(Key.Apps, 0x5D)]
    public void RecordedKeysResolveAndHaveALabel(Key key, int expected)
    {
        var name = MacroKeyNames.FromKey(key);

        Assert.Equal((ushort)expected, KeyboardSimulator.GetVirtualKey(name));
        Assert.NotEmpty(MappingIconCatalog.GetFallbackText(name));
    }

    [Fact]
    public void InsertedTapIsLongEnoughToBeSampledAndRepeated()
    {
        var steps = MacroTap.CreateKeyTap("VolumeUp", 0);

        Assert.Equal(new[] { MacroActions.Down, MacroActions.Up }, steps.Select(step => step.Action));
        Assert.All(steps, step =>
        {
            Assert.Equal("VolumeUp", step.Target);
            Assert.Equal(MacroInputKinds.Keyboard, step.InputKind);
            Assert.Equal(MacroTap.MinDelayMs, step.DelayMs);
        });
    }

    [Theory]
    [InlineData(0, 50, 50)]
    [InlineData(120, 50, 120)]
    public void InsertedTapKeepsRecordedDelays(int previous, int delay, int expected)
    {
        Assert.Equal(expected, MacroTap.SeparatePreviousStep(previous, delay));
    }

    [Fact]
    public void ProfilesWithMediaTargetsSurviveExportAndImport()
    {
        var profile = new ScufProfile();
        profile.ButtonRemapTable["Start"] = "MediaPlayPause";
        profile.Macros["m"] = new MacroDefinition { Id = "m", Steps = MacroTap.CreateKeyTap("VolumeUp", 50).ToList() };
        ProfileMigrations.Upgrade(profile);
        var path = Path.Combine(Path.GetTempPath(), $"zerocue-media-{Guid.NewGuid():N}.json");

        try
        {
            ProfileTransferService.Export(profile, "Media", path);
            var loaded = ProfileTransferService.ReadImport(path).Profile;

            Assert.Equal("MediaPlayPause", loaded.ButtonRemapTable["Start"]);
            Assert.Equal(new[] { "VolumeUp", "VolumeUp" }, loaded.Macros["m"].Steps.Select(step => step.Target));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TargetNamesAreLocalized()
    {
        try
        {
            LocalizationService.SetLanguage("en");
            Assert.Equal("Play / Pause", TargetDisplayName.Get("MediaPlayPause"));
            Assert.Equal("KeyF", TargetDisplayName.Get("KeyF"));
            Assert.Equal("Toggle hold: KeyF", TargetDisplayName.Get("Toggle:KeyF"));
            Assert.Equal("Load profile: Racing", TargetDisplayName.Get("Action:LoadProfile:Racing"), ignoreCase: true);

            LocalizationService.SetLanguage("es");
            Assert.Equal("Subir volumen", TargetDisplayName.Get("VolumeUp"));
            foreach (var key in MediaKeyTarget.All)
            {
                var spanish = LocalizationService.Get(key.LabelKey);
                LocalizationService.SetLanguage("en");
                var english = LocalizationService.Get(key.LabelKey);
                LocalizationService.SetLanguage("es");
                Assert.NotEqual(english, spanish);
                Assert.NotEqual(key.LabelKey, english);
            }
        }
        finally
        {
            LocalizationService.SetLanguage("en");
        }
    }
}
