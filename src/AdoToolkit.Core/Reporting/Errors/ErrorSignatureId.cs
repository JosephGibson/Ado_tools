using System.Security.Cryptography;
using System.Text;

namespace AdoToolkit.Core.Reporting.Errors;

// The signature of one wording of an error: "e", the scheme, "-", then the first 16 hexadecimal
// digits of the SHA-256 of the form's key in UTF-8. The key holds nothing that changes from build to
// build, so the signature names the error in any build, and no text of the message can be read back
// from it: it can be pasted into a bug. Once a scheme has shipped, a change that would move one of
// its signatures is withdrawn or raises the scheme.
internal static class ErrorSignatureId
{
    internal const int Scheme = 1;
    private const int Digits = 16;

    internal static string Of(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return "e" + Scheme.ToString(CultureInfo.InvariantCulture) + "-" + Convert.ToHexStringLower(hash, 0, Digits / 2);
    }

    // Whether text has the form of a signature, of any scheme: "e", a number from 1, "-" and 16
    // hexadecimal digits in lower case. The scheme is returned, or 0.
    internal static bool TryParse(string? text, out int scheme)
    {
        scheme = 0;
        if (string.IsNullOrEmpty(text) || text.Length < Digits + 3 || text[0] != 'e') return false;
        int dash = text.IndexOf('-', StringComparison.Ordinal);
        if (dash < 2 || dash > 6 || text.Length != dash + 1 + Digits || text[1] == '0') return false;
        for (int index = 1; index < dash; index++)
            if (!char.IsAsciiDigit(text[index])) return false;
        for (int index = dash + 1; index < text.Length; index++)
            if (!char.IsAsciiDigit(text[index]) && text[index] is not (>= 'a' and <= 'f')) return false;
        scheme = int.Parse(text.AsSpan(1, dash - 1), NumberStyles.None, CultureInfo.InvariantCulture);
        return true;
    }
}
