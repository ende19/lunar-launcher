using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LunarLauncher;

/// <summary>
/// A file Lunar Roleplay adds to the game folder (today: its own Wwise sound banks), announced in
/// client-version.json's gameFiles. Path is relative to the game folder; Url must be a release asset of
/// ende19/lunar-assets; Sha256 and Size are checked before the file is put in place.
/// </summary>
internal sealed record GameFile(string Path, string Url, string Sha256, long Size)
{
    public const string ReleasePrefix = "https://github.com/ende19/lunar-assets/releases/download/";
    // Only Wwise banks in the game's custom bank folder, for now: nothing else in the game folder can be written.
    private static readonly Regex AllowedPath = new("^Phoenix/Content/WwiseAudio/Windows/[A-Za-z0-9_]{1,64}\\.bnk$");

    public bool IsValid() =>
        AllowedPath.IsMatch(Path ?? "") &&
        Uri.TryCreate(Url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        Url.StartsWith(ReleasePrefix, StringComparison.Ordinal) && !Url.Contains("..") &&
        Sha256 is { Length: 64 } && Sha256.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f') &&
        Size is > 0 and < 256L * 1024 * 1024;
}

/// <summary>
/// Puts the announced game files in the game folder before the game starts: a file that is missing or differs from
/// its hash is downloaded, checked and moved into place. The game folder is the one set in ArcaneMP
/// (game_path in ArcaneMP_launcher.json next to the client). Nothing here stops the player from joining: without a
/// game path, a connection or write access, the game simply starts without the newer files.
/// </summary>
internal static class GameFiles
{
    private const string GameConfig = "ArcaneMP_launcher.json";
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);

    /// <summary>The game folder chosen in ArcaneMP, or null when it is unknown or does not look like the game.</summary>
    public static string? GameFolder()
    {
        try
        {
            var config = System.IO.Path.Combine(ClientInstaller.ClientDir, GameConfig);
            if (!File.Exists(config)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(config));
            if (!doc.RootElement.TryGetProperty("game_path", out var value) || value.ValueKind != JsonValueKind.String) return null;
            var folder = System.IO.Path.GetFullPath(value.GetString()!);
            return Directory.Exists(System.IO.Path.Combine(folder, "Phoenix")) ? folder : null;
        }
        catch (Exception) { return null; }
    }

    /// <summary>The files that are missing or differ in the game folder.</summary>
    public static List<GameFile> Pending(string game, IReadOnlyList<GameFile> files) =>
        files.Where(file =>
        {
            try
            {
                var target = Target(game, file);
                return !File.Exists(target) || new FileInfo(target).Length != file.Size || HashFile(target) != file.Sha256;
            }
            catch (Exception) { return true; }
        }).ToList();

    public static async Task SyncAsync(HttpClient http, string game, IReadOnlyList<GameFile> pending, IProgress<InstallProgress> progress, CancellationToken cancel)
    {
        var total = pending.Sum(file => file.Size);
        long done = 0;
        foreach (var file in pending)
        {
            var target = Target(game, file);
            var part = target + ".part";
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
            try
            {
                await DownloadAsync(http, file, part, read => progress.Report(new InstallProgress("Aggiornamento dei file di gioco…",
                    total == 0 ? 1 : (double)(done + read) / total, $"{System.IO.Path.GetFileName(file.Path)} · {(done + read) / 1024} / {total / 1024} KB")), cancel);
                File.Move(part, target, overwrite: true);
            }
            finally
            {
                try { File.Delete(part); } catch (Exception) { /* Overwritten next time. */ }
            }
            done += file.Size;
        }
    }

    /// <summary>The file's place in the game folder; never outside it.</summary>
    private static string Target(string game, GameFile file)
    {
        var root = System.IO.Path.GetFullPath(game) + System.IO.Path.DirectorySeparatorChar;
        var target = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, file.Path.Replace('/', System.IO.Path.DirectorySeparatorChar)));
        if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new LauncherException("Percorso di un file di gioco non valido.");
        return target;
    }

    private static async Task DownloadAsync(HttpClient http, GameFile file, string part, Action<long> report, CancellationToken cancel)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        stall.CancelAfter(StallTimeout);
        try
        {
            using var response = await http.GetAsync(file.Url, HttpCompletionOption.ResponseHeadersRead, stall.Token);
            if (!response.IsSuccessStatusCode) throw new LauncherException($"Download dei file di gioco non riuscito (HTTP {(int)response.StatusCode}).");
            await using var source = await response.Content.ReadAsStreamAsync(stall.Token);
            await using (var target = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[1 << 16];
                long total = 0;
                var lastReport = Stopwatch.StartNew();
                int read;
                while ((read = await source.ReadAsync(buffer, stall.Token)) > 0)
                {
                    stall.CancelAfter(StallTimeout);
                    total += read;
                    if (total > file.Size) throw new LauncherException("Un file di gioco scaricato è più grande del previsto.");
                    hash.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), stall.Token);
                    if (lastReport.ElapsedMilliseconds >= 250) { report(total); lastReport.Restart(); }
                }
                if (total != file.Size || Convert.ToHexStringLower(hash.GetHashAndReset()) != file.Sha256)
                {
                    throw new LauncherException("Un file di gioco scaricato non corrisponde a quello pubblicato.");
                }
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new LauncherException("Download dei file di gioco interrotto: connessione assente o troppo lenta.");
        }
        catch (HttpRequestException error)
        {
            throw new LauncherException("Download dei file di gioco non riuscito: " + error.Message, error);
        }
    }

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}
