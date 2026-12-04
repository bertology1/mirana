using System.Security.Cryptography;
using System.Text;

namespace GameAtlas.Core.Parsing;

/// <summary>Computes MSIX package family names without needing the package to be queried.</summary>
public static class PackageFamily
{
    private const string Base32 = "0123456789abcdefghjkmnpqrstvwxyz"; // Crockford, lowercase

    /// <summary>
    /// The 13-character publisher id: SHA-256 of the UTF-16LE publisher string, first 8 bytes,
    /// encoded 5 bits at a time (64 bits padded to 65).
    /// </summary>
    public static string PublisherId(string publisher)
    {
        var hash = SHA256.HashData(Encoding.Unicode.GetBytes(publisher));
        ulong bits = 0;
        for (var b = 0; b < 8; b++) bits = (bits << 8) | hash[b];
        var sb = new StringBuilder(13);
        for (var c = 0; c < 13; c++)
        {
            var shift = 64 - 5 * (c + 1); // last chunk takes the final 4 bits padded with a zero
            var chunk = shift >= 0 ? (int)((bits >> shift) & 0x1F) : (int)((bits << -shift) & 0x1F);
            sb.Append(Base32[chunk]);
        }
        return sb.ToString();
    }

    public static string FamilyName(string packageName, string publisher) => $"{packageName}_{PublisherId(publisher)}";
}
