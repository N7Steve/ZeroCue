using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>
    /// Streams animated lighting frames during one controller session. A static colour needs no
    /// stream, so the loop then sleeps until <see cref="Notify"/> is called.
    /// </summary>
    public sealed class LightingEffectRunner
    {
        private const int MaxConsecutiveFailures = 5;

        private readonly Func<LightingSettings> _getSettings;
        private readonly Func<byte[], CancellationToken, Task> _writeFrame;
        private readonly Action<string> _logger;
        private readonly TimeSpan _interval;
        private readonly SemaphoreSlim _signal = new(0, 1);

        public LightingEffectRunner(
            Func<LightingSettings> getSettings,
            Func<byte[], CancellationToken, Task> writeFrame,
            Action<string> logger,
            TimeSpan interval)
        {
            _getSettings = getSettings;
            _writeFrame = writeFrame;
            _logger = logger;
            _interval = interval;
        }

        /// <summary>Tells the loop that the effect changed.</summary>
        public void Notify()
        {
            try
            {
                if (_signal.CurrentCount == 0)
                {
                    _signal.Release();
                }
            }
            catch (SemaphoreFullException)
            {
                // Another caller signalled first.
            }
        }

        public async Task RunAsync(CancellationToken ct)
        {
            var failures = 0;
            var animating = false;
            long startedAt = 0;
            byte[]? lastFrame = null;
            while (!ct.IsCancellationRequested)
            {
                var settings = _getSettings();
                var isStatic = settings.Effect == LightingEffects.Static;
                if (isStatic && !animating)
                {
                    await _signal.WaitAsync(ct).ConfigureAwait(false);
                    continue;
                }

                if (!animating)
                {
                    animating = true;
                    startedAt = Stopwatch.GetTimestamp();
                    _logger($"[RGB] Effect {settings.Effect} started intervalMs={_interval.TotalMilliseconds:F0}.");
                }

                var frame = LightingEffects.Render(settings, Stopwatch.GetElapsedTime(startedAt).TotalSeconds);
                try
                {
                    if (lastFrame == null || !frame.AsSpan().SequenceEqual(lastFrame))
                    {
                        await _writeFrame(frame, ct).ConfigureAwait(false);
                        lastFrame = frame;
                    }

                    failures = 0;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastFrame = null;
                    if (++failures >= MaxConsecutiveFailures)
                    {
                        _logger($"[RGB] WARN effect stopped after {failures} failed frames: {ex.Message}");
                        return;
                    }
                }

                // The frame after switching back to Static restores the solid colour.
                if (isStatic && failures == 0)
                {
                    animating = false;
                    lastFrame = null;
                    _logger("[RGB] Effect stopped; static colour restored.");
                    continue;
                }

                await Task.Delay(_interval, ct).ConfigureAwait(false);
            }
        }
    }
}
