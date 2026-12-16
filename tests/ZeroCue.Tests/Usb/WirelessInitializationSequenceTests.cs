using ZeroCue.DataProbe.Services;
using Xunit;

namespace ZeroCue.Tests.Usb;

public class WirelessInitializationSequenceTests
{
    [Fact]
    public void RepeatedRadioReports_AreExactRepeatsOfAnEarlierKeptRadioReport()
    {
        var entries = WirelessInitializationSequence.Entries;
        for (var index = 0; index < entries.Length; index++)
        {
            var entry = entries[index];
            if (!entry.RepeatedRadioReport)
            {
                continue;
            }

            Assert.StartsWith("0209", entry.PayloadHex);
            var hasEarlierKeptCopy = false;
            for (var earlier = 0; earlier < index; earlier++)
            {
                if (!entries[earlier].RepeatedRadioReport &&
                    string.Equals(entries[earlier].PayloadHex, entry.PayloadHex, StringComparison.OrdinalIgnoreCase))
                {
                    hasEarlierKeptCopy = true;
                    break;
                }
            }

            Assert.True(hasEarlierKeptCopy, $"Entry {index} ({entry.PayloadHex}) is marked repeated but no earlier kept entry sends the same payload.");
        }
    }

    [Fact]
    public void CapturedUserSettings_AreNotReplayed()
    {
        // Auto-off (0D) and the firmware deadzones and curves belong to the user, not to the capture.
        Assert.DoesNotContain(WirelessInitializationSequence.Reports, report =>
            report.Payload64[1] == 0x09 && report.Payload64[2] == 0x01 && report.Payload64[3] is 0x0D or (>= 0x7A and <= 0x81) or (>= 0xDB and <= 0xDE));
        Assert.DoesNotContain(WirelessInitializationSequence.Reports, report =>
            report.Payload64[2] == 0x0D && report.Payload64[3] == 0x01 && report.Payload64[4] == 0x2B);

        // The LED endpoint opened by the capture is still needed by every colour write.
        Assert.Contains(WirelessInitializationSequence.Reports, report =>
            report.Payload64[1] == 0x09 && report.Payload64[2] == 0x0D && report.Payload64[3] == 0x00 && report.Payload64[4] == 0x01);
    }

    [Fact]
    public void Reports_SkipOnlyTheMarkedEntries_AndKeepCaptureOrder()
    {
        var entries = WirelessInitializationSequence.Entries;
        var expected = entries
            .Where(entry => !entry.ProfileSetting)
            .Where(entry => !WirelessInitializationSequence.SkipRepeatedRadioReports || !entry.RepeatedRadioReport)
            .Select(entry => entry.PayloadHex)
            .ToList();

        Assert.Equal(106, entries.Length);
        Assert.Equal(13, entries.Count(entry => entry.RepeatedRadioReport));
        Assert.Equal(expected.Count, WirelessInitializationSequence.Reports.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            var payloadHex = expected[i];
            var reportPrefix = Convert.ToHexString(WirelessInitializationSequence.Reports[i].Payload64.AsSpan(0, payloadHex.Length / 2));
            Assert.Equal(payloadHex, reportPrefix, ignoreCase: true);
        }
    }
}
