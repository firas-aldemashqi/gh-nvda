using System.Net;
using System.Net.Http.Headers;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;

namespace GhNvda.Services.Releases;

/// <summary>
/// Brings a release file down through the same token, the same headers and the same failure kinds as
/// every other GitHub call.
///
/// How GitHub wants this done, quoted from the release-assets page: "To download the asset's binary
/// content: ... set the Accept header of the request to application/octet-stream. The API will either
/// redirect the client to the location, or stream it directly if possible. API clients should handle
/// both a 200 or 302 response."
/// https://docs.github.com/en/rest/releases/assets#get-a-release-asset
///
/// So this class asks the API address for the file, follows a redirect itself instead of letting the
/// HTTP stack follow it, and streams the answer to disk in chunks, reporting bytes as they land.
///
/// Two things it does on purpose:
///   the token goes on the first request only. A redirect leaves api.github.com for a storage host, and
///   a token sent there would be a token handed to a party that does not need it.
///   the file is written to a temporary name beside its final name and moved into place only after the
///   byte count matches what GitHub said the file weighs, so a broken connection cannot leave a
///   half-file that looks like a download.
/// </summary>
public sealed class GitHubAssetDownloader : IAssetDownloader
{
    /// <summary>How many redirects one download may follow before it is called a failure.</summary>
    private const int MaxRedirects = 5;

    /// <summary>The chunk size read from the network and written to disk.</summary>
    private const int BufferSize = 64 * 1024;

    /// <summary>The suffix a download carries while it is still arriving.</summary>
    private const string PartSuffix = ".part";

    private readonly IAccessTokenProvider _tokens;
    private readonly GitHubApiOptions _options;
    private readonly HttpClient _http;
    private readonly string _root;

    /// <summary>
    /// Creates the downloader. <paramref name="handler"/> is what makes it testable without a network,
    /// and <paramref name="downloadRoot"/> is the folder every download lands under.
    /// </summary>
    public GitHubAssetDownloader(
        IAccessTokenProvider tokens,
        string downloadRoot,
        GitHubApiOptions? options = null,
        HttpMessageHandler? handler = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(downloadRoot);

        _tokens = tokens;
        _root = downloadRoot;
        _options = options ?? new GitHubApiOptions();
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
    }

    /// <inheritdoc />
    public async Task<AssetDownloadResult> DownloadAsync(
        AssetDownloadRequest request,
        IProgress<long>? progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Asset);

        const string Operation = ReleaseOperations.Download;

        if (string.IsNullOrWhiteSpace(request.Asset.ApiUrl))
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Unknown,
                Operation,
                "GitHub reported no download address for this asset."));
        }

        var token = await _tokens.GetTokenAsync(ct).ConfigureAwait(false);

        var folder = Path.Combine(_root, DownloadPaths.FolderName(request.Owner, request.Repository));

        var written = 0L;
        string? part = null;

        try
        {
            // Creating the folder is inside the guarded block: a folder that cannot be written to is a
            // download that failed, not an exception for the window to crash on.
            Directory.CreateDirectory(folder);

            var target = DownloadPaths.UniqueFile(folder, request.Asset.Name);
            part = target + PartSuffix;

            using var response = await OpenAsync(request.Asset.ApiUrl, token, ct).ConfigureAwait(false);
            using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using (var file = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, useAsync: true))
            {
                var buffer = new byte[BufferSize];

                while (true)
                {
                    var read = await source.ReadAsync(buffer, ct).ConfigureAwait(false);

                    if (read <= 0)
                    {
                        break;
                    }

                    await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    written += read;
                    progress?.Report(written);
                }
            }

            if (request.Asset.SizeInBytes > 0 && written != request.Asset.SizeInBytes)
            {
                // A short file is not a download: it is a broken transfer that would look finished.
                throw new GitHubException(GitHubError.Create(
                    GitHubErrorKind.Unknown,
                    Operation,
                    "The file arrived with " + written + " bytes, and GitHub reports " + request.Asset.SizeInBytes + "."));
            }

            File.Move(part, target, overwrite: false);
            return new AssetDownloadResult(target, written);
        }
        catch (OperationCanceledException)
        {
            TryDelete(part);
            throw;
        }
        catch (GitHubException)
        {
            TryDelete(part);
            throw;
        }
        catch (Exception exception)
        {
            // A disk that is full, a folder the account cannot write, a file locked by another program:
            // none of them is a GitHub failure, and none of them may escape as a raw exception, because
            // the caller is a click handler and an unhandled one closes the window.
            TryDelete(part);

            throw new GitHubException(
                new GitHubError(GitHubErrorKind.Unknown, Operation, null, null, exception.Message),
                exception);
        }
    }

    /// <summary>
    /// Asks for the file, following the redirect GitHub answers with. The token is attached to the first
    /// request only; anything after a redirect goes to a storage host and needs no credential.
    /// </summary>
    private async Task<HttpResponseMessage> OpenAsync(string url, string token, CancellationToken ct)
    {
        const string Operation = ReleaseOperations.Download;

        var current = url;

        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));
            request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", _options.ApiVersion);
            request.Headers.TryAddWithoutValidation("User-Agent", _options.UserAgent);

            if (hop == 0 && !string.IsNullOrEmpty(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            HttpResponseMessage response;

            try
            {
                response = await _http
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // A cancellation is the user's own doing, not a failure: it stays an
                // OperationCanceledException so the screen can say the download was cancelled instead of
                // opening an error dialog over a button the user pressed on purpose.
                throw;
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
            {
                throw new GitHubException(GitHubErrorClassifier.Transport(exception, Operation), exception);
            }

            if (IsRedirect(response.StatusCode))
            {
                var location = response.Headers.Location;
                response.Dispose();

                if (location is null)
                {
                    throw new GitHubException(GitHubError.Create(
                        GitHubErrorKind.Unknown,
                        Operation,
                        "GitHub answered with a redirect and no location."));
                }

                current = new Uri(new Uri(current), location).ToString();
                continue;
            }

            if (response.IsSuccessStatusCode)
            {
                return response;
            }

            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var error = GitHubErrorClassifier.Classify(response, body, Operation);
            response.Dispose();
            throw new GitHubException(error);
        }

        throw new GitHubException(GitHubError.Create(
            GitHubErrorKind.Unknown,
            Operation,
            "The download was redirected more than " + MaxRedirects + " times."));
    }

    private static bool IsRedirect(HttpStatusCode status) =>
        status is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Found
            or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;

    private static void TryDelete(string? path)
    {
        if (path is null)
        {
            return;
        }

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // A leftover temporary file is not worth turning a reported failure into a different one.
        }
        catch (UnauthorizedAccessException)
        {
            // Same: the download already failed and that is what the user is told.
        }
    }
}
