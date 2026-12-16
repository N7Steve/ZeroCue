namespace ZeroCue.DataProbe.Services
{
    /// <summary>
    /// Decides whether a wireless handshake is worth trying from the receiver's radio link state.
    /// With the controller off, the full handshake sends 40 commands and then waits for a timeout.
    /// </summary>
    internal sealed class WirelessLinkGate
    {
        /// <summary>
        /// Only an explicit "no controller" skips the handshake, and even then one attempt in this
        /// many runs in full, so a receiver that misreports its link cannot block the connection.
        /// </summary>
        internal const int FullAttemptEvery = 6;

        internal const byte NotLinked = 0x00;

        private int _consecutiveSkips;

        /// <param name="linkState">Value reported by the receiver, or null when it did not answer.</param>
        public bool ShouldHandshake(byte? linkState)
        {
            if (linkState != NotLinked || _consecutiveSkips >= FullAttemptEvery - 1)
            {
                _consecutiveSkips = 0;
                return true;
            }

            _consecutiveSkips++;
            return false;
        }

        public void Reset() => _consecutiveSkips = 0;
    }
}
