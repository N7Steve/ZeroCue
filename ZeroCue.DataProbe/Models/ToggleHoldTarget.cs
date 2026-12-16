using System;

namespace ZeroCue.DataProbe.Models
{
    /// <summary>
    /// A "Toggle:&lt;output&gt;" target latches its output: the first activation presses
    /// the output and keeps it held, the next activation releases it. The output is
    /// any key, mouse button or virtual-pad input that can be held down.
    /// </summary>
    public static class ToggleHoldTarget
    {
        public const string Prefix = "Toggle:";

        public static bool IsToggleTarget(string? target)
        {
            return !string.IsNullOrEmpty(target)
                && target.Length > Prefix.Length
                && target.StartsWith(Prefix, StringComparison.Ordinal);
        }

        public static string Create(string output)
        {
            return $"{Prefix}{output}";
        }

        public static string GetOutput(string? target)
        {
            return IsToggleTarget(target) ? target![Prefix.Length..] : string.Empty;
        }

        /// <summary>Returns the latched output of a toggle target, or the target itself.</summary>
        public static string Unwrap(string? target)
        {
            return IsToggleTarget(target) ? GetOutput(target) : target ?? string.Empty;
        }

        /// <summary>
        /// True when the output can be held down. Actions, macros, nested toggles, the
        /// Shift modifier, wheel steps, media keys and mouse movement have no held state to latch.
        /// </summary>
        public static bool CanToggle(string? output)
        {
            if (string.IsNullOrWhiteSpace(output))
            {
                return false;
            }

            if (output is "Sin Mapeo" or "Original" or "Shift" or "ScrollUp" or "ScrollDown")
            {
                return false;
            }

            if (output.StartsWith("MouseMove", StringComparison.Ordinal))
            {
                return false;
            }

            // Media keys act once per press; a latched one would only answer every other press.
            if (MediaKeyTarget.IsMediaKey(output))
            {
                return false;
            }

            // Action:, Macro: and Toggle: targets are commands, not holdable outputs.
            return output.IndexOf(':') < 0;
        }
    }
}
