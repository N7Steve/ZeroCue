using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ZeroCue.DataProbe.Services
{
    public static class KeyboardSimulator
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll", EntryPoint = "MapVirtualKeyExW")]
        private static extern uint MapVirtualKeyEx(uint uCode, uint uMapType, IntPtr dwhkl);

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint idThread);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr lpdwProcessId);

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        private const uint INPUT_KEYBOARD = 1;
        private const uint INPUT_MOUSE = 0;
        private const uint MAPVK_VK_TO_VSC_EX = 4;
        private const uint MOUSEEVENTF_MOVE = 0x0001;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        private const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        private const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
        private const uint MOUSEEVENTF_XDOWN = 0x0080;
        private const uint MOUSEEVENTF_XUP = 0x0100;
        private const uint MOUSEEVENTF_WHEEL = 0x0800;
        private const uint XBUTTON1 = 0x0001;
        private const uint XBUTTON2 = 0x0002;
        private const int WHEEL_DELTA = 120;

        private static readonly KeyEventComposer KeyEvents = new(ResolveScanCode);
        private static readonly SendInputFailureLimiter FailureLimiter = new(TimeSpan.FromSeconds(30));

        public static void KeyDown(string keyName)
        {
            if (TryMouseButton(keyName, true)) return;

            ushort vk = GetVirtualKey(keyName);
            if (vk == 0) return;

            SendKey(KeyEvents.Down(vk));
        }

        public static void KeyUp(string keyName)
        {
            if (TryMouseButton(keyName, false)) return;

            ushort vk = GetVirtualKey(keyName);
            if (vk == 0) return;

            SendKey(KeyEvents.Up(vk));
        }

        private static void SendKey(KeyEvent key)
        {
            Send(new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = key.VirtualKey,
                        wScan = key.ScanCode,
                        dwFlags = key.Flags
                    }
                }
            });
        }

        /// <summary>Scan code in the layout of the foreground window, the one receiving the key.</summary>
        private static uint ResolveScanCode(ushort virtualKey)
        {
            // Thread 0, when there is no foreground window, means the calling thread.
            uint threadId = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
            IntPtr layout = GetKeyboardLayout(threadId);
            if (layout == IntPtr.Zero)
            {
                layout = GetKeyboardLayout(0);
            }

            return MapVirtualKeyEx(virtualKey, MAPVK_VK_TO_VSC_EX, layout);
        }

        private static void Send(INPUT input)
        {
            if (SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>()) == 1)
            {
                return;
            }

            // Windows does not report input blocked by UIPI (an elevated foreground app) here.
            int error = Marshal.GetLastPInvokeError();
            if (FailureLimiter.ShouldReport(Stopwatch.GetElapsedTime(0), out int failures))
            {
                ZeroCueLog.InputMapping($"[INPUT] SendInput failed error={error} failures={failures}.");
            }
        }

        public static void Pulse(string inputName)
        {
            if (inputName == "ScrollUp")
            {
                SendMouse(MOUSEEVENTF_WHEEL, unchecked((uint)WHEEL_DELTA));
                return;
            }

            if (inputName == "ScrollDown")
            {
                SendMouse(MOUSEEVENTF_WHEEL, unchecked((uint)-WHEEL_DELTA));
                return;
            }

            KeyDown(inputName);
            KeyUp(inputName);
        }

        /// <summary>Moves the pointer by a relative offset; Windows applies the user's pointer speed.</summary>
        public static void MoveMouse(int dx, int dy) => SendMouse(MOUSEEVENTF_MOVE, 0, dx, dy);

        private static bool TryMouseButton(string keyName, bool isDown)
        {
            switch (keyName)
            {
                case "MouseLeft":
                    SendMouse(isDown ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP, 0);
                    return true;
                case "MouseRight":
                    SendMouse(isDown ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP, 0);
                    return true;
                case "MouseMiddle":
                    SendMouse(isDown ? MOUSEEVENTF_MIDDLEDOWN : MOUSEEVENTF_MIDDLEUP, 0);
                    return true;
                case "MouseX1":
                    SendMouse(isDown ? MOUSEEVENTF_XDOWN : MOUSEEVENTF_XUP, XBUTTON1);
                    return true;
                case "MouseX2":
                    SendMouse(isDown ? MOUSEEVENTF_XDOWN : MOUSEEVENTF_XUP, XBUTTON2);
                    return true;
                case "ScrollUp" when isDown:
                    SendMouse(MOUSEEVENTF_WHEEL, unchecked((uint)WHEEL_DELTA));
                    return true;
                case "ScrollDown" when isDown:
                    SendMouse(MOUSEEVENTF_WHEEL, unchecked((uint)-WHEEL_DELTA));
                    return true;
                case "ScrollUp":
                case "ScrollDown":
                    return true;
                default:
                    return false;
            }
        }

        private static void SendMouse(uint flags, uint mouseData, int dx = 0, int dy = 0)
        {
            Send(new INPUT
            {
                type = INPUT_MOUSE,
                U = new InputUnion
                {
                    mi = new MOUSEINPUT
                    {
                        dx = dx,
                        dy = dy,
                        mouseData = mouseData,
                        dwFlags = flags
                    }
                }
            });
        }

        internal static ushort GetVirtualKey(string keyName)
        {
            if (TryGetFunctionKey(keyName, out var functionKey))
            {
                return functionKey;
            }

            if (keyName.StartsWith("Key", StringComparison.OrdinalIgnoreCase) &&
                keyName.Length == 4 &&
                char.IsLetter(keyName[3]))
            {
                return (ushort)char.ToUpperInvariant(keyName[3]);
            }

            if (keyName.Length == 1 && char.IsLetterOrDigit(keyName[0]))
            {
                char upper = char.ToUpperInvariant(keyName[0]);
                if (upper >= 'A' && upper <= 'Z') return (ushort)upper;
                if (upper >= '0' && upper <= '9') return (ushort)upper;
            }

            return keyName.ToUpperInvariant() switch
            {
                // The mapping UI and the macro recorder use the Left*/Right* names.
                "LSHIFT" or "LEFTSHIFT" => 0xA0,
                "RSHIFT" or "RIGHTSHIFT" => 0xA1,
                "LCTRL" or "LEFTCTRL" => 0xA2,
                "RCTRL" or "RIGHTCTRL" => 0xA3,
                "LALT" or "LEFTALT" => 0xA4,
                "RALT" or "RIGHTALT" => 0xA5,
                "SPACE" => 0x20,
                "ENTER" => 0x0D,
                "RETURN" => 0x0D,
                "ESCAPE" => 0x1B,
                "BACK" => 0x08,
                "BACKSPACE" => 0x08,
                "TAB" => 0x09,
                "UP" => 0x26,
                "KEYUP" => 0x26,
                "DOWN" => 0x28,
                "KEYDOWN" => 0x28,
                "LEFT" => 0x25,
                "KEYLEFT" => 0x25,
                "RIGHT" => 0x27,
                "KEYRIGHT" => 0x27,
                "DELETE" => 0x2E,
                "INSERT" => 0x2D,
                "HOME" => 0x24,
                "END" => 0x23,
                "PAGEUP" => 0x21,
                "PAGEDOWN" => 0x22,
                "CAPITAL" => 0x14,
                "CAPSLOCK" => 0x14,
                "LWIN" => 0x5B,
                "RWIN" => 0x5C,
                "D0" => 0x30,
                "D1" => 0x31,
                "D2" => 0x32,
                "D3" => 0x33,
                "D4" => 0x34,
                "D5" => 0x35,
                "D6" => 0x36,
                "D7" => 0x37,
                "D8" => 0x38,
                "D9" => 0x39,
                "NUMPAD0" => 0x60,
                "NUMPAD1" => 0x61,
                "NUMPAD2" => 0x62,
                "NUMPAD3" => 0x63,
                "NUMPAD4" => 0x64,
                "NUMPAD5" => 0x65,
                "NUMPAD6" => 0x66,
                "NUMPAD7" => 0x67,
                "NUMPAD8" => 0x68,
                "NUMPAD9" => 0x69,
                "MULTIPLY" => 0x6A,
                "ADD" => 0x6B,
                "SUBTRACT" => 0x6D,
                "DECIMAL" => 0x6E,
                "NUMPADDECIMAL" => 0x6E,
                "DIVIDE" => 0x6F,
                "NUMLOCK" => 0x90,
                "OEMTILDE" => 0xC0,
                "OEMOPENBRACKETS" => 0xDB,
                "OEMCLOSEBRACKETS" => 0xDD,
                "OEMPIPE" => 0xDC,
                "OEMSEMICOLON" => 0xBA,
                "OEMQUOTES" => 0xDE,
                "OEMCOMMA" => 0xBC,
                "OEMPERIOD" => 0xBE,
                "OEMQUESTION" => 0xBF,
                // Not on the mapping keyboard, but the macro recorder captures them. Oem3 and
                // Oem4 are what older builds recorded for OemTilde and OemOpenBrackets.
                "OEM3" => 0xC0,
                "OEM4" => 0xDB,
                "OEM8" => 0xDF,
                "OEMPLUS" => 0xBB,
                "OEMMINUS" => 0xBD,
                "OEMBACKSLASH" => 0xE2,
                "PRINTSCREEN" => 0x2C,
                "SCROLL" => 0x91,
                "PAUSE" => 0x13,
                "APPS" => 0x5D,
                // Media keys (names listed in MediaKeyTarget).
                "VOLUMEMUTE" => 0xAD,
                "VOLUMEDOWN" => 0xAE,
                "VOLUMEUP" => 0xAF,
                "MEDIANEXTTRACK" => 0xB0,
                "MEDIAPREVIOUSTRACK" => 0xB1,
                "MEDIASTOP" => 0xB2,
                "MEDIAPLAYPAUSE" => 0xB3,
                _ => 0
            };
        }

        /// <summary>F1..F24 map to VK_F1 (0x70)..VK_F24 (0x87).</summary>
        private static bool TryGetFunctionKey(string keyName, out ushort virtualKey)
        {
            virtualKey = 0;
            if (keyName.Length is < 2 or > 3
                || (keyName[0] != 'F' && keyName[0] != 'f')
                || !int.TryParse(keyName.AsSpan(1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number)
                || number < 1
                || number > 24)
            {
                return false;
            }

            virtualKey = (ushort)(0x70 + number - 1);
            return true;
        }
    }
}
