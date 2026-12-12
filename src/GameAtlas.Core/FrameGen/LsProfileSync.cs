using System.Globalization;
using System.Xml.Linq;

namespace GameAtlas.Core.FrameGen;

/// <summary>
/// One game to sync: its id and title, its LS app filter (null until the exe is known, #127) and its frame generation
/// settings. The filter is the exe's name, or its full path when the name is generic (#252, <see cref="LsFilter.For"/>).
/// </summary>
public sealed record FrameGenTarget(string GameId, string GameTitle, string? ExeName, FrameGenSettings Settings, string? KnownTitle = null);

public enum FrameGenSyncOutcome
{
    /// <summary>The Atlas profile was created or changed.</summary>
    Written,
    /// <summary>Nothing to change.</summary>
    Unchanged,
    /// <summary>On, but the game's exe isn't known yet: "Applies from the next launch".</summary>
    ExeUnknown,
    /// <summary>The player's own LS profile applies (Game Atlas writes nothing).</summary>
    FollowingLsProfile,
    /// <summary>A profile of the player's already filters this exe: switch to following it.</summary>
    Conflict,
}

/// <summary>What a sync did, and the profile it concerns (the Atlas one, or the player's).</summary>
public sealed record FrameGenSyncResult(FrameGenSyncOutcome Outcome, string? ProfileTitle);

/// <summary>
/// Keeps one Lossless Scaling profile per game in step with its <see cref="FrameGenSettings"/> (#126). Every method
/// edits an <see cref="XDocument"/> in place, for <see cref="LsSettingsWriter.ApplyAsync"/>; only profiles Game Atlas
/// owns are ever changed: LS's default profile and the player's own profiles are read, never written.
/// <para>A Game Atlas profile is marked with a <c>ga:id</c> attribute (if LS keeps it on its own saves, #130) and,
/// in case it doesn't, by its title "GameAtlas · &lt;Game&gt;" plus the game id → title map Game Atlas keeps.</para>
/// </summary>
public static class LsProfileSync
{
    public const string TitlePrefix = "GameAtlas · ";
    /// <summary>The old integration's profile titles, removed once (#126).</summary>
    public const string LegacyPrefix = "GameAtlas: ";
    public const string AtlasNamespace = "urn:gameatlas";

    public static string AtlasTitle(string gameTitle) => TitlePrefix + gameTitle;

    private static IEnumerable<XElement> Profiles(XDocument doc) =>
        doc.Root?.Element("GameProfiles")?.Elements("Profile") ?? [];

    private static string Title(XElement p) => (string?)p.Element("Title") ?? "";

    /// <summary>The game's Atlas profile: by its ga:id, else by the title Game Atlas last gave it, else by its current title.</summary>
    public static XElement? FindAtlas(XDocument doc, string gameId, string gameTitle, string? knownTitle = null)
    {
        var all = Profiles(doc).Skip(1).ToList(); // never the default profile
        return all.FirstOrDefault(p => (string?)p.Attribute(LsSettingsReader.AtlasIdAttribute) == gameId)
            ?? all.FirstOrDefault(p => p.Attribute(LsSettingsReader.AtlasIdAttribute) is null && knownTitle is not null && Title(p) == knownTitle)
            ?? all.FirstOrDefault(p => p.Attribute(LsSettingsReader.AtlasIdAttribute) is null && Title(p) == AtlasTitle(gameTitle));
    }

    /// <summary>True for a profile Game Atlas owns (its marker, or the Atlas title prefix).</summary>
    public static bool IsAtlas(LsProfile p) => !p.IsDefault && (p.AtlasId is not null || p.Title.StartsWith(TitlePrefix, StringComparison.Ordinal));

    /// <summary>
    /// A profile of the player's (not the default, not Game Atlas's) whose app filter covers <paramref name="filter"/>
    /// (an exe name, or a full path for a generic name, #252; see <see cref="LsFilter.Covers"/>).
    /// </summary>
    public static LsProfile? UserProfileFor(LsSettingsSnapshot settings, string filter) =>
        settings.Profiles.FirstOrDefault(p => !p.IsDefault && !IsAtlas(p) && p.FilterParts.Any(f => LsFilter.Covers(f, filter)));

    /// <summary>The player's profile a game follows: the one named by <see cref="FrameGenSettings.LsProfileKey"/>, else the one filtering its exe.</summary>
    public static LsProfile? Followed(LsSettingsSnapshot settings, FrameGenSettings fg, string? filter) =>
        settings.Profiles.FirstOrDefault(p => !p.IsDefault && fg.LsProfileKey is not null && p.Title == fg.LsProfileKey)
        ?? (filter is null ? null : UserProfileFor(settings, filter));

    /// <summary>A filter entry names the exe when it is the exe's name or a path ending in it (case-insensitive).</summary>
    public static bool SameExe(string filterPart, string exeName)
    {
        var name = Path.GetFileName(filterPart.Replace('/', '\\').Split('\\')[^1]);
        return name.Equals(exeName, StringComparison.OrdinalIgnoreCase)
            || Path.GetFileNameWithoutExtension(name).Equals(Path.GetFileNameWithoutExtension(exeName), StringComparison.OrdinalIgnoreCase)
               && !Path.HasExtension(name);
    }

    /// <summary>Brings the game's Atlas profile in line with its settings. <paramref name="changed"/> says whether the document changed.</summary>
    public static FrameGenSyncResult Sync(XDocument doc, FrameGenTarget target, out bool changed)
    {
        changed = false;
        var fg = target.Settings.Normalized();
        var snapshot = LsSettingsReader.Snapshot(doc);
        if (fg.State == FrameGenState.FollowLsProfile)
            return new(FrameGenSyncOutcome.FollowingLsProfile, Followed(snapshot, fg, target.ExeName)?.Title);

        var profile = FindAtlas(doc, target.GameId, target.GameTitle, target.KnownTitle);
        if (fg.State != FrameGenState.On)
        {
            // Off (and Not recommended): keep the profile and its tuning, so turning it back on restores it.
            if (profile is null) return new(FrameGenSyncOutcome.Unchanged, null);
            changed |= Set(profile, "AutoScale", "false");
            changed |= Set(profile, "FrameGeneration", "Off");
            changed |= Retitle(profile, target);
            return new(changed ? FrameGenSyncOutcome.Written : FrameGenSyncOutcome.Unchanged, Title(profile));
        }

        if (target.ExeName is { } exe && UserProfileFor(snapshot, exe) is { } theirs)
            return new(FrameGenSyncOutcome.Conflict, theirs.Title);
        if (profile is null && target.ExeName is null) return new(FrameGenSyncOutcome.ExeUnknown, null);

        if (profile is null)
        {
            profile = NewProfile(doc);
            changed = true;
        }
        changed |= Retitle(profile, target);
        if (profile.Attribute(LsSettingsReader.AtlasIdAttribute) is null)
        {
            if (doc.Root!.GetNamespaceOfPrefix("ga") is null)
                doc.Root.SetAttributeValue(XNamespace.Xmlns + "ga", AtlasNamespace);
            profile.SetAttributeValue(LsSettingsReader.AtlasIdAttribute, target.GameId);
            changed = true;
        }
        if (target.ExeName is { } name) changed |= SetFilter(profile, name);
        changed |= Set(profile, "AutoScale", "true");
        changed |= Set(profile, "AutoScaleDelay", Num(fg.AutoScaleDelay));
        changed |= Set(profile, "FrameGeneration", "LSFG3");
        changed |= Set(profile, "LSFG3Mode1", fg.Mode == FrameGenMode.Adaptive ? "ADAPTIVE" : "FIXED");
        if (fg.Mode == FrameGenMode.Adaptive) changed |= Set(profile, "LSFG3Target", Num(fg.AdaptiveTargetFps));
        else changed |= Set(profile, "LSFG3Multiplier", Num(fg.Multiplier));
        changed |= Set(profile, "LSFGFlowScale", Num(fg.FlowScale));
        changed |= Set(profile, "LSFGSize", fg.PerformanceMode ? "PERFORMANCE" : "BALANCED");
        changed |= SetScaling(profile, fg, LsScaling.ChoicesFrom(snapshot));
        return new(changed ? FrameGenSyncOutcome.Written : FrameGenSyncOutcome.Unchanged, Title(profile));
    }

    /// <summary>
    /// Removes the Atlas profiles of games no longer in the library (#126). Only profiles Game Atlas can tie to a game
    /// id (its marker, or the id → title map) are removed. Returns how many.
    /// </summary>
    public static int RemoveGames(XDocument doc, IReadOnlySet<string> libraryIds, IReadOnlyDictionary<string, string> titles)
    {
        var byTitle = titles.Where(kv => !libraryIds.Contains(kv.Key)).Select(kv => kv.Value).ToHashSet(StringComparer.Ordinal);
        var gone = Profiles(doc).Skip(1).Where(p =>
            (string?)p.Attribute(LsSettingsReader.AtlasIdAttribute) is { } id ? !libraryIds.Contains(id) : byTitle.Contains(Title(p))).ToList();
        foreach (var p in gone) Remove(p);
        return gone.Count;
    }

    /// <summary>Removes the old integration's "GameAtlas: …" profiles (#126, once). Returns how many.</summary>
    public static int RemoveLegacy(XDocument doc)
    {
        var old = Profiles(doc).Skip(1).Where(p => Title(p).StartsWith(LegacyPrefix, StringComparison.Ordinal)).ToList();
        foreach (var p in old) Remove(p);
        return old.Count;
    }

    /// <summary>A copy of LS's default profile (every key LS expects, in its order), added after the last profile.</summary>
    private static XElement NewProfile(XDocument doc)
    {
        var list = doc.Root!.Element("GameProfiles")!;
        var all = list.Elements("Profile").ToList();
        var clone = new XElement(all[0]);
        foreach (var a in clone.Attributes().ToList()) a.Remove();
        var last = all[^1];
        var indent = last.PreviousNode is XText t && string.IsNullOrWhiteSpace(t.Value) ? t.Value : "\r\n    ";
        last.AddAfterSelf(new XText(indent), clone);
        return clone;
    }

    private static void Remove(XElement profile)
    {
        if (profile.PreviousNode is XText t && string.IsNullOrWhiteSpace(t.Value)) t.Remove();
        profile.Remove();
    }

    /// <summary>
    /// #258: the upscaling fields the player set (null ones stay as the profile has them). A value LS hasn't been seen to
    /// write is never written: LS would fail to read it and reset every setting.
    /// </summary>
    private static bool SetScaling(XElement profile, FrameGenSettings fg, LsScalingChoices allowed)
    {
        var changed = false;
        if (fg.ScalingType is { } type && allowed.Types.Contains(type)) changed |= Set(profile, "ScalingType", type);
        var effective = fg.ScalingType ?? (string?)profile.Element("ScalingType");
        if (fg.Sharpness is { } sharp)
        {
            if (effective == LsScaling.Ls1) changed |= Set(profile, "LS1Sharpness", Num(sharp));
            else if (effective == LsScaling.Fsr) changed |= Set(profile, "Sharpness", Num(sharp));
        }
        if (fg.ScalingPerformance is { } perf && effective == LsScaling.Ls1)
            changed |= Set(profile, "LS1Type", perf ? "PERFORMANCE" : "BALANCED");
        if (fg.ScalingMode is { } mode && allowed.Modes.Contains(mode)) changed |= Set(profile, "ScalingMode", mode);
        if (fg.ScalingFit is { } fit && allowed.Fits.Contains(fit)) changed |= Set(profile, "ScalingFitMode", fit);
        return changed;
    }

    private static bool Retitle(XElement profile, FrameGenTarget target) => Set(profile, "Title", AtlasTitle(target.GameTitle));

    private static bool SetFilter(XElement profile, string exeName)
    {
        if (profile.Element("Filter") is { } filter) return SetValue(filter, exeName);
        var title = profile.Element("Title")!;
        var indent = title.PreviousNode is XText t && string.IsNullOrWhiteSpace(t.Value) ? t.Value : "\r\n      ";
        title.AddAfterSelf(new XText(indent), new XElement("Filter", exeName));
        return true;
    }

    private static bool Set(XElement profile, string name, string value) =>
        profile.Element(name) is { } e && SetValue(e, value);

    private static bool SetValue(XElement e, string value)
    {
        if (e.Value == value) return false;
        e.Value = value;
        return true;
    }

    private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
}
