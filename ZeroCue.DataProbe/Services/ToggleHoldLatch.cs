using System;
using System.Collections.Generic;
using ZeroCue.DataProbe.Models;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>
    /// Latched outputs for "Toggle:" targets. Each frame, every toggle target that was not
    /// active in the previous frame flips its output between held and released; the toggle
    /// targets are consumed and every latched output is added to the frame, so the normal
    /// output stage presses it once and keeps it down until the latch is released.
    /// </summary>
    /// <remarks>
    /// The latch is keyed by output, so two sources mapped to the same toggle share it.
    /// <see cref="Process"/> runs on the input thread; <see cref="ReleaseAll"/> may run on
    /// any thread (teardown, profile load, remap edits).
    /// </remarks>
    internal sealed class ToggleHoldLatch
    {
        private readonly object _gate = new();
        private readonly HashSet<string> _latchedOutputs = new(StringComparer.Ordinal);
        private HashSet<string> _previousActivations = new(StringComparer.Ordinal);
        private HashSet<string> _currentActivations = new(StringComparer.Ordinal);

        /// <summary>
        /// Consumes the toggle targets of a frame, flips the latch of each new activation and
        /// adds every latched output to the frame. Each flip is appended to <paramref name="changes"/>.
        /// </summary>
        public void Process(HashSet<string> frameTargets, List<(string Output, bool IsHeld)>? changes = null)
        {
            lock (_gate)
            {
                _currentActivations.Clear();
                foreach (var target in frameTargets)
                {
                    if (ToggleHoldTarget.IsToggleTarget(target))
                    {
                        _currentActivations.Add(target);
                    }
                }

                foreach (var activation in _currentActivations)
                {
                    frameTargets.Remove(activation);
                    if (_previousActivations.Contains(activation))
                    {
                        continue;
                    }

                    var output = ToggleHoldTarget.GetOutput(activation);
                    if (!ToggleHoldTarget.CanToggle(output))
                    {
                        continue;
                    }

                    var isHeld = _latchedOutputs.Add(output);
                    if (!isHeld)
                    {
                        _latchedOutputs.Remove(output);
                    }

                    changes?.Add((output, isHeld));
                }

                (_previousActivations, _currentActivations) = (_currentActivations, _previousActivations);

                foreach (var output in _latchedOutputs)
                {
                    frameTargets.Add(output);
                }
            }
        }

        /// <summary>
        /// Releases every latched output. Activations still held stay remembered, so a button
        /// that is down during the release does not latch again until it is pressed anew.
        /// </summary>
        /// <returns>The number of outputs that were latched.</returns>
        public int ReleaseAll()
        {
            lock (_gate)
            {
                var count = _latchedOutputs.Count;
                _latchedOutputs.Clear();
                return count;
            }
        }

        public bool IsLatched(string output)
        {
            lock (_gate)
            {
                return _latchedOutputs.Contains(output);
            }
        }

        public int LatchedCount
        {
            get
            {
                lock (_gate)
                {
                    return _latchedOutputs.Count;
                }
            }
        }
    }
}
