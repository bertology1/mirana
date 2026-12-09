namespace GameAtlas.Core.FrameGen;

/// <summary>Every widget state other than the normal controls (#169).</summary>
public enum WidgetState
{
    /// <summary>The control list (#168).</summary>
    Controls,
    NoGame,
    Starting,
    ControlsOff,
    NotInstalled,
    NeedsSetup,
    /// <summary>The control list, read-only, under the message.</summary>
    UnsupportedVersion,
    SettingsDamaged,
    CouldNotSave,
    UserProfile,
    /// <summary>The control list stays usable under the message.</summary>
    ExeUnknown,
    /// <summary>A hint over the control list, once per session.</summary>
    BorderlessHint,
    /// <summary>The first time the widget opens.</summary>
    FirstRun,
}

/// <summary>What the widget's action does.</summary>
public enum WidgetAction { None, OpenGameAtlas, GetLosslessScaling, SetUpInGameAtlas, RetrySave, LetGameAtlasManage, GotIt }

/// <param name="Button">The face button shown with the action: "A", or "X" for Try again.</param>
/// <param name="ShowsControls">The control list still shows under the message.</param>
/// <param name="StoreLogo">The action's label ends with this store's logo (never its name): Steam for Get it on.</param>
public sealed record WidgetMessage(
    WidgetState State,
    string Title,
    string Text,
    WidgetAction Action = WidgetAction.None,
    string? ActionLabel = null,
    string Button = "A",
    bool ShowsControls = false,
    bool Progress = false,
    string? StoreLogo = null);

/// <summary>Everything the broker knows when the widget opens or refreshes.</summary>
public sealed record WidgetFacts(
    bool BrokerStarting,
    bool GameRunning,
    bool ControlsEnabled,
    LsAvailability Availability,
    bool SettingsDamaged,
    string? LsVersion,
    string? UserProfileName,
    bool ExeKnown,
    bool SaveFailed = false,
    bool BorderlessHintDue = false,
    bool FirstRun = false,
    LsManualState? Manual = null,
    string? Filter = null,
    string? ManualProfile = null);

/// <summary>Picks the one state the widget shows (#169), most important first.</summary>
public static class WidgetStates
{
    public static WidgetMessage Resolve(WidgetFacts f)
    {
        if (f.BrokerStarting)
            return new(WidgetState.Starting, "Starting", "Starting Game Atlas in the background…", Progress: true);
        if (f.FirstRun)
            return new(WidgetState.FirstRun, "Widget came back",
                "Tip: if you close this widget, it loses its spot at the top of Game Bar. Get it back in Game Bar Settings › Widgets.",
                WidgetAction.GotIt, "Got it");
        if (!f.ControlsEnabled)
            return new(WidgetState.ControlsOff, "In-game controls are off",
                "You chose not to turn these on. Turn them on in Game Atlas to change frame generation from here.",
                WidgetAction.OpenGameAtlas, OpenLabel);
        if (f.Availability == LsAvailability.NotInstalled)
            return new(WidgetState.NotInstalled, "Lossless Scaling not installed",
                "Frame generation uses Lossless Scaling, sold separately.",
                WidgetAction.GetLosslessScaling, "Get it on", StoreLogo: "steam");
        if (f.SettingsDamaged)
            return new(WidgetState.SettingsDamaged, "Settings file damaged",
                "Lossless Scaling’s settings file is damaged. Restore it from Game Atlas.",
                WidgetAction.OpenGameAtlas, OpenLabel);
        if (f.Availability == LsAvailability.SetupNeeded)
            return new(WidgetState.NeedsSetup, "Needs setup",
                "Set up Lossless Scaling in Game Atlas so it runs hidden. Windows asks for permission once, so do it outside the game.",
                WidgetAction.SetUpInGameAtlas, "Set up in Game Atlas");
        if (!f.GameRunning)
            return new(WidgetState.NoGame, "No game running", "Start a game to use frame generation.",
                WidgetAction.OpenGameAtlas, OpenLabel);
        if (f.Availability == LsAvailability.UnsupportedVersion)
        {
            var untested = $"Game Atlas hasn’t been tested with Lossless Scaling {f.LsVersion ?? "this version"} yet.";
            // #253: the player can set auto scale up in LS by hand; Game Atlas only reads the result.
            if (f.Manual == LsManualState.Done)
                return new(WidgetState.UnsupportedVersion, "Lossless Scaling: Auto ✓",
                    $"{untested} Your profile “{f.ManualProfile}” scales this game; change it in Lossless Scaling.", ShowsControls: true);
            if (f.Filter is { } filter)
                return new(WidgetState.UnsupportedVersion, "Set up auto scale in Lossless Scaling",
                    $"{untested} In Lossless Scaling, add a profile with the application filter {filter} and turn on Auto scale. The steps are in Game Atlas › Game options.",
                    WidgetAction.OpenGameAtlas, "See the steps", ShowsControls: true);
            return new(WidgetState.UnsupportedVersion, "Unsupported version",
                $"{untested} Your settings are shown read-only.", ShowsControls: true);
        }
        if (f.UserProfileName is { } name)
            return new(WidgetState.UserProfile, "Your Lossless Scaling profile",
                $"Using your Lossless Scaling profile “{name}”. Change it in Lossless Scaling, or let Game Atlas take over.",
                WidgetAction.LetGameAtlasManage, "Let Game Atlas manage it");
        if (f.SaveFailed)
            return new(WidgetState.CouldNotSave, "Couldn’t save", "Couldn’t save. Your changes still apply for now.",
                WidgetAction.RetrySave, "Try again", Button: "X", ShowsControls: true);
        if (!f.ExeKnown)
            return new(WidgetState.ExeUnknown, "Exe not learned yet",
                "Game Atlas is still learning which window is the game. Your settings apply from the next launch.",
                ShowsControls: true);
        if (f.BorderlessHintDue)
            return new(WidgetState.BorderlessHint, "Borderless hint",
                "Set the game to Borderless or Windowed for frame generation.", ShowsControls: true);
        return new(WidgetState.Controls, "", "", ShowsControls: true);
    }

    /// <summary>"Open Game Atlas" leaves the game (#169: the action says so).</summary>
    public const string OpenLabel = "Open Game Atlas";
    public const string LeavesGameNote = "Leaves the game and opens Game Atlas.";
}
