using Raad.Core;

namespace Raad.Tests;

public sealed class HibernationTests
{
    private const long Gb = 1L << 30;

    [Theory]
    [InlineData(null, null, HibernationMode.Off)]
    [InlineData(0, 2, HibernationMode.Off)]
    [InlineData(1, null, HibernationMode.Full)]   // Windows' default when HiberFileType is missing
    [InlineData(1, 2, HibernationMode.Full)]
    [InlineData(1, 1, HibernationMode.Reduced)]
    public void Reads_the_mode_from_the_registry_values(int? enabled, int? type, HibernationMode expected) =>
        Assert.Equal(expected, Hibernation.ModeFrom(enabled, type));

    [Fact]
    public void Desktops_are_advised_to_turn_it_off_and_laptops_to_keep_it()
    {
        var desktop = new HibernationStatus(HibernationMode.Full, 6 * Gb, true, HasBattery: false, 16 * Gb);
        var laptop = desktop with { HasBattery = true };
        Assert.Equal(HibernationMode.Off, desktop.Recommended);
        Assert.False(desktop.IsRecommended);
        Assert.Equal(HibernationMode.Full, laptop.Recommended);
        Assert.True(laptop.IsRecommended);
    }

    [Fact]
    public void Estimates_the_file_size_from_ram()
    {
        var status = new HibernationStatus(HibernationMode.Off, 0, false, false, 10 * Gb);
        Assert.Equal(4 * Gb, status.EstimatedBytes(HibernationMode.Full));
        Assert.Equal(2 * Gb, status.EstimatedBytes(HibernationMode.Reduced));
        Assert.Equal(0, status.EstimatedBytes(HibernationMode.Off));
    }

    private static HibernationStatus Desktop(HibernationMode mode) =>
        new(mode, mode == HibernationMode.Off ? 0 : 6 * Gb, mode != HibernationMode.Off, HasBattery: false, 16 * Gb);

    [Fact]
    public void Turning_off_explains_the_space_the_risks_and_the_way_back()
    {
        var change = Hibernation.Describe(Desktop(HibernationMode.Full), HibernationMode.Off);
        Assert.Contains("freeing about 6.4 GB", change.WhatHappens);   // the bigger of the real file and 40% of RAM
        Assert.Contains(change.Risks, r => r.Contains("power goes out") && r.Contains("unsaved work"));
        Assert.Contains(change.Risks, r => r.Contains("few seconds longer"));
        Assert.Contains("\"Full\"", change.UndoInRaad);
        Assert.Equal("powercfg /hibernate on; powercfg /hibernate /type full", change.UndoCommand);
    }

    [Fact]
    public void Laptops_are_warned_about_the_battery()
    {
        var laptop = Desktop(HibernationMode.Full) with { HasBattery = true };
        var change = Hibernation.Describe(laptop, HibernationMode.Reduced);
        Assert.Contains(change.Risks, r => r.Contains("battery runs out"));
    }

    [Fact]
    public void Turning_on_warns_about_space_and_fast_startup_and_undo_turns_it_off()
    {
        var change = Hibernation.Describe(Desktop(HibernationMode.Off), HibernationMode.Full);
        Assert.Contains(change.Risks, r => r.Contains("6.4 GB of space"));
        Assert.Contains(change.Risks, r => r.Contains("Fast Startup"));
        Assert.DoesNotContain(change.Risks, r => r.Contains("unsaved work"));
        Assert.Equal("powercfg /hibernate off", change.UndoCommand);
    }

    [Fact]
    public void The_message_has_all_three_parts()
    {
        var text = Hibernation.Describe(Desktop(HibernationMode.Full), HibernationMode.Off).ToMessage();
        Assert.Contains("WHAT WILL HAPPEN", text);
        Assert.Contains("RISKS", text);
        Assert.Contains("HOW TO UNDO", text);
        Assert.Contains("Terminal (Admin)", text);
    }

    [Theory]
    [InlineData(HibernationMode.Off, "powercfg /hibernate off")]
    [InlineData(HibernationMode.Reduced, "powercfg /hibernate on && powercfg /hibernate /type reduced")]
    [InlineData(HibernationMode.Full, "powercfg /hibernate on && powercfg /hibernate /type full")]
    public void Builds_the_powercfg_commands(HibernationMode mode, string expected) =>
        Assert.Equal(expected, Hibernation.Commands(mode));
}
