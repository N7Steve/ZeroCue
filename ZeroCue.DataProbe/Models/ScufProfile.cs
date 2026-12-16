using System.Collections.Generic;
using System.Linq;

namespace ZeroCue.DataProbe.Models
{
    public class ScufProfile
    {
        // 2: the right trigger and the right stick have their own curves.
        // 3: deadzones for each trigger and for each stick.
        // 4: one strength per motor, lighting effects, sticks as mouse. From here on the stick
        //    deadzones are the only ones; older profiles relied on a hidden 8 % in the firmware.
        public const int CurrentFormatVersion = 4;

        public int FormatVersion { get; set; } = CurrentFormatVersion;
        public string Name { get; set; } = "Default";
        public string LinkedAppPath { get; set; } = string.Empty;
        public List<string> LinkedAppPaths { get; set; } = new List<string>();
        public string ShiftModifierButton { get; set; } = "SAX_L";

        // Iluminacion y Eco
        public byte RgbRed { get; set; } = 0;
        public byte RgbGreen { get; set; } = 255;
        public byte RgbBlue { get; set; } = 255;
        public ushort RgbBrightness { get; set; } = 750;
        public string LightingEffect { get; set; } = "Static";
        public int LightingSpeed { get; set; } = 50;

        // RumbleIntensity is the left motor (both motors up to format 3).
        public byte RumbleIntensity { get; set; } = 100;
        public byte? RightRumbleIntensity { get; set; }
        public bool EcoMode { get; set; } = false;
        // The unprefixed curve and deadzone fields are the left trigger and the left stick (older
        // formats shared them between both sides). Right-side fields are null until migrated.
        public string TriggerCurve { get; set; } = "Lineal";
        public double[] CustomCurveX { get; set; } = new double[] { 0.0, 0.25, 0.5, 0.75, 1.0 };
        public double[] CustomCurveY { get; set; } = new double[] { 0.0, 0.25, 0.5, 0.75, 1.0 };
        public string? RightTriggerCurve { get; set; }
        public double[]? RightTriggerCustomCurveX { get; set; }
        public double[]? RightTriggerCustomCurveY { get; set; }
        public double TriggerDeadzoneMinPercent { get; set; } = 0.0;
        public double TriggerDeadzoneMaxPercent { get; set; } = 100.0;
        public double? RightTriggerDeadzoneMinPercent { get; set; }
        public double? RightTriggerDeadzoneMaxPercent { get; set; }
        public double StickDeadzoneMinPercent { get; set; } = 8.0;
        public double StickDeadzoneMaxPercent { get; set; } = 100.0;
        public string StickCurve { get; set; } = "Lineal";
        public double[] StickCustomCurveX { get; set; } = new double[] { 0.0, 0.25, 0.5, 0.75, 1.0 };
        public double[] StickCustomCurveY { get; set; } = new double[] { 0.0, 0.25, 0.5, 0.75, 1.0 };
        public string? RightStickCurve { get; set; }
        public double[]? RightStickCustomCurveX { get; set; }
        public double[]? RightStickCustomCurveY { get; set; }
        public double? RightStickDeadzoneMinPercent { get; set; }
        public double? RightStickDeadzoneMaxPercent { get; set; }

        // What each stick drives ("Gamepad" or "Mouse"). Null until migrated from formats 1 to 3.
        public string? LeftStickMode { get; set; }
        public string? RightStickMode { get; set; }
        public int LeftStickMouseSensitivity { get; set; } = 40;
        public int RightStickMouseSensitivity { get; set; } = 40;
        public bool LeftStickMouseInvertY { get; set; } = false;
        public bool RightStickMouseInvertY { get; set; } = false;

        // Normal Layer
        public Dictionary<string, string> PaddleRemapTable { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> GKeyRemapTable { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> ButtonRemapTable { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, Dictionary<string, string>> AdvancedRemapTable { get; set; } = new Dictionary<string, Dictionary<string, string>>();
        public Dictionary<string, Dictionary<string, int>> AdvancedGestureDelayMs { get; set; } = new Dictionary<string, Dictionary<string, int>>();
        public Dictionary<string, MacroDefinition> Macros { get; set; } = new Dictionary<string, MacroDefinition>();
        public Dictionary<string, MacroDefinition> MacroLibrary { get; set; } = new Dictionary<string, MacroDefinition>();

        // Shift Layer
        public Dictionary<string, string> ShiftPaddleRemapTable { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> ShiftGKeyRemapTable { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> ShiftButtonRemapTable { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, Dictionary<string, string>> ShiftAdvancedRemapTable { get; set; } = new Dictionary<string, Dictionary<string, string>>();
        public Dictionary<string, Dictionary<string, int>> ShiftAdvancedGestureDelayMs { get; set; } = new Dictionary<string, Dictionary<string, int>>();

        public List<string> GetLinkedAppPaths()
        {
            var paths = new List<string>();
            if (!string.IsNullOrWhiteSpace(LinkedAppPath))
            {
                paths.Add(LinkedAppPath);
            }

            if (LinkedAppPaths != null)
            {
                paths.AddRange(LinkedAppPaths.Where(path => !string.IsNullOrWhiteSpace(path)));
            }

            return paths
                .Distinct(System.StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
