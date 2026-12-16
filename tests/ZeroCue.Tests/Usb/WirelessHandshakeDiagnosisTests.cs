using ZeroCue.DataProbe.Services;
using Xunit;

namespace ZeroCue.Tests.Usb;

public class WirelessHandshakeDiagnosisTests
{
    [Fact]
    public void First_radio_command_without_ack_means_the_controller_is_silent()
    {
        // Real hardware, controller off: replay always stops at index 40 (02 09 02 11).
        var reports = WirelessInitializationSequence.Reports;
        int firstRadio = reports.TakeWhile(report => report.Payload64[1] == 0x08).Count();

        Assert.Equal(40, firstRadio);
        Assert.Equal(WirelessHandshakeFailure.ControllerSilent, WirelessHandshakeDiagnosis.Classify(reports[firstRadio]));
        Assert.Contains("diagnosis=ControllerSilent answered=40/", WirelessHandshakeDiagnosis.Describe(reports[firstRadio], firstRadio, reports.Count));
    }

    [Fact]
    public void Receiver_command_without_ack_means_the_receiver_is_silent()
    {
        var reports = WirelessInitializationSequence.Reports;

        Assert.Equal(WirelessHandshakeFailure.ReceiverSilent, WirelessHandshakeDiagnosis.Classify(reports[0]));
    }
}
