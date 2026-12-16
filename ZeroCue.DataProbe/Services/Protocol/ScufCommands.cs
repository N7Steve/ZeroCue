using System;
using System.Buffers.Binary;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>
    /// Properties addressed by the read (0x02) and write (0x01) commands. Meanings and evidence
    /// are listed in docs/scuf-protocol.md.
    /// </summary>
    public enum ScufProperty : byte
    {
        Brightness = 0x02,
        OperatingMode = 0x03,
        EcoMode = 0x0B,
        SleepEnabled = 0x0D,
        SleepTimeoutMs = 0x0E,
        BatteryLevel = 0x0F,
        BatteryCharge = 0x10,
        FirmwareVersion = 0x13,

        /// <summary>Receiver only (channel 0x08): whether a controller is linked over the radio.</summary>
        RadioLink = 0x36,
        LeftTriggerDeadzoneMin = 0x7A,
        RightTriggerDeadzoneMin = 0x7B,
        LeftStickDeadzoneMin = 0x7C,
        RightStickDeadzoneMin = 0x7D,
        LeftTriggerCurvePreset = 0x7E,
        RightTriggerCurvePreset = 0x7F,
        LeftStickCurvePreset = 0x80,
        RightStickCurvePreset = 0x81,
        LeftMotorStrength = 0x84,
        RightMotorStrength = 0x85,
        LeftTriggerDeadzoneMax = 0xDB,
        RightTriggerDeadzoneMax = 0xDC,
        LeftStickDeadzoneMax = 0xDD,
        RightStickDeadzoneMax = 0xDE
    }

    /// <summary>Builds 64-byte command reports: 02, channel, opcode, arguments.</summary>
    public static class ScufCommands
    {
        public const byte ReportId = 0x02;
        public const byte WriteOpcode = 0x01;
        public const byte ReadOpcode = 0x02;

        public const byte HardwareMode = 0x01;
        public const byte SoftwareMode = 0x02;

        public static byte[] Build(byte channel, byte opcode, params byte[] arguments)
        {
            var report = new byte[64];
            report[0] = ReportId;
            report[1] = channel;
            report[2] = opcode;
            arguments.CopyTo(report, 3);
            return report;
        }

        public static byte[] Read(byte channel, ScufProperty property) =>
            Build(channel, ReadOpcode, (byte)property);

        public static byte[] Write(byte channel, ScufProperty property, byte value) =>
            Build(channel, WriteOpcode, (byte)property, 0x00, value);

        public static byte[] WriteUInt32(byte channel, ScufProperty property, uint value)
        {
            var report = Build(channel, WriteOpcode, (byte)property, 0x00);
            BinaryPrimitives.WriteUInt32LittleEndian(report.AsSpan(5), value);
            return report;
        }
    }
}
