using System;
using System.Collections.Generic;

namespace ZeroCue.DataProbe.Models
{
    /// <summary>Builds the steps of a key tap inserted into a macro without recording it.</summary>
    public static class MacroTap
    {
        public const int DefaultDelayMs = 50;

        // Macro outputs are sampled once per input frame: a press and a release with no time
        // between them would never be sent.
        public const int MinDelayMs = 20;

        /// <summary>
        /// Down and Up steps for a keyboard target. The Up step keeps the delay too, so a
        /// repeating macro releases the key long enough to press it again.
        /// </summary>
        public static IReadOnlyList<MacroStep> CreateKeyTap(string target, int delayMs)
        {
            var delay = ClampDelay(delayMs);
            return new[]
            {
                new MacroStep { InputKind = MacroInputKinds.Keyboard, Target = target, Action = MacroActions.Down, DelayMs = delay },
                new MacroStep { InputKind = MacroInputKinds.Keyboard, Target = target, Action = MacroActions.Up, DelayMs = delay }
            };
        }

        /// <summary>Delay for the step before the tap: the last recorded step has none.</summary>
        public static int SeparatePreviousStep(int previousDelayMs, int delayMs)
        {
            return previousDelayMs > 0 ? previousDelayMs : ClampDelay(delayMs);
        }

        private static int ClampDelay(int delayMs) => Math.Clamp(delayMs, MinDelayMs, 60000);
    }
}
