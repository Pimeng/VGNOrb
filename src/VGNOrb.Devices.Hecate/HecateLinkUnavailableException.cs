namespace VGNOrb.Devices.Hecate;

/// <summary>
/// Raised when the HECATE transport is healthy but the headset itself is not linked
/// (receiver present, headset switched off or not paired) or did not answer the
/// battery query. It is deliberately not a transport fault: the HID handle stays
/// open so the next poll can succeed as soon as the headset comes back.
/// </summary>
public sealed class HecateLinkUnavailableException : IOException
{
    public HecateLinkUnavailableException(string message)
        : base(message)
    {
    }
}
