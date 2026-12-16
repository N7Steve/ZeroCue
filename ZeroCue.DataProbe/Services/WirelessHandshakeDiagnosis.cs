namespace ZeroCue.DataProbe.Services
{
    public enum WirelessHandshakeFailure
    {
        None,

        /// <summary>The USB receiver itself did not acknowledge a command.</summary>
        ReceiverSilent,

        /// <summary>The receiver answered, but the controller did not answer over the radio link.</summary>
        ControllerSilent
    }

    /// <summary>Turns a missing handshake ACK into the side of the link that did not answer.</summary>
    internal static class WirelessHandshakeDiagnosis
    {
        // Receiver commands (02 08) are acknowledged on channel 0x00; commands relayed to
        // the controller over the radio (02 09) are acknowledged on channel 0x01.
        private const byte RadioAckChannel = 0x01;

        public static WirelessHandshakeFailure Classify(WirelessInitializationSequence.InitializationReport unanswered) =>
            unanswered.ExpectedAckChannel == RadioAckChannel
                ? WirelessHandshakeFailure.ControllerSilent
                : WirelessHandshakeFailure.ReceiverSilent;

        /// <summary>Log text; the replay stops at the first missing ACK, so earlier commands were all answered.</summary>
        public static string Describe(WirelessInitializationSequence.InitializationReport unanswered, int index, int total)
        {
            var failure = Classify(unanswered);
            var meaning = failure == WirelessHandshakeFailure.ControllerSilent
                ? "receiver OK, no answer from the controller over the radio (off, asleep, out of range, in USB mode or not paired with this receiver)"
                : "the receiver did not answer over USB";
            return $"Handshake diagnosis={failure} answered={index}/{total} unanswered={unanswered.Name}: {meaning}.";
        }
    }
}
