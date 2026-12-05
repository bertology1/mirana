using System.Runtime.Versioning;
using Microsoft.Win32;

namespace GameAtlas.Core.Platform;

public enum RegistryRoot { CurrentUser, LocalMachine }

/// <summary>Read-only registry access, abstracted so scanners can be tested on any OS.</summary>
public interface IRegistry
{
    string? GetValue(RegistryRoot root, string key, string name);
    IReadOnlyList<string> GetSubKeyNames(RegistryRoot root, string key);
}

[SupportedOSPlatform("windows")]
public sealed class WindowsRegistry : IRegistry
{
    private static RegistryKey Base(RegistryRoot root) => root == RegistryRoot.CurrentUser ? Registry.CurrentUser : Registry.LocalMachine;

    // Some keys (e.g. a device class's Properties) are readable only by SYSTEM: treat them as missing.
    public string? GetValue(RegistryRoot root, string key, string name)
    {
        try
        {
            using var k = Base(root).OpenSubKey(key);
            return k?.GetValue(name)?.ToString();
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    public IReadOnlyList<string> GetSubKeyNames(RegistryRoot root, string key)
    {
        try
        {
            using var k = Base(root).OpenSubKey(key);
            return k?.GetSubKeyNames() ?? [];
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return []; }
    }
}

/// <summary>Used on non-Windows hosts (tests, tooling): behaves like an empty registry.</summary>
public sealed class NullRegistry : IRegistry
{
    public string? GetValue(RegistryRoot root, string key, string name) => null;
    public IReadOnlyList<string> GetSubKeyNames(RegistryRoot root, string key) => [];
}

public static class Registries
{
    public static IRegistry Default => OperatingSystem.IsWindows() ? new WindowsRegistry() : new NullRegistry();
}
