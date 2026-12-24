namespace GameAtlas.Core.Navigation;

/// <summary>An entry of Windows' own app list (shell:AppsFolder): its name and the id that opens it.</summary>
public sealed record AppsFolderItem(string Name, string Id)
{
    /// <summary>A packaged (Store) app: its id is family!app. Desktop programs have a path or an id of their own.</summary>
    public bool IsPackaged => Id.IndexOf('!') is > 0 and var at && Stores.XboxUninstall.IsFamilyName(Id[..at]);
}

/// <summary>#375: what Add app and the device maker's app take from Windows' app list, without a capability to list packages.</summary>
public static class StartMenuItems
{
    /// <summary>Uninstallers, help files, readmes and web links that sit next to programs in the Start menu.</summary>
    public static bool IsNoise(AppsFolderItem item) => IsNoise(item.Name) || !item.IsPackaged &&
        (item.Id.Contains("://", StringComparison.Ordinal) || NoiseTypes.Any(t => item.Id.EndsWith(t, StringComparison.OrdinalIgnoreCase)));

    private static readonly string[] NoiseTypes = [".url", ".txt", ".htm", ".html", ".chm", ".pdf", ".rtf"];

    public static bool IsNoise(string name) =>
        new[] { "uninstall", "readme", "help", "documentation" }.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));

    private static readonly string[] MakerIds = ["ArmouryCrate", "LegionSpace", "LegionGo", "MSICenter", "MSI.Center"];
    private static readonly string[] MakerNames = ["Armoury Crate", "Legion Space", "MSI Center"];

    /// <summary>The device maker's app: Armoury Crate, Legion Space or MSI Center M; null when none is installed.</summary>
    public static AppsFolderItem? MakerApp(IEnumerable<AppsFolderItem> items)
    {
        var all = items.Where(i => !IsNoise(i)).ToList();
        return all.FirstOrDefault(i => i.IsPackaged && MakerIds.Any(m => i.Id.Contains(m, StringComparison.OrdinalIgnoreCase)))
            ?? all.FirstOrDefault(i => MakerNames.Any(m => i.Name.StartsWith(m, StringComparison.OrdinalIgnoreCase)));
    }
}
