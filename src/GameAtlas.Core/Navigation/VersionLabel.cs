namespace GameAtlas.Core.Navigation;

public enum BuildKind { Store, Test, Dev }

public static class VersionLabel
{
    /// <summary>"v0.4.0", dropping a zero fourth part, with " · test" / " · dev" for builds not from the Store.</summary>
    public static string Format(Version version, BuildKind kind)
    {
        var text = version.Revision > 0 ? $"v{version.Major}.{version.Minor}.{version.Build}.{version.Revision}"
            : $"v{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
        return kind switch
        {
            BuildKind.Test => text + " · test",
            BuildKind.Dev => text + " · dev",
            _ => text,
        };
    }
}
