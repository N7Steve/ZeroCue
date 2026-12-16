using System;
using System.Collections.Generic;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>Response the controller firmware applies to one stick or trigger before reporting it.</summary>
    public sealed record AnalogChannelConfiguration(
        byte CurvePreset,
        byte DeadzoneMinPercent,
        byte DeadzoneMaxPercent,
        IReadOnlyList<(byte X, byte Y)> Curve);

    /// <summary>
    /// The firmware has its own deadzones and six-point curves, which iCUE writes. ZeroCue shapes the
    /// response itself, so it asks the firmware for a linear one: otherwise both stages add up and the
    /// curve shown in the app is not the one the game gets.
    /// </summary>
    public sealed class AnalogConfiguration
    {
        public const int CurvePointCount = 6;

        // Captured next to a linear curve in both iCUE captures (the wired one used 3 for its custom curve).
        private const byte LinearPreset = 0x02;
        private const byte CurveDataType = 0x26;
        private const byte CurveEndpoint = 0x2B;
        private const int FirstChunkDataLength = 56;

        private static readonly (byte X, byte Y)[] LinearCurve =
        {
            (0, 0), (20, 20), (40, 40), (60, 60), (80, 80), (100, 100)
        };

        private static readonly (ScufProperty Preset, ScufProperty Min, ScufProperty Max)[] Channels =
        {
            (ScufProperty.LeftStickCurvePreset, ScufProperty.LeftStickDeadzoneMin, ScufProperty.LeftStickDeadzoneMax),
            (ScufProperty.RightStickCurvePreset, ScufProperty.RightStickDeadzoneMin, ScufProperty.RightStickDeadzoneMax),
            (ScufProperty.LeftTriggerCurvePreset, ScufProperty.LeftTriggerDeadzoneMin, ScufProperty.LeftTriggerDeadzoneMax),
            (ScufProperty.RightTriggerCurvePreset, ScufProperty.RightTriggerDeadzoneMin, ScufProperty.RightTriggerDeadzoneMax)
        };

        private readonly AnalogChannelConfiguration[] _channels;

        public AnalogConfiguration(
            AnalogChannelConfiguration leftStick,
            AnalogChannelConfiguration rightStick,
            AnalogChannelConfiguration leftTrigger,
            AnalogChannelConfiguration rightTrigger)
        {
            _channels = new[] { leftStick, rightStick, leftTrigger, rightTrigger };
            foreach (var channel in _channels)
            {
                if (channel.Curve.Count != CurvePointCount)
                {
                    throw new ArgumentException($"A firmware curve has exactly {CurvePointCount} points.");
                }
            }
        }

        /// <summary>
        /// Linear, without an inner deadzone. The small outer margin only guarantees that a worn or
        /// short-travel stick or trigger still reaches 100 %, which the app could not add back.
        /// </summary>
        public static AnalogConfiguration Neutral { get; } = new(
            new AnalogChannelConfiguration(LinearPreset, 0, 5, LinearCurve),
            new AnalogChannelConfiguration(LinearPreset, 0, 5, LinearCurve),
            new AnalogChannelConfiguration(LinearPreset, 0, 2, LinearCurve),
            new AnalogChannelConfiguration(LinearPreset, 0, 2, LinearCurve));

        /// <summary>The complete command sequence, in the order iCUE sends it.</summary>
        public IReadOnlyList<byte[]> BuildReports(byte channel)
        {
            var reports = new List<byte[]>();
            for (var i = 0; i < _channels.Length; i++)
            {
                var (preset, min, max) = Channels[i];
                reports.Add(ScufCommands.Write(channel, preset, _channels[i].CurvePreset));
                reports.Add(ScufCommands.Write(channel, min, _channels[i].DeadzoneMinPercent));
                reports.Add(ScufCommands.Write(channel, max, _channels[i].DeadzoneMaxPercent));
            }

            var data = BuildCurveData();
            var firstChunk = new byte[5 + FirstChunkDataLength];
            firstChunk[0] = 0x01;
            firstChunk[1] = (byte)data.Length;
            data.AsSpan(0, FirstChunkDataLength).CopyTo(firstChunk.AsSpan(5));
            var secondChunk = new byte[1 + data.Length - FirstChunkDataLength];
            secondChunk[0] = 0x01;
            data.AsSpan(FirstChunkDataLength).CopyTo(secondChunk.AsSpan(1));

            reports.Add(ScufCommands.Build(channel, 0x0D, 0x01, CurveEndpoint));
            reports.Add(ScufCommands.Build(channel, 0x09, 0x01));
            reports.Add(ScufCommands.Build(channel, 0x06, firstChunk));
            reports.Add(ScufCommands.Build(channel, 0x07, secondChunk));
            reports.Add(ScufCommands.Build(channel, 0x05, 0x01, 0x01));
            return reports;
        }

        private byte[] BuildCurveData()
        {
            var data = new List<byte> { CurveDataType, 0x00, (byte)_channels.Length };
            for (var i = 0; i < _channels.Length; i++)
            {
                data.Add((byte)i);
                data.Add(CurvePointCount);
                foreach (var (x, y) in _channels[i].Curve)
                {
                    data.Add(x);
                    data.Add(y);
                }
            }

            return data.ToArray();
        }
    }
}
