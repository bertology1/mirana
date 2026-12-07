using System.Text.Json.Serialization;

namespace GameAtlas.Core.ForYou;

/// <summary>A release-day reminder (X on a "Coming soon" game, #76).</summary>
public sealed record Reminder(int Id, string Title, string? Released, bool Tba, string? Image);

/// <summary>For You's own settings (#76), saved with the rest. Nothing here leaves the device.</summary>
public sealed class ForYouSettings
{
    /// <summary>Games the player said "Not for me" to; similar games count less.</summary>
    public List<NotForMe> NotForMe { get; set; } = [];
    public List<Reminder> Reminders { get; set; } = [];
    /// <summary>Highest content rating to suggest (Settings › For You).</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<ContentRating>))]
    public ContentRating MaxRating { get; set; } = ContentRating.Mature;

    /// <summary>A copy to change, so settings are swapped whole (settings are records elsewhere).</summary>
    public ForYouSettings Copy() => new() { NotForMe = [.. NotForMe], Reminders = [.. Reminders], MaxRating = MaxRating };
}

/// <summary>The game database's catalogue pages For You last fetched, kept a day so it works offline.</summary>
public sealed class CandidateCache
{
    public DateTimeOffset FetchedAt { get; set; }
    /// <summary>What the pages were fetched for (genres and studios), so a new taste fetches again.</summary>
    public string Query { get; set; } = "";
    public List<Candidate> Released { get; set; } = [];
    public List<Candidate> Upcoming { get; set; } = [];
}
