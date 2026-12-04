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

    public string? GetValue(RegistryRoot root, string key, string name)
    {
        using var k = Base(root).OpenSubKey(key);
        return k?.GetValue(name)?.ToString();
    }

    public IReadOnlyList<string> GetSubKeyNames(RegistryRoot root, string key)
    {
        using var k = Base(root).OpenSubKey(key);
        return k?.GetSubKeyNames() ?? [];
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
