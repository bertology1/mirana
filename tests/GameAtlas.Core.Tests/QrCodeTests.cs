using GameAtlas.Core.Share;
using Xunit;

namespace GameAtlas.Core.Tests;

public class QrCodeTests
{
    [Fact]
    public void ReedSolomonMatchesTheHelloWorldExample()
    {
        // "HELLO WORLD" as version 1-M data codewords, and its 10 error correction codewords (the standard worked example).
        byte[] data = [32, 91, 11, 120, 209, 114, 220, 77, 67, 64, 236, 17, 236, 17, 236, 17];
        var ecc = QrCode.ReedSolomonRemainder(data, QrCode.ReedSolomonDivisor(10));
        Assert.Equal(new byte[] { 196, 35, 39, 119, 235, 215, 231, 226, 93, 23 }, ecc);
    }

    [Theory]
    [InlineData(0, 0, 0b101010000010010)] // M, mask 0
    [InlineData(4, 1, 0b110011000101111)] // L, mask 4
    public void FormatBits(int mask, int ecc, int expected)
    {
        Assert.Equal(expected, QrCode.FormatBits(mask, ecc));
    }

    [Fact]
    public void LinksFitAndKeepTheirFinderPatterns()
    {
        var qr = QrCode.Encode("http://192.168.100.200:54321/share/0123456789abcdef.png");
        Assert.InRange(qr.Version, 3, 5);
        Assert.Equal(qr.Version * 4 + 17, qr.Size);
        foreach (var (x, y) in new[] { (0, 0), (qr.Size - 7, 0), (0, qr.Size - 7) })
        {
            Assert.True(qr[x, y] && qr[x + 6, y + 6] && qr[x + 3, y + 3]); // outer ring corners and centre dark
            Assert.False(qr[x + 1, y + 1]);                                 // light ring
        }
        Assert.True(qr[8, qr.Size - 8]); // the dark module
        Assert.Equal(16, QrCode.DataCodewords(1));
        Assert.Equal(216, QrCode.DataCodewords(10));
    }

    [Fact]
    public void TooLongThrows() => Assert.Throws<ArgumentException>(() => QrCode.Encode(new string('a', 400)));
}

public class LocalShareServerTests
{
    [Fact]
    public async Task ServesTheImageOnlyAtItsSecretPath()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];
        using var server = LocalShareServer.StartOnLoopback(png);
        using var http = new HttpClient();
        Assert.Equal(png, await http.GetByteArrayAsync(server.Link));
        var other = new UriBuilder(server.Link) { Path = "/settings.json" }.Uri;
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await http.GetAsync(other)).StatusCode);
        Assert.Matches(@"^/[0-9a-f]{24}\.png$", server.Link.AbsolutePath);
    }
}
