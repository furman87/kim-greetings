using System.Buffers.Binary;
using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Kim;

public sealed record VideoSubmission(
    string Id, string SenderName, string ReceivedAtUtc, string OriginalFilename, string StoredFilename, long SizeBytes)
{
    public DateTimeOffset ReceivedAt => DateTimeOffset.Parse(ReceivedAtUtc, CultureInfo.InvariantCulture);
}

public sealed class UploadStore(string dataDirectory)
{
    public const long FileLimit = 250L * 1024 * 1024;
    public const long RequestLimit = 256L * 1024 * 1024;

    private const string SelectSubmissions = """
        SELECT id AS Id, sender_name AS SenderName, received_at_utc AS ReceivedAtUtc,
               original_filename AS OriginalFilename, stored_filename AS StoredFilename, size_bytes AS SizeBytes
        FROM uploads
        """;

    private readonly string _uploadDirectory = Path.Combine(dataDirectory, "uploads");
    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = Path.Combine(dataDirectory, "greetings.sqlite3")
    }.ToString();

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_uploadDirectory);
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        await connection.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS uploads (
                id TEXT PRIMARY KEY NOT NULL,
                sender_name TEXT NOT NULL,
                received_at_utc TEXT NOT NULL,
                original_filename TEXT NOT NULL,
                stored_filename TEXT NOT NULL UNIQUE,
                size_bytes INTEGER NOT NULL
            );
            """);
    }

    public async Task<IReadOnlyList<VideoSubmission>> ListAsync(CancellationToken cancellationToken)
    {
        using var connection = new SqliteConnection(_connectionString);
        var submissions = await connection.QueryAsync<VideoSubmission>(new CommandDefinition(
            SelectSubmissions + " ORDER BY received_at_utc DESC, id DESC", cancellationToken: cancellationToken));
        return submissions.AsList();
    }

    public async Task<VideoSubmission?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        using var connection = new SqliteConnection(_connectionString);
        return await connection.QuerySingleOrDefaultAsync<VideoSubmission>(new CommandDefinition(
            SelectSubmissions + " WHERE id = @Id", new { Id = id.ToString("N") }, cancellationToken: cancellationToken));
    }

    public string? FindVideoFile(VideoSubmission submission)
    {
        var name = submission.StoredFilename;
        if (string.IsNullOrEmpty(name) || name != Path.GetFileName(name))
        {
            return null;
        }

        var path = Path.Combine(_uploadDirectory, name);
        return File.Exists(path) ? path : null;
    }

    public static async Task<bool> IsSupportedVideoAsync(IFormFile video, string extension, CancellationToken cancellationToken)
    {
        if (extension is not (".mp4" or ".mov" or ".m4v") || video.Length < 8)
        {
            return false;
        }

        // ISO media files and QuickTime movies begin with a sized atom.
        using var stream = video.OpenReadStream();
        var header = new byte[8];
        await stream.ReadExactlyAsync(header, cancellationToken);
        var atomSize = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (atomSize != 0 && atomSize != 1 && (atomSize < 8 || atomSize > video.Length))
        {
            return false;
        }

        var atom = header.AsSpan(4);
        return atom.SequenceEqual("ftyp"u8) || atom.SequenceEqual("wide"u8) ||
            atom.SequenceEqual("mdat"u8) || atom.SequenceEqual("moov"u8) ||
            atom.SequenceEqual("free"u8) || atom.SequenceEqual("skip"u8);
    }

    public async Task SaveAsync(Guid submissionId, string sender, string originalName, string extension, IFormFile video,
        CancellationToken cancellationToken)
    {
        using var connection = new SqliteConnection(_connectionString);
        var id = submissionId.ToString("N");
        if (await connection.QuerySingleOrDefaultAsync<int?>(
            "SELECT 1 FROM uploads WHERE id = @Id", new { Id = id }) is not null)
        {
            return;
        }

        var attemptId = Guid.NewGuid().ToString("N");
        var tempPath = Path.Combine(_uploadDirectory, $".{attemptId}.part");
        var pathToCleanUp = tempPath;

        try
        {
            await using (var destination = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                await video.CopyToAsync(destination, cancellationToken);
                await destination.FlushAsync(cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            var received = DateTimeOffset.UtcNow;
            var timestamp = received.ToString("yyyyMMdd-HHmmss'Z'", CultureInfo.InvariantCulture);
            var senderFilename = new string(sender.Where(character => char.IsLetterOrDigit(character) || character == ' ')
                .Take(48).ToArray()).Trim().Replace(' ', '-');
            var storedName = $"{timestamp}_{senderFilename}_{attemptId}{extension}";
            var storedPath = Path.Combine(_uploadDirectory, storedName);
            File.Move(tempPath, storedPath);
            pathToCleanUp = storedPath;

            // First complete the file, then record it. Only one attempt can claim a submission ID.
            var inserted = await connection.ExecuteAsync("""
                INSERT INTO uploads (id, sender_name, received_at_utc, original_filename, stored_filename, size_bytes)
                VALUES (@Id, @Sender, @Received, @OriginalName, @StoredName, @Size)
                ON CONFLICT (id) DO NOTHING
                """, new
            {
                Id = id,
                Sender = sender,
                Received = received.ToString("O", CultureInfo.InvariantCulture),
                OriginalName = originalName,
                StoredName = storedName,
                Size = video.Length
            });

            if (inserted == 1)
            {
                pathToCleanUp = null;
            }
        }
        finally
        {
            if (pathToCleanUp is not null)
            {
                File.Delete(pathToCleanUp);
            }
        }
    }
}
