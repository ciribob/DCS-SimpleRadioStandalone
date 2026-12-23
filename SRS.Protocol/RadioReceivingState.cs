using System;

namespace SRS.Protocol;

public class RadioReceivingState
{
    public long LastReceivedAt { get; set; }

    public bool IsSecondary { get; set; }
    public bool IsSimultaneous { get; set; }
    public int ReceivedOn { get; set; }

    public bool PlayedEndOfTransmission { get; set; }

    public string SentBy { get; set; }

    public bool IsReceiving => TimeSpan.FromTicks(MonotonicClock.Ticks - LastReceivedAt).TotalMilliseconds < 350;

    public static RadioReceivingState Now(int radio, bool onGuard)
    {
        return new RadioReceivingState
            { ReceivedOn = radio, IsSecondary = onGuard, LastReceivedAt = MonotonicClock.Ticks };
    }
}