using System.Text.Json.Serialization;

namespace GameAtlas.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter<StoreId>))]
/// <summary>#306: <see cref="Other"/> is Other platforms: games that open with a program the user installed. It isn't a
/// store: no account, logo or store page; its games show a platform badge (text) instead.</summary>
public enum StoreId { Steam, Epic, Gog, Xbox, Other }

public static class StoreNames
{
    public static string Display(this StoreId store) => store switch
    {
        StoreId.Steam => "Steam",
        StoreId.Epic => "Epic Games",
        StoreId.Gog => "GOG",
        StoreId.Xbox => "Xbox",
        StoreId.Other => "Other platforms",
        _ => store.ToString(),
    };
}

/// <summary>How a game is started. Stored as data so it can be cached and tested.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(UriLaunch), "uri")]
[JsonDerivedType(typeof(ExeLaunch), "exe")]
[JsonDerivedType(typeof(AppxLaunch), "appx")]
public abstract record LaunchTarget;

/// <summary>A store protocol link such as steam://rungameid/620.</summary>
public sealed record UriLaunch(string Uri) : LaunchTarget;

public sealed record ExeLaunch(string Path, IReadOnlyList<string> Arguments, string? WorkingDirectory) : LaunchTarget
{
    public bool Equals(ExeLaunch? other) =>
        other is not null && Path == other.Path && WorkingDirectory == other.WorkingDirectory &&
        Arguments.SequenceEqual(other.Arguments);

    public override int GetHashCode() => HashCode.Combine(Path, WorkingDirectory, Arguments.Count);
}

/// <summary>A packaged app, started by its Application User Model ID (PackageFamilyName!AppId).</summary>
public sealed record AppxLaunch(string Aumid) : LaunchTarget;

/// <summary>Artwork as absolute local paths or https URLs.</summary>
/// <remarks><see cref="Square"/> is a square version of the cover for home tiles; <see cref="Cover"/> keeps the
/// store's own (often portrait) cover for places where that fits.</remarks>
public sealed record GameArt(string? Cover = null, string? Hero = null, string? Logo = null, string? Icon = null, string? Square = null)
{
    /// <summary>What a square tile shows: the square version when there is one, otherwise the cover.</summary>
    public string? Tile => Square ?? Cover;

    /// <summary>#330: the title logo, never a cover, square tile or icon that ended up in the Logo slot.</summary>
    public string? TitleLogo => Logo is { } l && l != Cover && l != Square && l != Icon ? l : null;

    public string? Get(ArtKind kind) => kind switch
    {
        ArtKind.Cover => Cover,
        ArtKind.Hero => Hero,
        ArtKind.Logo => Logo,
        ArtKind.Icon => Icon,
        ArtKind.Square => Square,
        _ => null,
    };

    public GameArt With(ArtKind kind, string? value) => kind switch
    {
        ArtKind.Cover => this with { Cover = value },
        ArtKind.Hero => this with { Hero = value },
        ArtKind.Logo => this with { Logo = value },
        ArtKind.Icon => this with { Icon = value },
        ArtKind.Square => this with { Square = value },
        _ => this,
    };

    /// <summary>Slots set in <paramref name="top"/> win; the rest come from this.</summary>
    public GameArt Overlay(GameArt? top) => top is null ? this : new(
        top.Cover ?? Cover, top.Hero ?? Hero, top.Logo ?? Logo, top.Icon ?? Icon, top.Square ?? Square);

    public bool IsEmpty => Cover is null && Hero is null && Logo is null && Icon is null && Square is null;
}

[JsonConverter(typeof(JsonStringEnumConverter<ArtKind>))]
public enum ArtKind { Cover, Hero, Logo, Icon, Square }

/// <summary>
/// A game, or a program that isn't one (#73): Steam items whose type is Application (Wallpaper Engine, OBS Studio) and
/// Epic's "applications" go to the Apps tab instead of the Library and Home.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<GameKind>))]
public enum GameKind { Game, App }

/// <summary>An app the user added to Apps (#74), or that was added for them (Microsoft Store).</summary>
public sealed record UserApp
{
    /// <summary>Stable id: "user:&lt;aumid or path&gt;".</summary>
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required LaunchTarget Launch { get; init; }
    /// <summary>A cached icon (local PNG) or null for a generic one.</summary>
    public string? Icon { get; init; }
    /// <summary>Added by Game Atlas on first run (Microsoft Store), shown with an "Added for you" badge.</summary>
    public bool AddedForYou { get; init; }
}

/// <summary>Where a game stands on this PC (tile status badge, #21).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<InstallState>))]
public enum InstallState { Installed, UpdateAvailable, Updating, Installing, NotInstalled }

public sealed record Game
{
    /// <summary>Stable id: "&lt;store&gt;:&lt;store-specific id&gt;".</summary>
    public required string Id { get; init; }
    public required StoreId Store { get; init; }
    public required string StoreGameId { get; init; }
    public required string Title { get; init; }
    public string? InstallDir { get; init; }
    public required LaunchTarget Launch { get; init; }
    /// <summary>The artwork shown: <see cref="DefaultArt"/> with the user's overrides on top.</summary>
    public GameArt Art { get; init; } = new();
    /// <summary>Artwork from the store (plus automatic SteamGridDB fill-in), before user overrides.</summary>
    public GameArt? DefaultArt { get; init; }
    public DateTimeOffset? LastPlayed { get; init; }
    /// <summary>Total play time from the store, where the store records it locally (Steam).</summary>
    public int? PlaytimeMinutes { get; init; }
    public InstallState Install { get; init; } = InstallState.Installed;
    /// <summary>0–1 while <see cref="Install"/> is Updating or Installing, when the store reports it.</summary>
    public double? InstallProgress { get; init; }
    /// <summary>#310: what an update waiting would download, when the store has worked it out (Steam's manifest). Else null.</summary>
    public long? UpdateBytes { get; init; }
    /// <summary>#310: an update is waiting or running.</summary>
    public bool HasUpdate => Install is InstallState.UpdateAvailable or InstallState.Updating;
    /// <summary>Game or App, as the store classifies it (#73). The user can override it per game.</summary>
    public GameKind Kind { get; init; } = GameKind.Game;
    /// <summary>#307: a game from Other platforms: its program, platform and files. Null for store games.</summary>
    public OtherPlatforms.OtherGame? Other { get; init; }
    /// <summary>#343: a game added to Steam with "Add a Non-Steam Game". Null for every other game.</summary>
    public Stores.SteamShortcut? Shortcut { get; init; }
    /// <summary>The game's files are on this PC and it can be started (the store finishes a pending update itself).</summary>
    public bool IsInstalled => Install is InstallState.Installed or InstallState.UpdateAvailable or InstallState.Updating;
}

/// <param name="Kept">#329: installed games this scan didn't return but that are still on disk (kept from the last sync).</param>
public sealed record StoreSyncResult(StoreId Store, bool Ok, int Count, string? Error = null, int Kept = 0);

/// <summary>How a store's account is linked (#31). Steam and GOG are read from their own apps on this PC.</summary>
public enum AccountState { Connected, NotSignedIn, AppNotInstalled, Error, Off, ComingLater }

/// <summary>A store account as Settings › Accounts shows it: state, account name and how many games it owns.</summary>
public sealed record StoreAccount(StoreId Store, AccountState State, string? Name = null, int Owned = 0, string? Detail = null);

public sealed record GameLibrary
{
    public IReadOnlyList<Game> Games { get; init; } = [];
    public IReadOnlyList<StoreSyncResult> Results { get; init; } = [];
    /// <summary>Account status per store, from the last sync (#31).</summary>
    public IReadOnlyList<StoreAccount> Accounts { get; init; } = [];
    public DateTimeOffset? SyncedAt { get; init; }

    public static GameLibrary Empty { get; } = new();
}

[JsonConverter(typeof(JsonStringEnumConverter<BackdropMode>))]
public enum BackdropMode { On, Dimmed, Off }

/// <summary>#278: Home's bottom shadow above the prompts: drifting smoke (default) or the plain fade only.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BottomShadow>))]
public enum BottomShadow { Smoke, Smooth }

/// <summary>#331: how Home arranges the same games: the row on top (default), the row at the bottom, or a poster grid.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<HomeLayout>))]
public enum HomeLayout { TopShelf, Footlights, WallOfFame, StageLeft }

[JsonConverter(typeof(JsonStringEnumConverter<VignetteStrength>))]
public enum VignetteStrength { Off, Subtle, Strong }

public sealed record SoundSettings
{
    public bool Enabled { get; set; } = true;
    /// <summary>0 to 1.</summary>
    public double Volume { get; set; } = 0.6;
}

public sealed record ArtworkSettings
{
    /// <summary>Fill in missing covers, heroes and logos from SteamGridDB during sync.</summary>
    public bool AutoFill { get; set; } = true;
    /// <summary>Hide images SteamGridDB flags as NSFW, humor or epilepsy-triggering.</summary>
    public bool HideFlagged { get; set; } = true;
    /// <summary>
    /// #287: Settings › Appearance › Square artwork on Home. Off by default (Home shows 2:3 posters); saved as On only
    /// once its square-art sync has finished for every installed game.
    /// </summary>
    public bool SquareTiles { get; set; }
    /// <summary>#336: square crops of posters centre on the main subject (on-device AI), instead of the top.</summary>
    public bool SmartCrops { get; set; } = true;
    /// <summary>#336: a title cut out of the key art when a game has no logo, only if it's clearly a wordmark.</summary>
    public bool LogoCutouts { get; set; } = true;
    /// <summary>#336: covers smaller than their tile are upscaled once, up to the tile's size.</summary>
    public bool SharpenCovers { get; set; } = true;
}

// Settings use { get; set; } rather than init: the source-generated serializer sets init-only
// properties that are missing from the file to default(T), which would lose the initial values.
public sealed record GameAtlasSettings
{
    public Dictionary<StoreId, bool> EnabledStores { get; set; } = new()
    {
        [StoreId.Steam] = true,
        [StoreId.Epic] = true,
        [StoreId.Gog] = true,
        [StoreId.Xbox] = true,
    };

    public BackdropMode Backdrop { get; set; } = BackdropMode.On;
    /// <summary>Slow pan and zoom (Ken Burns) on the backdrop.</summary>
    public bool BackdropMotion { get; set; } = true;
    /// <summary>The backdrop's colour treatment (#121): Game duotone by default.</summary>
    public Art.BackdropStyle BackdropStyle { get; set; } = Art.BackdropStyle.GameDuotone;
    /// <summary>Film grain over the duotone backdrop (#205): on by default.</summary>
    public bool BackdropGrain { get; set; } = true;
    /// <summary>
    /// #225: the Home backdrop lightly blurred (baked once per game). #234: on by default, for new installs and files
    /// without the key; a saved Off stays off.
    /// </summary>
    public bool BackdropSoftFocus { get; set; } = true;
    /// <summary>#278: Settings › Appearance › Bottom shadow. Smoke by default.</summary>
    public BottomShadow BottomShadow { get; set; } = BottomShadow.Smoke;
    /// <summary>#309: Settings › Appearance › Store icons on tiles: the store's icon on Home's tiles. On by default; the Library always shows it.</summary>
    public bool StoreIconsOnHome { get; set; } = true;
    /// <summary>#331: Settings › Appearance › Home screen › Home layout. Top Shelf by default.</summary>
    public HomeLayout HomeLayout { get; set; } = HomeLayout.TopShelf;
    /// <summary>#350: Settings › Appearance › Tile spacing: the gap between tiles in every grid. Roomy (40 px) by default.</summary>
    public Navigation.TileSpacing TileSpacing { get; set; } = Navigation.TileSpacing.Roomy;
    /// <summary>#334: Home's info ticker in the bottom-left, and which cards it cycles through.</summary>
    public HomeInfo.TickerSettings Ticker { get; set; } = new();
    /// <summary>Unused since #164 removed the device maker's button bindings; kept so older settings files still load.</summary>
    public bool HandheldButtonsSetUp { get; set; }
    /// <summary>Each game's real exe (#127), by game id: guessed from the store's files, then learned at launch.</summary>
    public Dictionary<string, FrameGen.ResolvedExe> GameExes { get; set; } = [];
    /// <summary>Extra exe names (wildcards allowed) never taken for a game, on top of the built-in launchers and overlays.</summary>
    public List<string> ExeSkipList { get; set; } = [];
    /// <summary>Each game's frame generation settings (#126), by game id. A game with none is Off.</summary>
    public Dictionary<string, FrameGen.FrameGenSettings> FrameGenByGame { get; set; } = [];
    /// <summary>The title Game Atlas last gave each game's LS profile (#126), by game id: finds it if LS drops the ga:id marker.</summary>
    public Dictionary<string, string> LsProfileTitles { get; set; } = [];
    /// <summary>Changes that couldn't be written to LS yet, by game id (#128: "Your change is saved and will retry").</summary>
    public List<string> LsPendingGames { get; set; } = [];
    /// <summary>The LS setup Game Atlas has done (#123): 0 none, 1 the hidden scheduled task and tray settings.</summary>
    public int LsSetupVersion { get; set; }
    /// <summary>Game Atlas has shown the Lossless Scaling setup (Windows' permission prompt) on its own once: it never
    /// does again; from then on setup runs only when the player asks (Settings › Frame Generation › Set up).</summary>
    public bool LsSetupPromptShown { get; set; }
    /// <summary>#251: games on the old 5 s auto-scale delay were moved to the new default (once).</summary>
    public bool LsDelayLowered { get; set; }
    /// <summary>The old integration's "GameAtlas: …" profiles were removed (#126, once).</summary>
    public bool LsLegacyCleaned { get; set; }
    /// <summary>Hidden developer setting (#124): write LS settings on an untested LS version.</summary>
    public bool LsAllowUntested { get; set; }
    /// <summary>In-game controls: the Game Bar widget may change frame generation (#171). Off until the player says yes.</summary>
    public bool InGameControlsEnabled { get; set; }
    /// <summary>"Turn on in-game controls?" was shown and answered (#171): never asked again.</summary>
    public bool InGameControlsAsked { get; set; }
    /// <summary>
    /// #261: the Beta Terms version the player agreed to on first launch (e.g. "beta-1.0"). Once set, the first-run
    /// screen never shows again: not after updates, restarts or resume.
    /// </summary>
    public string? TermsAcceptedVersion { get; set; }
    /// <summary>#261: when the player agreed (UTC).</summary>
    public DateTimeOffset? TermsAcceptedAt { get; set; }
    /// <summary>#261: the Game Atlas version the player agreed in.</summary>
    public string? TermsAcceptedAppVersion { get; set; }
    /// <summary>The widget's one-time tip about getting it back once closed was dismissed (#169).</summary>
    public bool WidgetTipShown { get; set; }
    /// <summary>#306: Settings › Other platforms: each launcher (program + platform + game folder), in the order added.</summary>
    public List<OtherPlatforms.Launcher> Launchers { get; set; } = [];
    /// <summary>#308: the disc last played of each game with several discs (0-based), by game id. A plays it.</summary>
    public Dictionary<string, int> LastDisc { get; set; } = [];
    /// <summary>#304: the widget's tab used last ("ls" or "image"); it opens there next time.</summary>
    public string? WidgetTab { get; set; }
    /// <summary>How strongly the home screen's backdrop fades into the UI at the edges.</summary>
    public VignetteStrength Vignette { get; set; } = VignetteStrength.Subtle;
    /// <summary>Text size: 1.0, 1.25 or 1.5 (#17).</summary>
    public double TextScale { get; set; } = 1.0;
    /// <summary>
    /// Font style (#82, #221). #233: Bitcount is the default, for new installs and files without the key. Every build
    /// writes the key, so a style already chosen (Atlas included) is kept.
    /// </summary>
    public FontStyleId FontStyle { get; set; } = FontStyles.Default;
    /// <summary>Accessibility › Easy-read text (#221): Atkinson Hyperlegible Next for all text, over any font style.</summary>
    public bool EasyReadText { get; set; }
    /// <summary>Turns off fades, slides, scaling and the backdrop's Ken Burns (#25). Windows' own setting also applies.</summary>
    public bool ReduceMotion { get; set; }
    public Profile.ProfileSettings Profile { get; set; } = new();
    public DateTimeOffset? LastUpdateCheck { get; set; }
    public bool LaunchSplash { get; set; } = true;
    public SoundSettings Sounds { get; set; } = new();
    public ArtworkSettings Artwork { get; set; } = new();
    /// <summary>For You (#76): "Not for me", release reminders and the content-rating filter. Kept on the device.</summary>
    public ForYou.ForYouSettings ForYou { get; set; } = new();
    /// <summary>Game Tuning profiles (#97), by "gameId|battery" or "gameId|plugged": battery and plugged in are separate.</summary>
    public Dictionary<string, Tuning.TuningProfile> Tuning { get; set; } = [];
    /// <summary>Where toasts appear (#110). Always above the hint bar.</summary>
    public Notifications.ToastPosition NotificationPosition { get; set; } = Notifications.ToastPosition.BottomCentre;
    /// <summary>#381: View + RB and View + LB while a game started from Game Atlas is in front.</summary>
    public bool InGameShortcuts { get; set; } = true;
    /// <summary>A short chime with big moments (a release you asked to be reminded of) (#110).</summary>
    public bool NotificationChime { get; set; } = true;
    /// <summary>Frame-rate logging while you play (#98). Needs Performance Log Users membership or admin to work.</summary>
    public bool FrameLogging { get; set; } = true;

    /// <summary>Show games the user owns but hasn't installed (#27). Steam and GOG only for now.</summary>
    public Dictionary<StoreId, bool> OwnedGames { get; set; } = new()
    {
        [StoreId.Steam] = true,
        [StoreId.Gog] = true,
    };

    /// <summary>Games pinned to the start of Home (Game options › Favourite, #62), in the order they were pinned.</summary>
    public List<string> Favourites { get; set; } = [];
    /// <summary>#372: the player's own collections, in the order they were made (Library rail, Game options › Add to collection).</summary>
    public List<Library.GameCollection> Collections { get; set; } = [];
    /// <summary>Games left off Home (Game options › Hide from Home, #62). They stay in the Library.</summary>
    public List<string> HiddenFromHome { get; set; } = [];

    /// <summary>"Move to Apps" / "Move to Games" (#73), per game id; kept across syncs.</summary>
    public Dictionary<string, GameKind> KindOverrides { get; set; } = [];
    /// <summary>Apps the user added (#74), in the order they were added.</summary>
    public List<UserApp> UserApps { get; set; } = [];
    /// <summary>#339: games added from their program (.exe) in Library › Installed › Add a game.</summary>
    public List<OtherPlatforms.AddedGame> AddedGames { get; set; } = [];
    /// <summary>#343: Steam non-Steam shortcuts set to Game options › Launch directly (by game id); the rest start through Steam.</summary>
    public List<string> ShortcutsLaunchDirectly { get; set; } = [];
    /// <summary>#339: folders Add a game picked programs from, newest first.</summary>
    public List<string> AddGameFolders { get; set; } = [];
    /// <summary>#345: Clean up &amp; get ready to play › Close before games: ask to close the picked apps when a game starts.</summary>
    public bool CloseBeforeGames { get; set; }
    /// <summary>#345: the apps (process names) Close before games asks about. Never a protected Windows process.</summary>
    public List<string> CloseBeforeGamesApps { get; set; } = [];
    /// <summary>Microsoft Store has been added to Apps once (first run, #74); removing it afterwards sticks.</summary>
    public bool AppsSeeded { get; set; }
    /// <summary>Statuses you set yourself in Analytics › Games (#77): Abandoned, or Playing again.</summary>
    public Dictionary<string, Analytics.PlayStatus> StatusOverrides { get; set; } = [];
    /// <summary>Multiplayer-only games you chose to track anyway (#77).</summary>
    public List<string> TrackAnyway { get; set; } = [];

    /// <summary>Crash reports (#36): Ask (default), Always send or Never.</summary>
    public Diagnostics.CrashReportMode CrashReports { get; set; } = Diagnostics.CrashReportMode.Ask;
    /// <summary>How far into crash.txt has already been reported or declined, so each entry is offered once.</summary>
    public long CrashLogReportedUpTo { get; set; }

    public bool IsEnabled(StoreId store) => !EnabledStores.TryGetValue(store, out var on) || on;

    public bool ShowsOwned(StoreId store) => IsEnabled(store) && OwnedGames.TryGetValue(store, out var on) && on;
}
