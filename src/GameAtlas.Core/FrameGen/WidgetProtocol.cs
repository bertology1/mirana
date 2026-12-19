using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameAtlas.Core.FrameGen;

/// <summary>
/// What the Game Bar widget and the Atlas Broker say to each other over the App Service (#170). The widget is a thin
/// renderer: it sends presses and draws the <see cref="WidgetView"/> the broker sends back. This file has no other
/// Core dependency, so the widget project links it on its own (it is AOT-compiled and doesn't load Core).
/// </summary>
public static class WidgetProtocol
{
    /// <summary>The widget's in-process App Service; the broker connects to it.</summary>
    public const string ServiceName = "com.gameatlas.broker";

    public const string OpKey = "op", RowKey = "row", DirKey = "dir", HwndKey = "hwnd", TargetKey = "target",
        ViewKey = "view", ActionKey = "action";

    // Operations the widget sends.
    public const string Open = "open", Adjust = "adjust", Press = "press", Hold = "hold", Save = "save", Undo = "undo",
        RunAction = "action", Hidden = "hidden", Shown = "shown",
        /// <summary>Start a game from "Jump back in" (#220), through Game Atlas; <see cref="ActionKey"/> carries the game id.</summary>
        Play = "play",
        /// <summary>#304: switch tab; <see cref="ActionKey"/> carries the tab id ("ls", "image" or "amdnr").</summary>
        Tab = "tab";
    // Operations the broker sends to the widget.
    public const string Update = "update", Launch = "launch";

    public static string Serialize(WidgetView view) => JsonSerializer.Serialize(view, WidgetJson.Default.WidgetView);
    public static WidgetView? Deserialize(string json) => JsonSerializer.Deserialize(json, WidgetJson.Default.WidgetView);
}

/// <summary>
/// #257: the widget's width. Game Bar's own widgets (Home, Performance) are 464 wide in compact mode; Game Bar keeps the
/// size a widget had when it was first added, so a manifest change alone never reaches an installed widget: the widget
/// asks Game Bar for this width itself when it opens narrower.
/// </summary>
public static class WidgetSizes
{
    public const double Width = 464, MinHeight = 420, MaxWidth = 900;

    /// <summary>True when the widget is narrower than Game Bar's widgets (a pixel of rounding is fine).</summary>
    public static bool TooNarrow(double width) => width > 0 && width < Width - 1;
}

/// <summary>One row as the widget draws it (see <c>WidgetRow</c>); kinds and ids are plain strings on the wire.</summary>
public sealed record WidgetRowView(
    string Id,
    string Kind,
    string Label,
    string Value,
    string Help,
    bool Dimmed,
    IReadOnlyList<string>? Choices,
    bool HoldToTurnOn,
    bool ReadOnly,
    /// <summary>#305: a caption drawn above the row when it starts a new group ("Colour", "Sharpening").</summary>
    string? Group = null);

/// <summary>#304: a tab in the widget's tab row.</summary>
public sealed record WidgetTabView(string Id, string Label);

/// <summary>A game in the widget's "Jump back in" list when no game is running (#220).</summary>
public sealed record WidgetRecentGame(string Id, string Title, string? ArtPath, string Status);

/// <summary>Everything the widget shows: either a state message (#169) or the control list (#168), or both.</summary>
public sealed record WidgetView
{
    public string State { get; init; } = "Controls";
    public string? MessageTitle { get; init; }
    public string? MessageText { get; init; }
    public string? Action { get; init; }
    public string? ActionLabel { get; init; }
    public string ActionButton { get; init; } = "A";
    public bool ShowsControls { get; init; } = true;
    public bool Progress { get; init; }
    /// <summary>A store logo id after the action label ("steam"), never the store's name.</summary>
    public string? ActionStoreLogo { get; init; }

    public string? GameTitle { get; init; }
    /// <summary>The game's store, as a logo id ("steam", "epic", …): shown as its logo.</summary>
    public string? GameStore { get; init; }
    /// <summary>Square art, relative to the package's LocalFolder (the widget shares it with Game Atlas).</summary>
    public string? ArtPath { get; init; }
    public string? Status { get; init; }
    /// <summary>"Saved", "Unsaved" or "NoProfile".</summary>
    public string? Chip { get; init; }
    public string? ChipText { get; init; }
    public string? FirstTimeNote { get; init; }
    public string? Note { get; init; }
    public IReadOnlyList<WidgetRowView> Rows { get; init; } = [];
    public bool HasChanges { get; init; }
    public bool ReadOnly { get; init; }
    /// <summary>A console-style toast to show once, e.g. "Profile saved for Ashen Meridian".</summary>
    public string? Toast { get; init; }
    /// <summary>Recently played games to start from the widget, shown when no game is running (#220).</summary>
    public IReadOnlyList<WidgetRecentGame> Recent { get; init; } = [];

    /// <summary>#304: the tab row; empty or one tab means no tab row (Image isn't supported).</summary>
    public IReadOnlyList<WidgetTabView> Tabs { get; init; } = [];
    /// <summary>#304: the tab shown: "ls" (the Lossless Scaling content above) or "image" (the Image* fields).</summary>
    public string Tab { get; init; } = "ls";
    /// <summary>#305: the Image tab's line at the top, its rows, and the amber double-sharpening note.</summary>
    public string? ImageTopLine { get; init; }
    public IReadOnlyList<WidgetRowView> ImageRows { get; init; } = [];
    public string? ImageNote { get; init; }
    /// <summary>#305: a change the driver refused, shown on the Image tab.</summary>
    public string? ImageError { get; init; }

    /// <summary>#340: the AMDNR tab: its title and credit, amber notes (risk always, anti-cheat when it applies), rows.</summary>
    public string? AmdnrTitle { get; init; }
    public string? AmdnrCredit { get; init; }
    public IReadOnlyList<string> AmdnrNotes { get; init; } = [];
    public IReadOnlyList<WidgetRowView> AmdnrRows { get; init; } = [];
}

[JsonSerializable(typeof(WidgetView))]
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public sealed partial class WidgetJson : JsonSerializerContext;
