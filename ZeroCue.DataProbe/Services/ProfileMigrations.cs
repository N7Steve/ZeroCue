using System;
using ZeroCue.DataProbe.Models;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>Brings a profile read from disk or an import up to the current format.</summary>
    public static class ProfileMigrations
    {
        public const int OldestSupportedFormatVersion = 1;

        /// <summary>Inner stick deadzone that earlier versions left configured in the firmware.</summary>
        private const double FormerFirmwareStickDeadzone = 8.0;

        public static bool IsSupported(int formatVersion) =>
            formatVersion >= OldestSupportedFormatVersion && formatVersion <= ScufProfile.CurrentFormatVersion;

        public static void Upgrade(ScufProfile profile)
        {
            // Format 1 had one curve for both triggers and one for both sticks. Files without a
            // FormatVersion field deserialize with the current default, so the missing right-side
            // fields, not the number, decide whether the copy is needed.
            if (profile.RightTriggerCurve == null)
            {
                profile.RightTriggerCurve = profile.TriggerCurve;
                profile.RightTriggerCustomCurveX = (double[]?)profile.CustomCurveX?.Clone();
                profile.RightTriggerCustomCurveY = (double[]?)profile.CustomCurveY?.Clone();
            }

            if (profile.RightStickCurve == null)
            {
                profile.RightStickCurve = profile.StickCurve;
                profile.RightStickCustomCurveX = (double[]?)profile.StickCustomCurveX?.Clone();
                profile.RightStickCustomCurveY = (double[]?)profile.StickCustomCurveY?.Clone();
            }

            // Format 2 had one deadzone pair for both sticks and none for the triggers (the
            // left trigger fields then keep their defaults: no deadzone).
            profile.RightStickDeadzoneMinPercent ??= profile.StickDeadzoneMinPercent;
            profile.RightStickDeadzoneMaxPercent ??= profile.StickDeadzoneMaxPercent;
            profile.RightTriggerDeadzoneMinPercent ??= profile.TriggerDeadzoneMinPercent;
            profile.RightTriggerDeadzoneMaxPercent ??= profile.TriggerDeadzoneMaxPercent;

            // Up to format 3 both motors shared one strength, and the firmware removed the first 8 %
            // of stick travel before the app saw it. The app now receives the whole travel, so a
            // smaller deadzone in such a profile would let a resting stick drift.
            profile.RightRumbleIntensity ??= profile.RumbleIntensity;
            if (profile.LeftStickMode == null)
            {
                profile.LeftStickMode = StickOutputSettings.Gamepad;
                profile.StickDeadzoneMinPercent = RaiseDeadzone(profile.StickDeadzoneMinPercent, profile.StickDeadzoneMaxPercent);
                profile.RightStickDeadzoneMinPercent = RaiseDeadzone(profile.RightStickDeadzoneMinPercent.Value, profile.RightStickDeadzoneMaxPercent.Value);
            }

            profile.RightStickMode ??= StickOutputSettings.Gamepad;

            profile.FormatVersion = ScufProfile.CurrentFormatVersion;
        }

        /// <summary>Stays below an unusually small outer limit, so the pair remains valid.</summary>
        private static double RaiseDeadzone(double min, double max) =>
            Math.Max(min, Math.Min(FormerFirmwareStickDeadzone, max - 1.0));
    }
}
