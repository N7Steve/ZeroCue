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
    public void Reports_SkipOnlyTheMarkedRepeats_AndKeepCaptureOrder()
    {
        var entries = WirelessInitializationSequence.Entries;
        var expected = entries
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
