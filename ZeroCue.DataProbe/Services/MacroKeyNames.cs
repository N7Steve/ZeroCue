using Avalonia.Input;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>Target names for the physical keys captured by the macro recorder.</summary>
    public static class MacroKeyNames
    {
        public static string FromKey(Key key)
        {
            if (key is >= Key.A and <= Key.Z)
            {
                return $"Key{key}";
            }

            // Media keys need no entry here: their target names are Avalonia's own key names.
            return key switch
            {
                Key.Back => "Backspace",
                // These values have two enum names and ToString picks the other one.
                Key.OemTilde => "OemTilde",
                Key.OemOpenBrackets => "OemOpenBrackets",
                _ => key.ToString()
            };
        }
    }
}
