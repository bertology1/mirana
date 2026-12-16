using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Services;

/// <summary>Source-generated serializers: no reflection at startup, trim/AOT safe.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
[JsonSerializable(typeof(GameLibrary))]
[JsonSerializable(typeof(GameAtlasSettings))]
[JsonSerializable(typeof(KeptLists))]
[JsonSerializable(typeof(EpicScanner.EpicManifest))]
[JsonSerializable(typeof(Dictionary<string, GameArt>))]
[JsonSerializable(typeof(Dictionary<string, Art.AutoArt>))]
[JsonSerializable(typeof(Dictionary<string, int>))]
[JsonSerializable(typeof(ForYou.CandidateCache))]
internal sealed partial class GameAtlasJson : JsonSerializerContext;

internal static class Json
{
    public static async Task<T?> ReadAsync<T>(string path, JsonTypeInfo<T> type, CancellationToken ct = default)
    {
        if (!File.Exists(path)) return default;
        try
        {
            // Shared for writing and deleting: a save swapping the file in (here or in another Game Atlas process)
            // must not be refused because this read has it open.
            await using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, useAsync: true);
            return await JsonSerializer.DeserializeAsync(s, type, ct);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return default; // corrupt cache (or a shape this build can't read, #314): start over
        }
    }

    /// <summary>Writes to a temp file then swaps it in, so a crash never leaves a half-written file.</summary>
    public static async Task WriteAsync<T>(string path, T value, JsonTypeInfo<T> type, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // A temp file of its own per write: two saves at once (quick setting changes) must not share one.
        var tmp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var s = File.Create(tmp))
            {
                await JsonSerializer.SerializeAsync(s, value, type, ct);
                // #235: on disk before the swap, so a restart soon after can't leave an empty file in its place (an
                // empty settings.json loads as the defaults: the font style and every other choice lost).
                s.Flush(flushToDisk: true);
            }
            // Windows refuses the swap while something holds the file open without sharing it (another program's read,
            // a virus scan): wait a moment and try again, up to about 2 s.
            for (var attempt = 1; ; attempt++)
            {
                try { File.Move(tmp, path, overwrite: true); return; }
                catch (Exception ex) when (attempt < 20 && ex is IOException or UnauthorizedAccessException) { await Task.Delay(100, ct); }
            }
        }
        catch
        {
            try { File.Delete(tmp); } catch (Exception) { }
            throw;
        }
    }
}
