using System;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>Settings of one rendered lighting frame. Colours are scaled by brightness when rendered.</summary>
    public sealed record LightingSettings(string Effect, byte Red, byte Green, byte Blue, double Brightness, int Speed);

    /// <summary>Renders host-side lighting effects into the controller's LED frame.</summary>
    public static class LightingEffects
    {
        public const string Static = "Static";
        public const string Breathing = "Breathing";
        public const string ColorCycle = "ColorCycle";
        public const string Wave = "Wave";

        public const int MinSpeed = 1;
        public const int MaxSpeed = 100;
        public const int DefaultSpeed = 50;

        public const int LedCount = 9;

        /// <summary>Nine red values, then nine green, then nine blue.</summary>
        public const int FrameLength = LedCount * 3;

        private const double SlowestPeriodSeconds = 12.0;
        private const double FastestPeriodSeconds = 2.0;
        private const double BreathingFloor = 0.08;

        public static readonly string[] All = { Static, Breathing, ColorCycle, Wave };

        public static bool IsKnown(string? effect) => Array.IndexOf(All, effect) >= 0;

        public static string Normalize(string? effect) => IsKnown(effect) ? effect! : Static;

        /// <summary>Seconds one full cycle takes; a higher speed shortens it.</summary>
        public static double GetPeriodSeconds(int speed)
        {
            double t = (Math.Clamp(speed, MinSpeed, MaxSpeed) - MinSpeed) / (double)(MaxSpeed - MinSpeed);
            return SlowestPeriodSeconds * Math.Pow(FastestPeriodSeconds / SlowestPeriodSeconds, t);
        }

        public static byte[] Render(LightingSettings settings, double elapsedSeconds)
        {
            var frame = new byte[FrameLength];
            double brightness = Math.Clamp(settings.Brightness, 0.0, 1.0);
            double phase = elapsedSeconds / GetPeriodSeconds(settings.Speed);
            for (var led = 0; led < LedCount; led++)
            {
                var (r, g, b) = settings.Effect switch
                {
                    Breathing => Scale(settings, BreathingFloor + ((1.0 - BreathingFloor) * (0.5 + (0.5 * Math.Cos(phase * 2.0 * Math.PI))))),
                    ColorCycle => FromHue(phase),
                    Wave => FromHue(phase + (led / (double)LedCount)),
                    _ => Scale(settings, 1.0)
                };
                frame[led] = ToByte(r * brightness);
                frame[LedCount + led] = ToByte(g * brightness);
                frame[(LedCount * 2) + led] = ToByte(b * brightness);
            }

            return frame;
        }

        private static (double R, double G, double B) Scale(LightingSettings settings, double factor) =>
            (settings.Red * factor, settings.Green * factor, settings.Blue * factor);

        // Truncates like the static colour path always did, so both show the same shade.
        private static byte ToByte(double value) => (byte)Math.Clamp(value, 0.0, 255.0);

        private static (double R, double G, double B) FromHue(double hue)
        {
            double h = (hue - Math.Floor(hue)) * 6.0;
            double rising = (h - Math.Floor(h)) * 255.0;
            double falling = 255.0 - rising;
            return (int)h switch
            {
                0 => (255.0, rising, 0.0),
                1 => (falling, 255.0, 0.0),
                2 => (0.0, 255.0, rising),
                3 => (0.0, falling, 255.0),
                4 => (rising, 0.0, 255.0),
                _ => (255.0, 0.0, falling)
            };
        }
    }
}
