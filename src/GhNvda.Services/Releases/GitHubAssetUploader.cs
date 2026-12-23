using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;

namespace GhNvda.Services.Releases;

/// <summary>
/// Sends one release file up, through the same token, the same headers and the same failure kinds as
/// every other GitHub call.
///
/// How GitHub wants this done, quoted from the release-assets page: "The endpoint you call to upload
/// release assets is specific to your release. Use the upload_url returned in the response of the
/// Create a release endpoint"; the request carries the file "in its raw binary form, rather than JSON";
/// the name travels as a query parameter and the media type as the required Content-Type header.
/// https://docs.github.com/en/rest/releases/assets#upload-a-release-asset
///
/// Two things it does on purpose:
///   the address is built on the uploads host, not on api.github.com. The two are different hosts on
///   purpose, and posting a file to the API host is a 404 that looks like a permission problem.
///   the file is streamed from disk with its length declared up front, so a 100 MB installer is never
///   read into memory, and the progress comes from the stream itself rather than from a guess.
/// </summary>
public sealed class GitHubAssetUploader : IAssetUploader
{
    private const int BufferSize = 64 * 1024;

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly IAccessTokenProvider _tokens;
    private readonly GitHubApiOptions _options;
    private readonly HttpClient _http;

    /// <summary>
    /// Creates the uploader. <paramref name="handler"/> is what makes it testable without a network: the
    /// tests hand it a stub and assert the address, the headers and the body that were sent.
    /// </summary>
    public GitHubAssetUploader(
        IAccessTokenProvider tokens,
        GitHubApiOptions? options = null,
        HttpMessageHandler? handler = null)
    {
        ArgumentNullException.ThrowIfNull(tokens);

        _tokens = tokens;
        _options = options ?? new GitHubApiOptions();
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
    }

    /// <inheritdoc />
    public async Task<ReleaseAsset> UploadAsync(
        AssetUploadRequest request,
        IProgress<long>? progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.ReleaseId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.FilePath);

        const string Operation = ReleaseOperations.UploadAsset;

        var fileName = Path.GetFileName(request.FilePath);

        if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(request.FilePath))
        {
            // Nothing is sent: an upload of a file that is not there is a failure the screen can say in
            // one Arabic sentence before any request is made.
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                Operation,
                "The file to upload does not exist on this machine."));
        }

        var length = new FileInfo(request.FilePath).Length;
        var token = await _tokens.GetTokenAsync(ct).ConfigureAwait(false);
        var url = UploadUrl(request, fileName);

        using var file = new FileStream(request.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        using var content = new StreamContent(
            progress is null ? file : new ProgressReadStream(file, progress),
            BufferSize);

        // The length is declared rather than discovered: the API requires it for a binary body, and a
        // chunked upload of a large installer is the shape that gets refused.
        content.Headers.ContentLength = length;
        content.Headers.ContentType = new MediaTypeHeaderValue(AssetContentTypes.For(fileName));

        HttpResponseMessage response;

        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
            GitHubHttp.ApplyApiHeaders(message, token, _options.ApiVersion, _options.UserAgent);

            response = await _http.SendAsync(message, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw new GitHubException(GitHubErrorClassifier.Canceled(Operation));
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
        {
            throw new GitHubException(GitHubErrorClassifier.Transport(exception, Operation), exception);
        }

        using (response)
        {
            string body;

            try
            {
                body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw new GitHubException(GitHubErrorClassifier.Canceled(Operation));
            }

            if (!GitHubHttp.IsSuccess(response.StatusCode))
            {
                throw new GitHubException(GitHubErrorClassifier.Classify(response, body, Operation));
            }

            return Read(body, fileName, Operation);
        }
    }

    /// <summary>
    /// Builds the address GitHub documents for one release's assets, with the name and the label as query
    /// parameters. Both are escaped: an asset name is user data and can hold a space or an ampersand.
    /// </summary>
    private string UploadUrl(AssetUploadRequest request, string fileName)
    {
        var builder = new System.Text.StringBuilder(_options.UploadsBaseUrl.TrimEnd('/'));

        builder.Append("/repos/")
            .Append(Uri.EscapeDataString(request.Owner))
            .Append('/')
            .Append(Uri.EscapeDataString(request.Repository))
            .Append("/releases/")
            .Append(request.ReleaseId.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Append("/assets?name=")
            .Append(Uri.EscapeDataString(fileName));

        if (!string.IsNullOrWhiteSpace(request.Label))
        {
            builder.Append("&label=").Append(Uri.EscapeDataString(request.Label!.Trim()));
        }

        return builder.ToString();
    }

    private static ReleaseAsset Read(string body, string fileName, string operation)
    {
        UploadReply? reply;

        try
        {
            reply = JsonSerializer.Deserialize<UploadReply>(body, Json);
        }
        catch (JsonException exception)
        {
            throw new GitHubException(
                GitHubError.Create(GitHubErrorKind.Unknown, operation, "The upload reply was not the expected shape: " + exception.Message),
                exception);
        }

        if (reply is null)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Unknown,
                operation,
                "GitHub answered the upload with an empty body."));
        }

        // GitHub renames an asset whose name carries a character it does not keep, so the name in the
        // reply is the one that exists and the one the screen shows.
        return new ReleaseAsset(
            string.IsNullOrWhiteSpace(reply.Name) ? fileName : reply.Name!,
            reply.Size,
            reply.DownloadCount,
            reply.Url ?? string.Empty);
    }

    /// <summary>The asset GitHub created, as the upload endpoint answers it.</summary>
    private sealed class UploadReply
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("size")]
        public long Size { get; set; }

        [JsonPropertyName("download_count")]
        public int DownloadCount { get; set; }

        [JsonPropertyName("url")]
        public string? Url { get; set; }
    }
}

/// <summary>
/// The media type sent for an asset, from its extension. GitHub requires a Content-Type on the upload,
/// and a wrong one is a file people download and then cannot open, so the common release formats are
/// named and everything else falls back to the generic binary type.
/// </summary>
public static class AssetContentTypes
{
    /// <summary>The media type for one file name.</summary>
    public static string For(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return "application/octet-stream";
        }

        var name = fileName.ToLowerInvariant();

        if (name.EndsWith(".tar.gz", StringComparison.Ordinal))
        {
            return "application/gzip";
        }

        return Path.GetExtension(name) switch
        {
            ".zip" => "application/zip",
            ".gz" => "application/gzip",
            ".7z" => "application/x-7z-compressed",
            ".rar" => "application/vnd.rar",
            ".exe" => "application/octet-stream",
            ".msi" => "application/x-msi",
            ".msix" => "application/octet-stream",
            ".nupkg" => "application/octet-stream",
            ".pdf" => "application/pdf",
            ".txt" => "text/plain",
            ".md" => "text/markdown",
            ".json" => "application/json",
            ".csv" => "text/csv",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".svg" => "image/svg+xml",
            ".mp4" => "video/mp4",
            _ => "application/octet-stream",
        };
    }
}

/// <summary>
/// A read-only view of a file that counts the bytes as the HTTP stack takes them, which is how an upload
/// reports progress without a second read of the file. Everything but reading is refused: this stream is
/// only ever the body of one request.
/// </summary>
internal sealed class ProgressReadStream : Stream
{
    private readonly Stream _inner;
    private readonly IProgress<long> _progress;
    private long _read;

    /// <summary>Wraps the file stream the uploader opened.</summary>
    public ProgressReadStream(Stream inner, IProgress<long> progress)
    {
        _inner = inner;
        _progress = progress;
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => _inner.Length;

    /// <inheritdoc />
    public override long Position
    {
        get => _read;
        set => throw new NotSupportedException("The upload stream is read once, forward only.");
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = _inner.Read(buffer, offset, count);
        Report(read);
        return read;
    }

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        var read = await _inner.ReadAsync(buffer, ct).ConfigureAwait(false);
        Report(read);
        return read;
    }

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
        ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) =>
        throw new NotSupportedException("The upload stream is read once, forward only.");

    /// <inheritdoc />
    public override void SetLength(long value) =>
        throw new NotSupportedException("The upload stream is read only.");

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("The upload stream is read only.");

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Report(int read)
    {
        if (read <= 0)
        {
            return;
        }

        _read += read;
        _progress.Report(_read);
    }
}
