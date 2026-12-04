using System.Text.Json;
using ZeroCue.DataProbe.Models;
using ZeroCue.DataProbe.Services;
using Xunit;

namespace ZeroCue.Tests.Profiles
{
    public class CurveSettingsTests
    {
        [Fact]
        public void LoadCopiesThePoints()
        {
            var points = new[] { 0.0, 0.2, 0.5, 0.8, 1.0 };
            var curve = new CurveSettings(CurveKind.Trigger);
            curve.Load(CurveSettings.Custom, points, points);

            curve.MovePoint(2, 0.5, 0.9);

            Assert.Equal(0.5, points[2]);
            Assert.Equal(0.9, curve.CustomY[2]);
        }

        [Fact]
        public void MovePointKeepsXInOrder()
        {
            var curve = new CurveSettings(CurveKind.Stick);

            curve.MovePoint(2, 0.95, 0.5);
            curve.MovePoint(1, -1, 2);

            Assert.Equal(0.75, curve.CustomX[2]);
            Assert.Equal(0.0, curve.CustomX[1]);
            Assert.Equal(1.0, curve.CustomY[1]);
        }

        [Theory]
        [InlineData(CurveKind.Trigger, "Exponencial", 0.5, 0.2973)]
        [InlineData(CurveKind.Stick, "Precisa", 0.5, 0.3186)]
        [InlineData(CurveKind.Trigger, "Lineal", 0.42, 0.42)]
        public void PresetsDependOnTheKind(CurveKind kind, string preset, double x, double expected)
        {
            Assert.Equal(expected, new CurveSettings(kind).Evaluate(preset, x), 3);
        }

        [Fact]
        public void SidesAreIndependent()
        {
            var left = new CurveSettings(CurveKind.Trigger);
            var right = new CurveSettings(CurveKind.Trigger);
            right.CopyFrom(left);

            left.Preset = "Agresiva";
            left.MovePoint(2, 0.5, 0.1);

            Assert.Equal(CurveSettings.Linear, right.Preset);
            Assert.Equal(0.5, right.CustomY[2]);
        }
    }

    public class ProfileMigrationTests
    {
        [Fact]
        public void FormatOneCopiesTheSharedCurvesToTheRightSide()
        {
            // A format 1 file: one curve for both triggers and one for both sticks.
            const string json = """
                {"FormatVersion":1,"TriggerCurve":"Custom","CustomCurveX":[0,0.25,0.5,0.75,1],"CustomCurveY":[0,0.1,0.2,0.6,1],
                 "StickCurve":"Precisa"}
                """;
            var profile = JsonSerializer.Deserialize<ScufProfile>(json)!;

            ProfileMigrations.Upgrade(profile);

            Assert.Equal(ScufProfile.CurrentFormatVersion, profile.FormatVersion);
            Assert.Equal("Custom", profile.RightTriggerCurve);
            Assert.Equal(profile.CustomCurveY, profile.RightTriggerCustomCurveY);
            Assert.NotSame(profile.CustomCurveY, profile.RightTriggerCustomCurveY);
            Assert.Equal("Precisa", profile.RightStickCurve);
        }

        [Fact]
        public void FilesWithoutAVersionAreMigratedToo()
        {
            var profile = JsonSerializer.Deserialize<ScufProfile>("""{"TriggerCurve":"Agresiva"}""")!;

            ProfileMigrations.Upgrade(profile);

            Assert.Equal("Agresiva", profile.RightTriggerCurve);
        }

        [Fact]
        public void RightSideCurvesAreKept()
        {
            var profile = new ScufProfile { TriggerCurve = "Lineal", RightTriggerCurve = "Exponencial", StickCurve = "Lineal", RightStickCurve = "Agresiva" };

            ProfileMigrations.Upgrade(profile);

            Assert.Equal("Exponencial", profile.RightTriggerCurve);
            Assert.Equal("Agresiva", profile.RightStickCurve);
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(1, true)]
        [InlineData(2, true)]
        [InlineData(3, false)]
        public void SupportedVersions(int version, bool supported)
        {
            Assert.Equal(supported, ProfileMigrations.IsSupported(version));
        }
    }
}
