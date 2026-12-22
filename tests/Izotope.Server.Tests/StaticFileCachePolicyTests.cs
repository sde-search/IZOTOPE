using Izotope.Server.Services;

namespace Izotope.Server.Tests;

public class StaticFileCachePolicyTests
{
    [Theory]
    [InlineData("index.html", true)]
    [InlineData("version.js", true)]
    [InlineData("cockpit.CSS", true)]
    [InlineData("appsettings.json", true)]
    [InlineData("icon.png", false)]
    [InlineData("sound.mp3", false)]
    public void Revalidated_extensions_cover_ui_files(string file, bool expected)
    {
        Assert.Equal(expected, StaticFileCachePolicy.IsRevalidated(file));
    }
}
