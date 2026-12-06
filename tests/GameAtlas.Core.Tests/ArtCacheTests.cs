using System.Net;
using GameAtlas.Core.Art;

namespace GameAtlas.Core.Tests;

public class ArtCacheTests
{
    /// <summary>Holds every download until released, so several requests overlap.</summary>
    private sealed class SlowHttp : HttpMessageHandler
    {
        public int Count;
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Count);
            await Release.Task;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("jpg") };
        }
    }

    [Fact]
    public async Task Downloads_an_image_once_and_reads_it_from_disk_afterwards()
    {
        using var t = new TempDir();
        var http = new SlowHttp();
        var cache = new ArtCache(new HttpClient(http), Path.Combine(t.Path, "art"));
        const string url = "https://cdn.example.com/steam/apps/620/library_600x900.jpg";

        // A tile, the backdrop and the colour sampler ask at the same time.
        var asks = Enumerable.Range(0, 3).Select(_ => cache.GetAsync(url)).ToList();
        http.Release.SetResult();
        var paths = await Task.WhenAll(asks);

        Assert.Equal(1, http.Count);
        Assert.All(paths, p => Assert.Equal(paths[0], p));
        Assert.True(File.Exists(paths[0]));

        // Next start: a new cache over the same folder never touches the network.
        var again = new SlowHttp();
        var later = await new ArtCache(new HttpClient(again), Path.Combine(t.Path, "art")).GetAsync(url);
        Assert.Equal(paths[0], later);
        Assert.Equal(0, again.Count);
    }
}
