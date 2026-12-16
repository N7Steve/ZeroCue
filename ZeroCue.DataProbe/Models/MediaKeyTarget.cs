using System;
using System.Collections.Generic;
using System.Linq;

namespace ZeroCue.DataProbe.Models
{
    /// <summary>A media key that can be used as a mapping or macro target.</summary>
    /// <param name="Target">Name stored in profiles; matches Avalonia's <c>Key</c> names.</param>
    /// <param name="LabelKey">Localization key of the friendly name.</param>
    /// <param name="IconKind">Material icon shown instead of a key glyph.</param>
    public sealed record MediaKey(string Target, string LabelKey, string IconKind);

    /// <summary>
    /// Media key targets. Their virtual-key codes live in <c>KeyboardSimulator.GetVirtualKey</c>.
    /// </summary>
    public static class MediaKeyTarget
    {
        public static readonly IReadOnlyList<MediaKey> All = new[]
        {
            new MediaKey("MediaPreviousTrack", "MediaPreviousTrack", "SkipPrevious"),
            new MediaKey("MediaPlayPause", "MediaPlayPause", "PlayPause"),
            new MediaKey("MediaNextTrack", "MediaNextTrack", "SkipNext"),
            new MediaKey("MediaStop", "MediaStop", "Stop"),
            new MediaKey("VolumeMute", "VolumeMute", "VolumeOff"),
            new MediaKey("VolumeDown", "VolumeDown", "VolumeMinus"),
            new MediaKey("VolumeUp", "VolumeUp", "VolumePlus")
        };

        public static MediaKey? Find(string? target)
        {
            return All.FirstOrDefault(key => string.Equals(key.Target, target, StringComparison.Ordinal));
        }

        public static bool IsMediaKey(string? target) => Find(target) != null;
    }
}
