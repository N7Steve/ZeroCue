using System;
using ZeroCue.DataProbe.Models;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>Localized, human-readable name of a stored mapping target.</summary>
    public static class TargetDisplayName
    {
        private const string LoadProfilePrefix = "Action:LoadProfile:";
        private const string LoadProfileHeldPrefix = "Action:LoadProfileHeld:";

        public static string Get(string? target)
        {
            if (string.IsNullOrWhiteSpace(target) || target is "Sin Mapeo" or "None")
            {
                return LocalizationService.Get("Unmapped");
            }

            if (ToggleHoldTarget.IsToggleTarget(target))
            {
                return $"{LocalizationService.Get("ToggleHold")}: {Get(ToggleHoldTarget.GetOutput(target))}";
            }

            if (MediaKeyTarget.Find(target) is { } mediaKey)
            {
                return LocalizationService.Get(mediaKey.LabelKey);
            }

            if (MacroTarget.IsMacroTarget(target))
            {
                return LocalizationService.Get("Macro");
            }

            if (target.StartsWith(LoadProfilePrefix, StringComparison.Ordinal))
            {
                return $"{LocalizationService.Get("LoadProfile")}: {target[LoadProfilePrefix.Length..]}";
            }

            if (target.StartsWith(LoadProfileHeldPrefix, StringComparison.Ordinal))
            {
                return $"{LocalizationService.Get("LoadProfile")}: {target[LoadProfileHeldPrefix.Length..]}";
            }

            return target switch
            {
                "Original" => LocalizationService.Get("Original"),
                "Action:EcoMode" => LocalizationService.Get("ToggleEcoMode"),
                _ => target
            };
        }
    }
}
