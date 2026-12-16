using System;
using System.Collections.Generic;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>Fields of one keyboard event, as SendInput's KEYBDINPUT takes them.</summary>
    internal readonly record struct KeyEvent(ushort VirtualKey, ushort ScanCode, uint Flags);

    /// <summary>
    /// Builds key events that carry both the virtual key and the scan code of the physical key.
    /// Desktop apps read the virtual key, so it stays authoritative (KEYEVENTF_SCANCODE would make
    /// Windows ignore it and derive it again from the scan code, which changes the numpad digits
    /// with NumLock off). Games reading Raw Input or DirectInput identify keys by scan code.
    /// </summary>
    internal sealed class KeyEventComposer
    {
        internal const uint ExtendedKeyFlag = 0x0001;
        internal const uint KeyUpFlag = 0x0002;

        private const ushort PrintScreen = 0x2C;
        private const ushort PrintScreenScanCode = 0x37;

        private readonly Func<ushort, uint> _resolveScanCode;
        private readonly Dictionary<ushort, KeyEvent> _heldKeys = new();
        private readonly object _gate = new();

        /// <param name="resolveScanCode">
        /// Virtual key to scan code, in the format of MAPVK_VK_TO_VSC_EX; 0 when there is none.
        /// </param>
        public KeyEventComposer(Func<ushort, uint> resolveScanCode)
        {
            _resolveScanCode = resolveScanCode;
        }

        public KeyEvent Down(ushort virtualKey)
        {
            lock (_gate)
            {
                if (!_heldKeys.TryGetValue(virtualKey, out var key))
                {
                    key = Compose(virtualKey);
                    _heldKeys[virtualKey] = key;
                }

                return key;
            }
        }

        /// <summary>
        /// Releases the same physical key <see cref="Down"/> pressed, even if the keyboard layout
        /// changed in between: a game tracking scan codes would otherwise keep the first one held.
        /// </summary>
        public KeyEvent Up(ushort virtualKey)
        {
            lock (_gate)
            {
                if (!_heldKeys.Remove(virtualKey, out var key))
                {
                    key = Compose(virtualKey);
                }

                return key with { Flags = key.Flags | KeyUpFlag };
            }
        }

        private KeyEvent Compose(ushort virtualKey)
        {
            // Windows maps Print Screen to 0x54, its Alt+SysRq code.
            uint mapped = virtualKey == PrintScreen ? PrintScreenScanCode : _resolveScanCode(virtualKey);
            uint prefix = mapped >> 8;

            // An E1 sequence (Pause) does not fit in one event: send the virtual key alone.
            ushort scanCode = prefix is 0 or 0xE0 ? (ushort)(mapped & 0xFF) : (ushort)0;
            bool extended = prefix == 0xE0 || IsExtendedKey(virtualKey);
            return new KeyEvent(virtualKey, scanCode, extended ? ExtendedKeyFlag : 0);
        }

        /// <summary>
        /// Keys whose extended flag cannot be left to the mapping: for the navigation cluster
        /// MAPVK_VK_TO_VSC_EX returns the numpad's scan code, without the E0 prefix.
        /// </summary>
        private static bool IsExtendedKey(ushort virtualKey) => virtualKey switch
        {
            >= 0x21 and <= 0x28 => true, // PageUp, PageDown, End, Home, arrows
            PrintScreen or 0x2D or 0x2E => true, // PrintScreen, Insert, Delete
            >= 0x5B and <= 0x5D => true, // LWin, RWin, Apps
            0x6F or 0x90 => true, // Numpad divide, NumLock
            0xA3 or 0xA5 => true, // RCtrl, RAlt. RShift is not extended: its scan code is unique.
            >= 0xA6 and <= 0xB7 => true, // Browser, volume, media and launch keys
            _ => false
        };
    }
}
