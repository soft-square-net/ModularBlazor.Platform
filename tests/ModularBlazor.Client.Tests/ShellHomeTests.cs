using soft.square.net.ModularBlazor.BlzWebClient.Services;
using Xunit;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>"Shell:HomePage": none, one page, or several of which "/" opens the first the user's menu has.</summary>
public class ShellHomeTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" , / ")]
    public void NothingSet_NoHomePage(string? setting)
    {
        var home = new ShellHome(setting);

        Assert.False(home.IsSet);
        Assert.Null(home.PageFor(_ => true));
    }

    [Fact]
    public void OnePage_OpensOnlyWhenTheMenuHasIt()
    {
        var home = new ShellHome("/readers/export/");

        Assert.Equal("readers/export", home.PageFor(page => page == "readers/export"));
        Assert.Null(home.PageFor(_ => false));
    }

    [Fact]
    public void SeveralPages_OpenTheFirstOneTheMenuHas()
    {
        var home = new ShellHome("readers/export, contents/desk");

        Assert.Equal("readers/export", home.PageFor(_ => true));
        Assert.Equal("contents/desk", home.PageFor(page => page == "contents/desk"));
    }
}
