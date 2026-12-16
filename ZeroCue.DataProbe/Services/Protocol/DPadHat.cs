using System;

namespace ZeroCue.DataProbe.Services
{
    [Flags]
    public enum DPadDirections
    {
        None = 0,
        Up = 1,
        Right = 2,
        Down = 4,
        Left = 8
    }

    /// <summary>
    /// D-pad hat in the high nibble of input byte 11: eight positions clockwise from Up, and 8
    /// (0x80) at rest. The odd positions are the diagonals.
    /// </summary>
    public static class DPadHat
    {
        private static readonly DPadDirections[] Positions =
        {
            DPadDirections.Up,
            DPadDirections.Up | DPadDirections.Right,
            DPadDirections.Right,
            DPadDirections.Right | DPadDirections.Down,
            DPadDirections.Down,
            DPadDirections.Down | DPadDirections.Left,
            DPadDirections.Left,
            DPadDirections.Left | DPadDirections.Up
        };

        private static readonly string[] Names =
        {
            "Up", "UpRight", "Right", "DownRight", "Down", "DownLeft", "Left", "UpLeft"
        };

        public static DPadDirections Decode(byte hatByte)
        {
            int position = hatByte >> 4;
            return position < Positions.Length ? Positions[position] : DPadDirections.None;
        }

        public static string GetName(byte hatByte)
        {
            int position = hatByte >> 4;
            return position < Names.Length ? Names[position] : "Neutral";
        }
    }
}
