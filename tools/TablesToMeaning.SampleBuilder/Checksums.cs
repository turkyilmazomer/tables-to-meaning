using System.Security.Cryptography;

namespace TablesToMeaning.SampleBuilder;

/// <summary>SHA-256 helpers. Checksum files use the <c>shasum -a 256</c> format: "&lt;hex&gt;  &lt;file name&gt;".</summary>
internal static class Checksums
{
    public static async Task<string> ComputeAsync(string filePath, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexStringLower(hash);
    }

    public static string ChecksumPathFor(string filePath) => filePath + ".sha256";

    public static async Task<string?> ReadExpectedAsync(string filePath, CancellationToken cancellationToken)
    {
        var checksumPath = ChecksumPathFor(filePath);
        if (!File.Exists(checksumPath))
        {
            return null;
        }

        var content = await File.ReadAllTextAsync(checksumPath, cancellationToken);
        return content.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
    }

    public static Task WriteAsync(string filePath, string checksum, CancellationToken cancellationToken) =>
        File.WriteAllTextAsync(ChecksumPathFor(filePath), $"{checksum}  {Path.GetFileName(filePath)}\n", cancellationToken);

    /// <summary>Verifies (or, when <paramref name="update"/> is set, records) the checksum of a file.</summary>
    public static async Task VerifyOrUpdateAsync(string filePath, bool update, CancellationToken cancellationToken)
    {
        var actual = await ComputeAsync(filePath, cancellationToken);
        var expected = await ReadExpectedAsync(filePath, cancellationToken);
        if (update)
        {
            await WriteAsync(filePath, actual, cancellationToken);
            Console.WriteLine($"recorded  {actual}  {filePath}");
            return;
        }

        if (expected is null)
        {
            throw new InvalidOperationException($"No checksum file for {filePath}. Re-run with --update-checksum to record one.");
        }

        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Checksum mismatch for {filePath}: expected {expected}, got {actual}.");
        }

        Console.WriteLine($"verified  {actual}  {filePath}");
    }
}
