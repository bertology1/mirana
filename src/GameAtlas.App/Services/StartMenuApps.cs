using System.Security.Cryptography;
using System.Text;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Streams;

namespace GameAtlas.App.Services;

/// <summary>An app in the Start menu, as Add app lists it (#74).</summary>
public sealed record StartApp(string Name, LaunchTarget Launch, string Kind, Func<Task<IRandomAccessStream?>> Icon);

/// <summary>
/// The apps in the Start menu (#74): Store and desktop apps from Windows' own app list (#375, shell:AppsFolder), and
/// any other program with a Start menu shortcut, each with its own icon from Windows. Icons are saved as PNGs in Game Atlas's
/// data folder when an app is added, so Apps shows them offline.
/// </summary>
public static class StartMenuApps
{
    public static async Task<IReadOnlyList<StartApp>> ListAsync()
    {
        var apps = new Dictionary<string, StartApp>(StringComparer.OrdinalIgnoreCase);
        var links = await Task.Run(Links);
        try
        {
            var items = await Task.Run(AppsFolder.List);
            foreach (var item in items)
            {
                if (StartMenuItems.IsNoise(item) || item.Id.StartsWith("mshroom.GameAtlas", StringComparison.OrdinalIgnoreCase)) continue;
                // A desktop program with a Start menu shortcut is added by it, as before, so one already in Apps is recognised.
                var link = item.IsPackaged ? null : links.GetValueOrDefault(item.Name);
                apps.TryAdd(item.Name, link is not null ? FromLink(item.Name, link, item.Id)
                    : new StartApp(item.Name, new AppxLaunch(item.Id), item.IsPackaged ? "Store app" : "Program", () => AppsFolder.IconAsync(item.Id)));
            }
        }
        catch (Exception ex) { CrashLog.Write("Add app: Windows' app list", ex); }

        foreach (var (name, link) in links) apps.TryAdd(name, FromLink(name, link));
        return apps.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>A program by its shortcut; its icon from Windows' list when it's there, else the shortcut's own.</summary>
    private static StartApp FromLink(string name, string link, string? id = null) => new(name, new ExeLaunch(link, [], null), "Program",
        async () => (id is null ? null : await AppsFolder.IconAsync(id)) ?? await ThumbnailAsync(link));

    /// <summary>The programs' shortcuts in the Start menu, by name.</summary>
    private static Dictionary<string, string> Links()
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in StartMenuFolders())
        {
            try
            {
                foreach (var link in Directory.EnumerateFiles(folder, "*.lnk", SearchOption.AllDirectories))
                    if (Path.GetFileNameWithoutExtension(link) is { } name && !StartMenuItems.IsNoise(name)) found.TryAdd(name, link);
            }
            catch (Exception) { } // a folder that can't be read: Windows' list still has its programs
        }
        return found;
    }

    /// <summary>The icon Windows shows for a program file (.exe or .lnk), at the jumbo size (256) so Apps tiles stay sharp (#96).</summary>
    public static async Task<IRandomAccessStream?> ThumbnailAsync(string path)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            return await file.GetThumbnailAsync(ThumbnailMode.SingleItem, 256, ThumbnailOptions.ResizeThumbnail);
        }
        catch (Exception ex) { CrashLog.Note("Add app: icon", $"{Path.GetFileName(path)}: {ex.GetType().Name} 0x{ex.HResult:X8}"); return null; }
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
}
