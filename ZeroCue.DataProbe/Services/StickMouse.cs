using System;
using System.Diagnostics;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>What one stick drives: the virtual pad, or the mouse pointer.</summary>
    public sealed record StickOutputSettings(string Mode, int MouseSensitivity, bool InvertMouseY)
    {
        public const string Gamepad = "Gamepad";
        public const string Mouse = "Mouse";
        public const int MinSensitivity = 1;
        public const int MaxSensitivity = 100;
        public const int DefaultSensitivity = 40;

        public static StickOutputSettings Default { get; } = new(Gamepad, DefaultSensitivity, false);

        public bool IsMouse => Mode == Mouse;

        public static bool IsKnownMode(string? mode) => mode is Gamepad or Mouse;

        public static StickOutputSettings Create(string? mode, int sensitivity, bool invertY) =>
            new(mode == Mouse ? Mouse : Gamepad, Math.Clamp(sensitivity, MinSensitivity, MaxSensitivity), invertY);
    }

    /// <summary>
    /// Turns stick deflection into relative pointer movement. It runs once per input frame, so the
    /// pointer stops as soon as frames stop arriving: nothing is left moving on a disconnect.
    /// </summary>
    public sealed class StickMouseMotion
    {
        private const double PixelsPerSecondPerSensitivity = 30.0;

        // A late frame must not turn into a jump across the screen.
        private const double MaxStepSeconds = 0.05;

        private long _lastTimestamp;
        private double _remainderX;
        private double _remainderY;

        /// <param name="x">Horizontal output, -1..1, right positive, after deadzones and curve.</param>
        /// <param name="y">Vertical output, -1..1, up positive.</param>
        /// <returns>Whole pixels to move, screen axes (down positive).</returns>
        public (int Dx, int Dy) Advance(double x, double y, StickOutputSettings settings, long timestamp)
        {
            var elapsed = _lastTimestamp == 0 ? 0.0 : Stopwatch.GetElapsedTime(_lastTimestamp, timestamp).TotalSeconds;
            _lastTimestamp = timestamp;
            if (x == 0.0 && y == 0.0)
            {
                _remainderX = 0.0;
                _remainderY = 0.0;
                return (0, 0);
            }

            double distance = settings.MouseSensitivity * PixelsPerSecondPerSensitivity * Math.Clamp(elapsed, 0.0, MaxStepSeconds);
            _remainderX += x * distance;
            _remainderY += (settings.InvertMouseY ? y : -y) * distance;
            int dx = (int)_remainderX;
            int dy = (int)_remainderY;
            _remainderX -= dx;
            _remainderY -= dy;
            return (dx, dy);
        }

        public void Reset()
        {
            _lastTimestamp = 0;
            _remainderX = 0.0;
            _remainderY = 0.0;
        }
    }
}
