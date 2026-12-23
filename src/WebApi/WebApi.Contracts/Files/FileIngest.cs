namespace soft.square.net.WebApi.Contracts.Files;

/// <summary>
/// Stores a file on the server's own initiative, without a browser upload: a module that fetches a picture from a feed
/// (the real estate importer) asks the storage module to keep a copy. Implemented by the storage module and registered in
/// its own services (scoped); the host resolves it from the module's container, in a tenant scope, for each call.
/// <para>
/// Like <see cref="Cdn.ICdnPurger"/>, an ingestor is never asked over HTTP: the module that provides it must be loaded in the
/// pool that stores. Without one, nothing is stored and callers keep what they had (the platform's default is no copy).
/// </para>
/// </summary>
public interface IFileIngestor
{
    /// <summary>Stores the file. The ingestor checks its own limits (size, type, quota) and throws <see cref="FileIngestRejectedException"/> to refuse.</summary>
    Task<StoredFile> StoreAsync(FileIngestRequest request, CancellationToken ct);

    /// <summary>Deletes a file this ingestor stored, by its asset id. A file that is already gone is not an error.</summary>
    Task DeleteAsync(string assetId, CancellationToken ct);
}

/// <summary>One file to keep.</summary>
/// <param name="Owner">The module that asks (<c>realestate</c>): the storage module groups and accounts files by owner.</param>
/// <param name="FileName">A name for the file, without a path. The ingestor may rename it.</param>
/// <param name="ContentType">The type the asker believes it has (<c>image/jpeg</c>); the ingestor checks the bytes.</param>
/// <param name="Content">The bytes. Read once, from the start; the caller disposes it.</param>
public sealed record FileIngestRequest(string Owner, string FileName, string ContentType, Stream Content)
{
    public const int MaxNameLength = 200;

    /// <summary>A folder inside the owner's area (<c>pictures</c>); null: the owner's root.</summary>
    public string? Folder { get; init; }

    public bool IsValid() =>
        Owner is { Length: > 0 and <= 64 } && FileName is { Length: > 0 and <= MaxNameLength } && !FileName.AsSpan().ContainsAny('/', '\\')
        && ContentType is { Length: > 0 and <= 127 } && Content is { CanRead: true }
        && (Folder is null || Folder.Length <= 200);
}

/// <summary>A file the storage module keeps.</summary>
/// <param name="AssetId">The id to give back to <see cref="IFileIngest.DeleteAsync"/> and to keep beside the record that uses it.</param>
/// <param name="Url">The address the file is served at (a path on the tenant's host, or absolute).</param>
/// <param name="Length">Bytes stored.</param>
/// <param name="Sha256">Lowercase hex of the stored bytes: callers may use it to store identical files once.</param>
public sealed record StoredFile(string AssetId, string Url, long Length, string Sha256);

/// <summary>The ingestor refuses this file on purpose (too big, not an allowed type, over quota). The message is for people.</summary>
public sealed class FileIngestRejectedException(string message) : Exception(message);

/// <summary>What became of a store or delete.</summary>
public enum FileIngestOutcome
{
    /// <summary>No ingestor is loaded here: nothing was stored (the default).</summary>
    NoStorage,

    /// <summary>Done.</summary>
    Done,

    /// <summary>The ingestor refused the file (see <see cref="FileIngestResult.Problem"/>); asking again with the same file will not help.</summary>
    Rejected,

    /// <summary>The ingestor failed or was too slow; asking again later may work.</summary>
    Failed
}

/// <param name="File">Set when <see cref="Outcome"/> is <see cref="FileIngestOutcome.Done"/> for a store.</param>
/// <param name="Problem">Set for <see cref="FileIngestOutcome.Rejected"/>: why, for people.</param>
public sealed record FileIngestResult(FileIngestOutcome Outcome, StoredFile? File = null, string? Problem = null)
{
    public bool Stored => Outcome == FileIngestOutcome.Done && File is not null;
}

/// <summary>
/// The host service over the loaded <see cref="IFileIngestor"/>s (scoped; the current scope's tenant). It never throws for
/// an ingestor's sake: refusals and failures are outcomes. When several are loaded, the first that is Done wins.
/// </summary>
public interface IFileIngest
{
    /// <exception cref="ArgumentException">The request is not valid.</exception>
    Task<FileIngestResult> StoreAsync(FileIngestRequest request, CancellationToken ct = default);

    /// <summary>Deletes by asset id on every loaded ingestor (an id belongs to one; the others ignore it).</summary>
    Task<FileIngestOutcome> DeleteAsync(string assetId, CancellationToken ct = default);
}
