using GameAtlas.Core.Analytics;
using GameAtlas.Core.ForYou;
using GameAtlas.Core.HomeInfo;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;
using Xunit;

namespace GameAtlas.Core.Tests;

public class InfoTickerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 20, 0, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 16, 20, 0, 0)));
    private const long GB = 1_000_000_000;

    private static Game G(string id, string title, InstallState state = InstallState.Installed, long? update = null) => new()
    {
        Id = id, Store = StoreId.Steam, StoreGameId = id, Title = title, Launch = new UriLaunch("steam://x"), Install = state, UpdateBytes = update,
    };

    private static TickerInput Input(IReadOnlyList<DriveSpace>? drives = null, IReadOnlyList<Game>? games = null,
        IReadOnlyList<PlaySession>? sessions = null, BatteryNow? battery = null, IReadOnlyList<Reminder>? reminders = null) =>
        new(drives ?? [], games ?? [], sessions ?? [], battery, reminders ?? [], Now);

    [Fact]
    public void Storage_names_the_system_drive_and_lists_the_others()
    {
        var card = InfoTicker.Storage([new DriveSpace("microSD", 512 * GB, 300 * GB), new DriveSpace("Internal SSD", 1000 * GB, 212 * GB, 500 * GB, System: true)])!;
        Assert.Equal("Internal SSD: 212 GB free of 1 TB", card.Title);
        Assert.Equal("microSD 300 GB free", card.Detail);
        Assert.Equal(0.788, card.Used!.Value, 3);
        Assert.Equal(0.5, card.GamesShare!.Value, 3);
    }

    [Fact]
    public void Low_storage_is_a_problem_under_10_GB_or_5_percent()
    {
        var problems = InfoTicker.Problems(Input([new DriveSpace("Internal SSD", 1000 * GB, 8 * GB, System: true), new DriveSpace("Big", 4000 * GB, 150 * GB), new DriveSpace("Fine", 500 * GB, 100 * GB)]));
        Assert.Equal(["Internal SSD is almost full", "Big is almost full"], problems.Select(p => p.Title));
        Assert.Equal("8 GB free", problems[0].Detail);
        Assert.All(problems, p => Assert.True(p.Problem));
    }

    [Fact]
    public void Updates_count_and_size()
    {
        var card = InfoTicker.Updates([G("a", "Hades", InstallState.UpdateAvailable, 3_000_000_000), G("b", "Celeste", InstallState.UpdateAvailable, 1_800_000_000),
            G("c", "Doom", InstallState.UpdateAvailable), G("d", "Tetris")])!;
        Assert.Equal("3 game updates waiting · 4.8 GB", card.Title);
        Assert.Equal("Celeste, Doom, Hades", card.Detail);
        Assert.Null(InfoTicker.Updates([G("d", "Tetris")]));
    }

    [Fact]
    public void Today_counts_only_today_and_names_the_week_top()
    {
        var day = Now.Date;
        PlaySession S(string id, DateTimeOffset start, double hours) => new(id, start, start.AddHours(hours), false, null, null);
        var sessions = new[]
        {
            S("a", Now.AddHours(-3), 1.2), // 1 h 12 m today
            S("b", Now.AddDays(-1), 4),
            S("a", Now.AddDays(-30), 9),
        };
        var card = InfoTicker.Today(Input(games: [G("a", "Hades"), G("b", "Celeste")], sessions: sessions))!;
        Assert.Equal("Played 1 h 12 m today", card.Title);
        Assert.StartsWith("This week", card.Detail);
        Assert.Null(InfoTicker.Today(Input(sessions: [S("b", Now.AddDays(-2), 4)])));
    }

    [Fact]
    public void Battery_needs_enough_sessions_and_not_charging()
    {
        PlaySession S(int i) => new("a", Now.AddDays(-i).AddHours(-1), Now.AddDays(-i), true, 80, 50); // 30 %/h
        var sessions = new[] { S(1), S(2), S(3) };
        var card = InfoTicker.Battery(Input(sessions: sessions, battery: new BatteryNow(60, false)))!;
        Assert.Equal("About 2 h left", card.Title);
        Assert.Null(InfoTicker.Battery(Input(sessions: sessions, battery: new BatteryNow(60, true))));
        Assert.Null(InfoTicker.Battery(Input(sessions: sessions[..2], battery: new BatteryNow(60, false))));
        Assert.Null(InfoTicker.Battery(Input(sessions: sessions)));
    }

    [Fact]
    public void Releases_within_a_week()
    {
        var today = DateOnly.FromDateTime(Now.LocalDateTime);
        var card = InfoTicker.Releases(Input(reminders:
        [
            new Reminder(1, "Far Game", today.AddDays(20).ToString("yyyy-MM-dd"), false, null),
            new Reminder(2, "Soon Game", today.AddDays(3).ToString("yyyy-MM-dd"), false, null),
            new Reminder(3, "Tba Game", null, true, null),
            new Reminder(4, "Past Game", today.AddDays(-1).ToString("yyyy-MM-dd"), false, null),
        ]))!;
        Assert.Equal("Out in 3 days: Soon Game", card.Title);
    }

    [Fact]
    public void Cycle_keeps_order_and_skips_switched_off_or_empty_cards()
    {
        var input = Input([new DriveSpace("Internal SSD", 1000 * GB, 212 * GB, System: true)], [G("a", "Hades", InstallState.UpdateAvailable)]);
        Assert.Equal([TickerCardKind.Storage, TickerCardKind.Updates], InfoTicker.Cycle(input, new TickerSettings()).Select(c => c.Kind!.Value));
        Assert.Equal([TickerCardKind.Updates], InfoTicker.Cycle(input, new TickerSettings { Hidden = [TickerCardKind.Storage] }).Select(c => c.Kind!.Value));
        Assert.Empty(InfoTicker.Cycle(input, new TickerSettings { On = false }));
    }

    [Fact]
    public void Sizes_and_hours()
    {
        Assert.Equal("1 TB", InfoTicker.Size(1000 * GB));
        Assert.Equal("4.8 GB", InfoTicker.Size(4_800_000_000));
        Assert.Equal("820 MB", InfoTicker.Size(820_000_000));
        Assert.Equal("45 m", InfoTicker.Hours(TimeSpan.FromMinutes(45)));
        Assert.Equal("6 h", InfoTicker.Hours(TimeSpan.FromHours(6)));
    }

    [Fact]
    public async Task Ticker_settings_default_on_and_save()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var store = new SettingsStore(Path.Combine(dir, "settings.json"));
        Assert.True((await store.LoadAsync()).Ticker.On);
        await store.SaveAsync((await store.LoadAsync()) with { Ticker = new TickerSettings { Hidden = [TickerCardKind.Battery] } });
        var back = await new SettingsStore(Path.Combine(dir, "settings.json")).LoadAsync();
        Assert.Equal([TickerCardKind.Battery], back.Ticker.Hidden);
    }
}
