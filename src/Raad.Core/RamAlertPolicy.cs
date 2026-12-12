namespace Raad.Core;

/// <summary>Decides when high RAM is worth a notification: it must last, and alerts are spaced out.</summary>
public sealed class RamAlertPolicy
{
    private readonly double _thresholdPercent;
    private readonly TimeSpan _sustain;
    private readonly TimeSpan _cooldown;
    private DateTime? _aboveSince;
    private DateTime? _lastAlert;

    public RamAlertPolicy(double thresholdPercent, TimeSpan sustain, TimeSpan cooldown)
    {
        _thresholdPercent = thresholdPercent;
        _sustain = sustain;
        _cooldown = cooldown;
    }

    public bool ShouldAlert(double usedPercent, DateTime now)
    {
        if (usedPercent < _thresholdPercent)
        {
            _aboveSince = null;
            return false;
        }

        _aboveSince ??= now;
        if (now - _aboveSince < _sustain) return false;
        if (_lastAlert is { } last && now - last < _cooldown) return false;

        _lastAlert = now;
        return true;
    }
}
