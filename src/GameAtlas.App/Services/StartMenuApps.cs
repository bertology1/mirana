using System.Security.Cryptography;
using System.Text;
using GameAtlas.Core.Models;
using Windows.Management.Deployment;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Streams;

namespace GameAtlas.App.Services;

/// <summary>An app in the Start menu, as Add app lists it (#74).</summary>
public sealed record StartApp(string Name, LaunchTarget Launch, string Kind, Func<Task<IRandomAccessStream?>> Icon);

/// <summary>
/// The apps in the Start menu (#74): Store and other packaged apps from the user's packages, and desktop programs
/// from the Start menu's shortcuts, each with its own icon from Windows. Icons are saved as PNGs in Game Atlas's
/// data folder when an app is added, so Apps shows them offline.
/// </summary>
public static class StartMenuApps
{
    public static async Task<IReadOnlyList<StartApp>> ListAsync()
    {
        var apps = new Dictionary<string, StartApp>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var package in new PackageManager().FindPackagesForUser(string.Empty))
            {
                if (package.IsFramework || package.IsResourcePackage) continue;
                IReadOnlyList<Windows.ApplicationModel.Core.AppListEntry> entries;
                try { entries = await package.GetAppListEntriesAsync(); }
                catch (Exception) { continue; }
                foreach (var entry in entries)
                {
                    var name = entry.DisplayInfo.DisplayName;
                    if (string.IsNullOrWhiteSpace(name) || entry.AppUserModelId.StartsWith("mshroom.GameAtlas", StringComparison.OrdinalIgnoreCase)) continue;
                    var info = entry.DisplayInfo;
                    apps.TryAdd(name, new StartApp(name, new AppxLaunch(entry.AppUserModelId), "Store app", async () =>
                    {
                        try { return await info.GetLogo(new Windows.Foundation.Size(96, 96)).OpenReadAsync(); }
                        catch (Exception) { return null; }
                    }));
                }
            }
        }
        catch (Exception ex) { CrashLog.Write("Add app: packages", ex); }

        foreach (var folder in StartMenuFolders())
        {
            IEnumerable<string> links;
            try { links = Directory.EnumerateFiles(folder, "*.lnk", SearchOption.AllDirectories); }
            catch (Exception) { continue; }
            foreach (var link in links)
            {
                var name = Path.GetFileNameWithoutExtension(link);
                if (IsNoise(name)) continue;
                apps.TryAdd(name, new StartApp(name, new ExeLaunch(link, [], null), "Program", () => ThumbnailAsync(link)));
            }
        }
        return apps.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>The icon Windows shows for a program file (.exe or .lnk), at the jumbo size (256) so Apps tiles stay sharp (#96).</summary>
    public static async Task<IRandomAccessStream?> ThumbnailAsync(string path)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            return await file.GetThumbnailAsync(ThumbnailMode.SingleItem, 256, ThumbnailOptions.ResizeThumbnail);
        }
        catch (Exception) { return null; }
    }

    /// <summary>Saves an app's icon as a PNG in the data folder; null when Windows has none.</summary>
    public static async Task<string?> SaveIconAsync(StartApp app, string dataDir)
    {
        try
        {
            using var stream = await app.Icon();
            if (stream is null) return null;
            var dir = Path.Combine(dataDir, "app-icons");
            Directory.CreateDirectory(dir);
            var key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(Core.Navigation.AppsCatalog.IdFor(app.Launch))))[..16];
            var path = Path.Combine(dir, key + ".png");
            var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
            var bitmap = await decoder.GetSoftwareBitmapAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied);
            using var output = new InMemoryRandomAccessStream();
            var encoder = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, output);
            encoder.SetSoftwareBitmap(bitmap);
            await encoder.FlushAsync();
            output.Seek(0);
            await using (var file = File.Create(path))
                await output.AsStreamForRead().CopyToAsync(file);
            return path;
        }
        catch (Exception ex) { CrashLog.Write("Add app: icon", ex); return null; }
    }

    private static IEnumerable<string> StartMenuFolders()
    {
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\Start Menu\Programs");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs");
    }

    /// <summary>Uninstallers, help files and readmes that sit next to programs in the Start menu.</summary>
    private static bool IsNoise(string name) =>
        name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) || name.Contains("readme", StringComparison.OrdinalIgnoreCase)
        || name.Contains("help", StringComparison.OrdinalIgnoreCase) || name.Contains("documentation", StringComparison.OrdinalIgnoreCase);
}
