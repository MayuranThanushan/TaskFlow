using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using TaskFlow.Application.Features.Tasks;
namespace TaskFlow.Infrastructure.Platform;

public interface IFileStore
{
    Task WriteAsync(string key, Stream content, CancellationToken token = default);
    Stream OpenRead(string key);
    void Delete(string key);
    IEnumerable<(string Key, DateTime ModifiedUtc)> List();
}
// Local private directory. A hosted object store can replace this interface without changing callers.
public sealed class LocalFileStore(IConfiguration configuration, IHostEnvironment environment) : IFileStore
{
    private readonly string root = Path.GetFullPath(configuration["Attachments:Directory"] ?? Path.Combine(environment.ContentRootPath, "../../.local/attachments"));
    private string At(string key)
    {
        if (key.Length != 32 || !key.All(char.IsAsciiHexDigitLower)) throw new ArgumentException("Invalid storage key.");
        return Path.Combine(root, key[..2], key);
    }
    public async Task WriteAsync(string key, Stream content, CancellationToken token = default)
    {
        var path = At(key); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, Options = FileOptions.Asynchronous };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        try { await using var file = new FileStream(path, options); await content.CopyToAsync(file, token); }
        catch { File.Delete(path); throw; }
    }
    public Stream OpenRead(string key) => new FileStream(At(key), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
    public void Delete(string key) { var path = At(key); if (File.Exists(path)) File.Delete(path); }
    public IEnumerable<(string Key, DateTime ModifiedUtc)> List() => !Directory.Exists(root) ? [] : Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .Select(p => (Path.GetFileName(p), File.GetLastWriteTimeUtc(p))).Where(f => f.Item1.Length == 32 && f.Item1.All(char.IsAsciiHexDigitLower));
}

// Allowlist plus content check. This stops mislabelled and browser-executable files; it is not a virus scan.
public static class FileRules
{
    private static readonly Dictionary<string, (string Type, byte[][] Signatures)> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = ("image/png", [[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]]), [".jpg"] = ("image/jpeg", [[0xFF, 0xD8, 0xFF]]), [".jpeg"] = ("image/jpeg", [[0xFF, 0xD8, 0xFF]]),
        [".gif"] = ("image/gif", ["GIF87a"u8.ToArray(), "GIF89a"u8.ToArray()]), [".webp"] = ("image/webp", ["RIFF"u8.ToArray()]), [".pdf"] = ("application/pdf", ["%PDF-"u8.ToArray()]),
        [".docx"] = ("application/vnd.openxmlformats-officedocument.wordprocessingml.document", [[0x50, 0x4B, 0x03, 0x04]]),
        [".xlsx"] = ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", [[0x50, 0x4B, 0x03, 0x04]]),
        [".pptx"] = ("application/vnd.openxmlformats-officedocument.presentationml.presentation", [[0x50, 0x4B, 0x03, 0x04]]),
        [".txt"] = ("text/plain", []), [".md"] = ("text/markdown", []), [".csv"] = ("text/csv", [])
    };
    public static string Name(string? raw)
    {
        var name = (raw ?? "").Replace('\\', '/'); name = name[(name.LastIndexOf('/') + 1)..].Trim();
        if (name.Length is 0 or > 200 || name.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) || name.StartsWith('.')) throw new TaskValidationException("file", "Use a file name of up to 200 ordinary characters.");
        return name;
    }
    public static string Check(string name, ReadOnlySpan<byte> content)
    {
        if (!Types.TryGetValue(Path.GetExtension(name), out var rule)) throw new TaskValidationException("file", "Supported files: PNG, JPG, GIF, WEBP, PDF, DOCX, XLSX, PPTX, TXT, MD and CSV.");
        var bytes = content.ToArray(); var valid = rule.Signatures.Length == 0 ? IsText(bytes) : rule.Signatures.Any(s => bytes.AsSpan().StartsWith(s));
        if (rule.Type == "image/webp") valid = valid && bytes.Length > 12 && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8);
        return valid ? rule.Type : throw new TaskValidationException("file", "The file content does not match its type.");
    }
    private static bool IsText(byte[] bytes)
    {
        if (Array.IndexOf(bytes, (byte)0) >= 0) return false;
        try { new UTF8Encoding(false, true).GetCharCount(bytes); return true; } catch (DecoderFallbackException) { return false; }
    }
}

public enum ScanResult { Clean, Infected, Unavailable }
public interface IFileScanner { Task<ScanResult> ScanAsync(Stream content, CancellationToken token = default); }
// ClamAV INSTREAM protocol. Without a configured, reachable scanner the answer is Unavailable and files stay quarantined.
public sealed class ClamAvScanner(IConfiguration configuration) : IFileScanner
{
    public async Task<ScanResult> ScanAsync(Stream content, CancellationToken token = default)
    {
        if (configuration["Attachments:ClamAvHost"] is not { Length: > 0 } host) return ScanResult.Unavailable;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token); limit.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            using var client = new TcpClient(); await client.ConnectAsync(host, configuration.GetValue("Attachments:ClamAvPort", 3310), limit.Token);
            await using var stream = client.GetStream(); await stream.WriteAsync("zINSTREAM\0"u8.ToArray(), limit.Token);
            var buffer = new byte[4 + 65536]; int read;
            while ((read = await content.ReadAsync(buffer.AsMemory(4), limit.Token)) > 0) { BinaryPrimitives.WriteInt32BigEndian(buffer, read); await stream.WriteAsync(buffer.AsMemory(0, 4 + read), limit.Token); }
            await stream.WriteAsync(new byte[4], limit.Token);
            var reply = new byte[512]; var length = 0;
            while (length < reply.Length && (read = await stream.ReadAsync(reply.AsMemory(length), limit.Token)) > 0) { length += read; if (reply[length - 1] == 0) break; }
            var text = Encoding.ASCII.GetString(reply, 0, length).TrimEnd('\0', '\n');
            return text == "stream: OK" ? ScanResult.Clean : text.EndsWith(" FOUND", StringComparison.Ordinal) ? ScanResult.Infected : ScanResult.Unavailable;
        }
        catch (Exception error) when (error is SocketException or IOException || error is OperationCanceledException && !token.IsCancellationRequested) { return ScanResult.Unavailable; }
    }
}
