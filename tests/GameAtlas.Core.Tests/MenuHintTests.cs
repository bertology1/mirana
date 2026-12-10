namespace GameAtlas.Core.Tests;

/// <summary>
/// The Menu button's game drawer is gone (its rows are all in Game options, X), so Home, Library and Apps must not show a
/// Menu hint, and Menu must not open a drawer (reported on 0.20.594.0).
/// </summary>
public class MenuHintTests
{
    private static string Src(params string[] parts)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "src"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine([dir!, "src", "GameAtlas.App", .. parts]));
    }

    [Theory]
    [InlineData("Views", "HomeView.xaml.cs")]
    [InlineData("Views", "LibraryView.xaml.cs")]
    [InlineData("Views", "AppsView.cs")]
    public void Browse_screens_show_no_Menu_hint(string folder, string file) =>
        Assert.DoesNotContain("\"Menu\")", Src(folder, file));

    [Fact]
    public void Menu_opens_no_drawer()
    {
        var drawers = Src("MainWindow.Drawers.cs");
        Assert.DoesNotContain("DrawerSide.Right", drawers);
        Assert.DoesNotContain("GameAction.Menu", drawers);
    }
}
