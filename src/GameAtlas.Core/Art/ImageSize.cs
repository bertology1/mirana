using System.Buffers.Binary;

namespace GameAtlas.Core.Art;

/// <summary>
/// Reads an image's width and height from its header (PNG, JPEG, GIF, BMP, WebP) without decoding it,
/// so a cover's shape can be known once, when it's cached.
/// </summary>
public static class ImageSize
{
    /// <summary>Width / height, or null when the file can't be read.</summary>
    public static double? Aspect(string path) => Read(path) is { } s && s.Height > 0 ? (double)s.Width / s.Height : null;

    public static bool IsSquare(double aspect) => aspect is >= 0.9 and <= 1.1;

    /// <summary>A 2:3 poster (0.667), allowing for the slightly different store sizes (342x482, 660x930).</summary>
    public static bool IsPoster(double aspect) => aspect is >= 0.6 and <= 0.74;

    public static (int Width, int Height)? Read(string path)
    {
        try
        {
            using var f = File.OpenRead(path);
            return Read(f);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static (int Width, int Height)? Read(Stream s)
    {
        Span<byte> h = stackalloc byte[30];
        var n = ReadAtMost(s, h);
        if (n < 10) return null;

        // PNG: signature, then the IHDR chunk with big-endian width and height.
        if (n >= 24 && h[0] == 0x89 && h[1] == 'P' && h[2] == 'N' && h[3] == 'G')
            return (BinaryPrimitives.ReadInt32BigEndian(h[16..]), BinaryPrimitives.ReadInt32BigEndian(h[20..]));
        // GIF: little-endian logical screen size.
        if (h[0] == 'G' && h[1] == 'I' && h[2] == 'F')
            return (BinaryPrimitives.ReadUInt16LittleEndian(h[6..]), BinaryPrimitives.ReadUInt16LittleEndian(h[8..]));
        // BMP: BITMAPINFOHEADER width/height (height may be negative for top-down bitmaps).
        if (n >= 26 && h[0] == 'B' && h[1] == 'M')
            return (BinaryPrimitives.ReadInt32LittleEndian(h[18..]), Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(h[22..])));
        // WebP: RIFF....WEBP then VP8 / VP8L / VP8X.
        if (n >= 30 && h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F' && h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P')
        {
            var chunk = System.Text.Encoding.ASCII.GetString(h[12..16]);
            return chunk switch
            {
                "VP8 " => (BinaryPrimitives.ReadUInt16LittleEndian(h[26..]) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(h[28..]) & 0x3FFF),
                "VP8L" => (1 + ((h[22] << 8 | h[21]) & 0x3FFF), 1 + ((h[24] << 10 | h[23] << 2 | h[22] >> 6) & 0x3FFF)),
                "VP8X" => (1 + (h[24] | h[25] << 8 | h[26] << 16), 1 + (h[27] | h[28] << 8 | h[29] << 16)),
                _ => null,
            };
        }
        // JPEG: walk the segments to the first start-of-frame marker.
        if (h[0] == 0xFF && h[1] == 0xD8)
        {
            s.Position = 2;
            Span<byte> seg = stackalloc byte[9];
            while (true)
            {
                int b;
                do b = s.ReadByte(); while (b == 0xFF);
                if (b < 0) return null;
                var marker = b;
                if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7)) continue; // markers without a length
                if (ReadAtMost(s, seg[..2]) < 2) return null;
                var len = BinaryPrimitives.ReadUInt16BigEndian(seg);
                if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                {
                    if (ReadAtMost(s, seg[..5]) < 5) return null;
                    return (BinaryPrimitives.ReadUInt16BigEndian(seg[3..]), BinaryPrimitives.ReadUInt16BigEndian(seg[1..]));
                }
                if (len < 2) return null;
                s.Seek(len - 2, SeekOrigin.Current);
            }
        }
        return null;
    }

    private static int ReadAtMost(Stream s, Span<byte> buffer)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var read = s.Read(buffer[total..]);
            if (read == 0) break;
            total += read;
        }
        return total;
    }
}
