using Raad.Core;

namespace Raad.Tests;

public class ProcessGrouperTests
{
    [Fact]
    public void Groups_by_name_sums_memory_and_sorts_largest_first()
    {
        var top = ProcessGrouper.Top(
            [("chrome", 100), ("Chrome", 50), ("node", 120), ("Grammarly", 30)],
            neverClose: [],
            count: 10);

        Assert.Equal(["chrome", "node", "Grammarly"], top.Select(a => a.Name));
        Assert.Equal(150, top[0].Bytes);
        Assert.Equal(2, top[0].Count);
    }

    [Fact]
    public void Excludes_never_close_list_and_windows_parts()
    {
        var top = ProcessGrouper.Top(
            [("explorer", 500), ("dwm", 400), ("svchost", 300), ("msedgewebview2", 250), ("node", 10)],
            neverClose: ["EXPLORER"],
            count: 10);

        Assert.Equal(["node"], top.Select(a => a.Name));
    }

    [Fact]
    public void Limits_to_count()
    {
        var top = ProcessGrouper.Top([("a", 1), ("b", 2), ("c", 3)], [], 2);
        Assert.Equal(["c", "b"], top.Select(a => a.Name));
    }
}
