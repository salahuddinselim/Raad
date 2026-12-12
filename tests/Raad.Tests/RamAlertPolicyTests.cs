using Raad.Core;

namespace Raad.Tests;

public class RamAlertPolicyTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 12, 0, 0);
    private static RamAlertPolicy Policy() => new(85, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(30));

    [Fact]
    public void Below_threshold_never_alerts()
    {
        var p = Policy();
        Assert.False(p.ShouldAlert(84.9, T0));
        Assert.False(p.ShouldAlert(84.9, T0.AddHours(1)));
    }

    [Fact]
    public void Alerts_only_after_high_ram_lasts()
    {
        var p = Policy();
        Assert.False(p.ShouldAlert(90, T0));
        Assert.False(p.ShouldAlert(90, T0.AddSeconds(119)));
        Assert.True(p.ShouldAlert(90, T0.AddSeconds(120)));
    }

    [Fact]
    public void A_dip_below_threshold_restarts_the_wait()
    {
        var p = Policy();
        p.ShouldAlert(90, T0);
        p.ShouldAlert(80, T0.AddSeconds(60));
        Assert.False(p.ShouldAlert(90, T0.AddSeconds(150)));
        Assert.True(p.ShouldAlert(90, T0.AddSeconds(270)));
    }

    [Fact]
    public void Cooldown_spaces_out_alerts()
    {
        var p = Policy();
        p.ShouldAlert(90, T0);
        Assert.True(p.ShouldAlert(90, T0.AddMinutes(2)));
        Assert.False(p.ShouldAlert(90, T0.AddMinutes(20)));
        Assert.True(p.ShouldAlert(90, T0.AddMinutes(32)));
    }
}
