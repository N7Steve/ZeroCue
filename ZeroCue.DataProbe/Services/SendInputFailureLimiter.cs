using System;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>Limits SendInput failure reports to one per interval, counting the rest.</summary>
    internal sealed class SendInputFailureLimiter
    {
        private readonly TimeSpan _interval;
        private readonly object _gate = new();
        private TimeSpan? _lastReport;
        private int _unreported;

        public SendInputFailureLimiter(TimeSpan interval)
        {
            _interval = interval;
        }

        /// <param name="now">Monotonic time.</param>
        /// <param name="failures">Failures since the last report, this one included.</param>
        public bool ShouldReport(TimeSpan now, out int failures)
        {
            lock (_gate)
            {
                failures = ++_unreported;
                if (_lastReport is { } last && now - last < _interval)
                {
                    return false;
                }

                _lastReport = now;
                _unreported = 0;
                return true;
            }
        }
    }
}
