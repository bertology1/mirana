using Windows.ApplicationModel;
using Windows.Services.Store;

namespace GameAtlas.App.Services;

/// <summary>Package-level features: start with Windows, Store updates, version, home-app support.</summary>
public static class SystemIntegration
{
    private const string StartupTaskId = "GameAtlasStartup"; // matches Package.appxmanifest

    public static string Version
    {
        get
        {
            try
            {
                var v = Package.Current.Id.Version;
                return $"{v.Major}.{v.Minor}.{v.Build}";
            }
            catch (InvalidOperationException)
            {
                return typeof(SystemIntegration).Assembly.GetName().Version?.ToString(3) ?? "dev";
            }
        }
    }

    /// <summary>The package version, e.g. 0.4.0.0 (the assembly version when not packaged).</summary>
    public static System.Version FullVersion
    {
        get
        {
            try
            {
                var v = Package.Current.Id.Version;
                return new System.Version(v.Major, v.Minor, v.Build, v.Revision);
            }
            catch (InvalidOperationException)
            {
                return typeof(SystemIntegration).Assembly.GetName().Version ?? new System.Version(0, 0);
            }
        }
    }

    /// <summary>Store install, a sideloaded test package (CI), or a development run without a package.</summary>
    public static GameAtlas.Core.Navigation.BuildKind BuildKind
    {
        get
        {
            if (IsStoreInstall) return GameAtlas.Core.Navigation.BuildKind.Store;
            try { _ = Package.Current.Id; return GameAtlas.Core.Navigation.BuildKind.Test; }
            catch (InvalidOperationException) { return GameAtlas.Core.Navigation.BuildKind.Dev; }
        }
    }

    /// <summary>The Windows full screen experience (and its Home app setting) needs Windows 11 24H2.</summary>
    public static bool SupportsFullScreenExperience => Environment.OSVersion.Version.Build >= 26100;

    public static async Task<bool?> GetStartWithWindowsAsync()
    {
        try
        {
            var task = await StartupTask.GetAsync(StartupTaskId);
            return task.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
        }
        catch (Exception)
        {
            return null; // not running as a package
        }
    }

    /// <summary>Returns the new state, or null when Windows (or the user's policy) didn't allow it.</summary>
    public static async Task<bool?> SetStartWithWindowsAsync(bool enabled)
    {
        try
        {
            var task = await StartupTask.GetAsync(StartupTaskId);
            if (!enabled)
            {
                task.Disable();
                return false;
            }
            var state = await task.RequestEnableAsync();
            return state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public enum UpdateCheck { UpToDate, Available, NotFromStore, Failed }

    /// <summary>True when installed from the Microsoft Store (false for CI test builds and development).</summary>
    public static bool IsStoreInstall
    {
        get
        {
            try { return Package.Current.SignatureKind == PackageSignatureKind.Store; }
            catch (InvalidOperationException) { return false; }
        }
    }

    public static async Task<(UpdateCheck Result, IReadOnlyList<StorePackageUpdate> Updates)> CheckStoreUpdatesAsync()
    {
        if (!IsStoreInstall) return (UpdateCheck.NotFromStore, []);
        try
        {
            var context = StoreContext.GetDefault();
            var updates = await context.GetAppAndOptionalStorePackageUpdatesAsync();
            return (updates.Count > 0 ? UpdateCheck.Available : UpdateCheck.UpToDate, updates.ToList());
        }
        catch (Exception e) when (e.HResult == unchecked((int)0x80070490) /* ERROR_NOT_FOUND */)
        {
            return (UpdateCheck.NotFromStore, []);
        }
        catch (Exception)
        {
            return (UpdateCheck.Failed, []);
        }
    }

    /// <summary>Downloads and installs Store updates. Windows restarts GameAtlas when done.</summary>
    public static async Task<bool> InstallStoreUpdatesAsync(IReadOnlyList<StorePackageUpdate> updates, nint hwnd, Action<double>? progress = null)
    {
        try
        {
            var context = StoreContext.GetDefault();
            WinRT.Interop.InitializeWithWindow.Initialize(context, hwnd);
            var operation = context.RequestDownloadAndInstallStorePackageUpdatesAsync(updates);
            if (progress is not null) operation.Progress = (_, status) => progress(status.TotalDownloadProgress);
            var result = await operation;
            return result.OverallState == StorePackageUpdateState.Completed;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
