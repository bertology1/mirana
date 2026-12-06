using System.Text.Json;
using GameAtlas.Core.Models;
using Microsoft.Data.Sqlite;

namespace GameAtlas.Core.Stores;

/// <summary>
/// GOG games the user owns, from GOG Galaxy 2.0's local database (read-only). Needs Galaxy installed and signed in;
/// Game Atlas never sees the GOG password or token.
/// </summary>
public sealed class GogOwnedSource(string? databaseOverride = null) : IOwnedGamesSource
{
    public StoreId Store => StoreId.Gog;

    public static string DefaultDatabase => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "GOG.com", "Galaxy", "storage", "galaxy-2.0.db");

    public Task<OwnedGames> ReadAsync(CancellationToken ct = default) => Task.Run(Read, ct);

    private OwnedGames Read()
    {
        var path = databaseOverride ?? DefaultDatabase;
        if (!File.Exists(path)) return OwnedGames.None(Store, AccountState.AppNotInstalled, "Install GOG Galaxy to see the games you own");
        IReadOnlyList<(string Id, string Title)> owned;
        try { owned = ReadDatabase(path); }
        catch (SqliteException)
        {
            // Galaxy may be writing to it: read a copy instead.
            var copy = Path.Combine(Path.GetTempPath(), $"gameatlas-galaxy-{Environment.ProcessId}.db");
            try
            {
                File.Copy(path, copy, overwrite: true);
                owned = ReadDatabase(copy);
            }
            catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException)
            {
                return OwnedGames.None(Store, AccountState.Error, "Couldn't read GOG Galaxy's library");
            }
            finally { try { File.Delete(copy); } catch (IOException) { } }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return OwnedGames.None(Store, AccountState.Error, "Couldn't read GOG Galaxy's library");
        }
        if (owned.Count == 0) return OwnedGames.None(Store, AccountState.NotSignedIn, "Sign in to GOG Galaxy");

        var games = owned.Select(o => new Game
        {
            Id = $"gog:{o.Id}",
            Store = StoreId.Gog,
            StoreGameId = o.Id,
            Title = o.Title,
            Launch = new UriLaunch($"goggalaxy://openGameView/{o.Id}"),
            Install = InstallState.NotInstalled,
        }).ToList();
        return new OwnedGames(new StoreAccount(Store, AccountState.Connected, "GOG Galaxy", games.Count), games);
    }

    /// <summary>GOG releases in the library ("gog_&lt;id&gt;"), without DLC or hidden ones, with their titles.</summary>
    internal static IReadOnlyList<(string Id, string Title)> ReadDatabase(string path)
    {
        var cs = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString();
        using var db = new SqliteConnection(cs);
        db.Open();

        bool HasTable(string name)
        {
            using var c = db.CreateCommand();
            c.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $n";
            c.Parameters.AddWithValue("$n", name);
            return c.ExecuteScalar() is not null;
        }
        if (!HasTable("LibraryReleases") || !HasTable("GamePieces") || !HasTable("GamePieceTypes")) return [];
        var hidden = new HashSet<string>();
        if (HasTable("ReleaseProperties"))
        {
            using var c = db.CreateCommand();
            c.CommandText = "SELECT releaseKey FROM ReleaseProperties WHERE isDlc = 1 OR isVisibleInLibrary = 0";
            using var r = c.ExecuteReader();
            while (r.Read()) hidden.Add(r.GetString(0));
        }

        var titles = new Dictionary<string, (string Title, bool Preferred)>();
        using (var c = db.CreateCommand())
        {
            c.CommandText = """
                SELECT lr.releaseKey, t.type, gp.value
                FROM LibraryReleases lr
                JOIN GamePieces gp ON gp.releaseKey = lr.releaseKey
                JOIN GamePieceTypes t ON t.id = gp.gamePieceTypeId
                WHERE lr.releaseKey LIKE 'gog\_%' ESCAPE '\' AND t.type IN ('title', 'originalTitle')
                """;
            using var r = c.ExecuteReader();
            while (r.Read())
            {
                var key = r.GetString(0);
                if (hidden.Contains(key)) continue;
                var preferred = r.GetString(1) == "title";
                if (titles.TryGetValue(key, out var have) && have.Preferred) continue;
                if (ParseTitle(r.IsDBNull(2) ? null : r.GetString(2)) is { } title) titles[key] = (title, preferred);
            }
        }
        return titles.Select(kv => (kv.Key["gog_".Length..], kv.Value.Title))
            .Where(t => t.Item1.Length > 0)
            .OrderBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    internal static string? ParseTitle(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("title", out var t)
                && t.ValueKind == JsonValueKind.String && t.GetString() is { Length: > 0 } s ? s.Trim() : null;
        }
        catch (JsonException) { return null; }
    }
}
