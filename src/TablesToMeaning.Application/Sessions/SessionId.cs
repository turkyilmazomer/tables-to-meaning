using System.Buffers.Text;
using System.Security.Cryptography;

namespace TablesToMeaning.Application.Sessions;

/// <summary>
/// A 128-bit random session identifier, encoded as 22 base64url characters.
/// Parsing is strict, so a valid identifier is always safe to use as a directory name.
/// </summary>
public readonly record struct SessionId
{
    private const int ByteLength = 16;
    private const int EncodedLength = 22;

    private SessionId(string value) => Value = value;

    /// <summary>Gets the encoded identifier.</summary>
    public string Value { get; }

    /// <summary>Creates a new cryptographically random identifier.</summary>
    /// <returns>The identifier.</returns>
    public static SessionId New() => new(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(ByteLength)));

    /// <summary>Parses an encoded identifier.</summary>
    /// <param name="text">The text to parse.</param>
    /// <param name="sessionId">The parsed identifier when successful.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is a well-formed identifier.</returns>
    public static bool TryParse(string? text, out SessionId sessionId)
    {
        sessionId = default;
        if (text is not { Length: EncodedLength } || !text.All(IsBase64UrlCharacter))
        {
            return false;
        }

        Span<byte> buffer = stackalloc byte[ByteLength];
        if (!Base64Url.TryDecodeFromChars(text, buffer, out var written) || written != ByteLength)
        {
            return false;
        }

        sessionId = new SessionId(text);
        return true;
    }

    /// <inheritdoc />
    public override string ToString() => Value;

    private static bool IsBase64UrlCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || character is '-' or '_';
}
