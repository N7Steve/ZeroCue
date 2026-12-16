using System;
using System.Buffers.Binary;

namespace ZeroCue.DataProbe.Services
{
    public enum BatteryChargeState
    {
        Unknown,
        Discharging,
        Charging,
        Full
    }

    /// <summary>Decodes property responses (01 channel 02 status value…) and unsolicited events (03 channel 01 …).</summary>
    public static class ScufReports
    {
        private const int ResponseValueOffset = 4;

        /// <summary>The value bytes of a successful property read, or an empty span.</summary>
        public static ReadOnlySpan<byte> GetPropertyValue(ReadOnlySpan<byte> response)
        {
            return response.Length > ResponseValueOffset
                && response[0] == 0x01
                && response[2] == ScufCommands.ReadOpcode
                && response[3] == 0x00
                    ? response[ResponseValueOffset..]
                    : ReadOnlySpan<byte>.Empty;
        }

        /// <summary>Same as <see cref="GetPropertyValue"/>, for async code; null when there is no value.</summary>
        public static byte[]? CopyPropertyValue(byte[] response)
        {
            var value = GetPropertyValue(response);
            return value.IsEmpty ? null : value.ToArray();
        }

        /// <summary>Battery level in percent; the device reports tenths of a percent.</summary>
        public static int? DecodeBatteryLevel(ReadOnlySpan<byte> value)
        {
            if (value.Length < 2)
            {
                return null;
            }

            int tenths = BinaryPrimitives.ReadUInt16LittleEndian(value);
            return tenths is > 0 and <= 1000 ? (int)Math.Round(tenths / 10.0) : null;
        }

        public static BatteryChargeState DecodeChargeState(ReadOnlySpan<byte> value)
        {
            if (value.IsEmpty)
            {
                return BatteryChargeState.Unknown;
            }

            return value[0] switch
            {
                0 or 2 => BatteryChargeState.Discharging,
                1 => BatteryChargeState.Charging,
                3 => BatteryChargeState.Full,
                _ => BatteryChargeState.Unknown
            };
        }

        public static string? DecodeFirmwareVersion(ReadOnlySpan<byte> value)
        {
            return value.Length < 4
                ? null
                : $"{value[0]}.{value[1]}.{BinaryPrimitives.ReadUInt16LittleEndian(value[2..])}";
        }

        /// <summary>
        /// Reads a property-change event: 03, channel, 01, property, 00, value. Button (02) and
        /// trigger (0A) events share the report ID and are rejected here.
        /// </summary>
        public static bool TryReadPropertyEvent(ReadOnlySpan<byte> frame, out ScufProperty property, out ReadOnlySpan<byte> value)
        {
            if (frame.Length < 7 || frame[0] != 0x03 || frame[2] != 0x01)
            {
                property = default;
                value = default;
                return false;
            }

            property = (ScufProperty)frame[3];
            value = frame[5..];
            return true;
        }
    }
}
