using GameAtlas.Core.Platform;
using GameAtlas.Core.Services;
using Windows.Storage;

namespace GameAtlas.App.Services;

public sealed class AppServices
{
    public AppServices()
    {
        var dataDir = DataDirectory();
        Library = new LibraryService(Path.Combine(dataDir, "library.json"), LibraryService.DefaultScanners(Registries.Default));
        Settings = new SettingsStore(Path.Combine(dataDir, "settings.json"));
    }

    public LibraryService Library { get; }
    public SettingsStore Settings { get; }

    /// <summary>The package's LocalFolder when installed as MSIX, %LOCALAPPDATA%\GameAtlas otherwise.</summary>
    private static string DataDirectory()
    {
        try
        {
            return ApplicationData.Current.LocalFolder.Path;
        }
        catch (InvalidOperationException)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameAtlas");
        }
    }
}
