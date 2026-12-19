using System.Text.RegularExpressions;
using Izotope.Core.Constants;

namespace Izotope.Core.Tests;

public sealed class VersionTests
{
    [Fact]
    public void Number_has_0_0_N_format()
    {
        Assert.Matches(@"^0\.0\.\d+$", AppVersion.Number);
        Assert.NotEqual("1", AppVersion.Number);
    }

    [Fact]
    public void CommitShort_is_7_hex_or_empty()
    {
        var value = AppVersion.CommitShort;
        Assert.True(value.Length == 0 || Regex.IsMatch(value, "^[0-9a-f]{7}$"));
    }

    [Fact]
    public void Commit_is_40_hex_or_empty()
    {
        var value = AppVersion.Commit;
        Assert.True(value.Length == 0 || Regex.IsMatch(value, "^[0-9a-f]{40}$"));
    }

    [Fact]
    public void CommitShort_is_prefix_of_commit()
    {
        var commit = AppVersion.Commit;
        var expected = commit.Length > 7 ? commit[..7] : commit;
        Assert.Equal(expected, AppVersion.CommitShort);
    }
}
