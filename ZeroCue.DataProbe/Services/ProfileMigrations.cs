using ZeroCue.DataProbe.Models;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>Brings a profile read from disk or an import up to the current format.</summary>
    public static class ProfileMigrations
    {
        public const int OldestSupportedFormatVersion = 1;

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

            profile.FormatVersion = ScufProfile.CurrentFormatVersion;
        }
    }
}
