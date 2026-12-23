using System.Net;
using System.Net.Http.Headers;
using System.Text;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.Releases;

namespace GhNvda.Services.Actions;

/// <summary>
/// Reads the two Actions logs and brings an artifact down, through the same token, the same headers and
/// the same failure kinds as every other GitHub call.
///
/// How GitHub wants this done, quoted from the job-logs page: "Gets a redirect URL to download a plain
/// text file of logs for a workflow job. This link expires after 1 minute. Look for `Location:` in the
/// response header to find the URL for the download." The artifact page says the same about the archive
/// and adds that the archive format must be `zip`.
///
/// So this class asks the API address, follows the redirect itself instead of letting the HTTP stack
/// follow it, and reads the answer. Three things it does on purpose:
///   the token goes on the first request only. A redirect leaves api.github.com for a storage host, and
///   a token sent there would be a token handed to a party that does not need it;
///   a log is read up to <see cref="MaxLogBytes"/> and no further. A job log can be tens of megabytes,
///   and a window that holds all of it stops answering, so the cut is reported instead of hidden;
///   the artifact is written to a temporary name beside its final name and moved into place only once it
///   has arrived whole, so a broken connection cannot leave a half-file that looks like a download.
/// </summary>
public sealed class GitHubActionDownloader : IActionDownloader
{
    /// <summary>How many redirects one request may follow before it is called a failure.</summary>
    private const int MaxRedirects = 5;

    /// <summary>The chunk size read from the network and written to disk.</summary>
    private const int BufferSize = 64 * 1024;

    /// <summary>The suffix a download carries while it is still arriving.</summary>
    private const string PartSuffix = ".part";

    /// <summary>
    /// The most text one log may put in a pane: 256 KB, which is thousands of lines. Past that the log is
    /// cut and the screen says so, because a reader who cannot see the end cannot tell that it stops.
    /// </summary>
    public const int MaxLogBytes = 256 * 1024;

    private readonly IAccessTokenProvider _tokens;
    private readonly GitHubApiOptions _options;
    private readonly HttpClient _http;
    private readonly string _root;

    /// <summary>
    /// Creates the downloader. <paramref name="handler"/> is what makes it testable without a network, and
    /// <paramref name="downloadRoot"/> is the folder every artifact lands under.
    /// </summary>
    public GitHubActionDownloader(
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
    public async Task<ActionLogResult> ReadLogAsync(ActionLogRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        const string Operation = ActionOperations.Log;

        var path = LogPath(request);
        var token = await _tokens.GetTokenAsync(ct).ConfigureAwait(false);

        using var response = await OpenAsync(path, token, Operation, ct).ConfigureAwait(false);
        using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);

        // The body is read into memory only up to the limit. One byte past it is enough to know there was
        // more, which is what turns "the log is longer than this app reads" into a fact rather than a guess.
        var buffer = new byte[BufferSize];
        using var collected = new MemoryStream();

        var truncated = false;

        while (true)
        {
            var read = await source.ReadAsync(buffer, ct).ConfigureAwait(false);

            if (read <= 0)
            {
                break;
            }

            var room = MaxLogBytes - (int)collected.Length;

            if (read > room)
            {
                collected.Write(buffer, 0, room);
                truncated = true;
                break;
            }

            collected.Write(buffer, 0, read);
        }

        var bytes = collected.ToArray();
        var text = Encoding.UTF8.GetString(bytes);

        if (text.Length > 0 && text[0] == '\uFEFF')
        {
            text = text[1..];
        }

        return new ActionLogResult(NormaliseLineBreaks(text), truncated, bytes.LongLength);
    }

    /// <inheritdoc />
    public async Task<ActionFileResult> DownloadArtifactAsync(
        ActionArtifactRequest request,
        IProgress<long>? progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Artifact);

        const string Operation = ActionOperations.ArtifactDownload;

        var folder = Path.Combine(_root, DownloadPaths.FolderName(request.Owner, request.Repository));

        var written = 0L;
        string? part = null;

        try
        {
            // Creating the folder is inside the guarded block: a folder that cannot be written to is a
            // download that failed, not an exception for the window to crash on.
            Directory.CreateDirectory(folder);

            var target = DownloadPaths.UniqueFile(folder, FileNameOf(request.Artifact));
            part = target + PartSuffix;

            var token = await _tokens.GetTokenAsync(ct).ConfigureAwait(false);

            using var response = await OpenAsync(ArtifactPath(request), token, Operation, ct).ConfigureAwait(false);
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

            // The size GitHub reports for an artifact describes the artifact, not the zip the API streams,
            // so the bytes that arrived are recorded instead of being compared with it: a correct download
            // must never be thrown away over a number that measures something else.
            File.Move(part, target, overwrite: false);
            return new ActionFileResult(target, written);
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
    /// The address of one log: the whole job, or one step of it when the request names a step.
    /// </summary>
    private static string LogPath(ActionLogRequest request)
    {
        var path = "repos/" + Uri.EscapeDataString(request.Owner)
            + "/" + Uri.EscapeDataString(request.Repository)
            + "/actions/jobs/" + request.JobId.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "/logs";

        if (request.StepNumber is not { } step)
        {
            return path;
        }

        // The step is addressed inside the job's own address, with the step's number, which is the number
        // the job's steps array carries and the screen shows.
        return "repos/" + Uri.EscapeDataString(request.Owner)
            + "/" + Uri.EscapeDataString(request.Repository)
            + "/actions/jobs/" + request.JobId.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "/steps/" + step.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "/logs";
    }

    /// <summary>The address of one artifact archive. The format must be <c>zip</c>, which is the only one
    /// GitHub documents.</summary>
    private static string ArtifactPath(ActionArtifactRequest request) =>
        "repos/" + Uri.EscapeDataString(request.Owner)
        + "/" + Uri.EscapeDataString(request.Repository)
        + "/actions/artifacts/" + request.Artifact.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)
        + "/zip";

    /// <summary>
    /// The name an artifact is saved as: the artifact's own name with <c>.zip</c> on the end, which is
    /// what GitHub's archive is. The name is user data and goes through the same sanitiser a release file
    /// does, so a name a file system refuses cannot break the save.
    /// </summary>
    private static string FileNameOf(WorkflowArtifact artifact)
    {
        var name = DownloadPaths.Safe(artifact.Name);

        return name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? name : name + ".zip";
    }

    /// <summary>
    /// Asks for one of the three addresses, following the redirect GitHub answers with. The token is
    /// attached to the first request only; anything after a redirect goes to a storage host and needs no
    /// credential.
    /// </summary>
    private async Task<HttpResponseMessage> OpenAsync(string path, string token, string operation, CancellationToken ct)
    {
        var current = new Uri(new Uri(_options.ApiBaseUrl), path).ToString();

        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(GitHubEndpoints.RestAccept));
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
                // OperationCanceledException so the screen can say the read was cancelled instead of
                // opening an error dialog over a button the user pressed on purpose.
                throw;
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
            {
                throw new GitHubException(GitHubErrorClassifier.Transport(exception, operation), exception);
            }

            if (IsRedirect(response.StatusCode))
            {
                var location = response.Headers.Location;
                response.Dispose();

                if (location is null)
                {
                    throw new GitHubException(GitHubError.Create(
                        GitHubErrorKind.Unknown,
                        operation,
                        "GitHub answered with a redirect and no location."));
                }

                current = new Uri(new Uri(current), location).ToString();
                continue;
            }

            if (response.IsSuccessStatusCode)
            {
                return response;
            }

            // 410 Gone is what the artifact endpoint answers for an artifact whose life has ended. It is
            // reported as NotFound, which is the sentence the app already has for "it is not there".
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var status = response.StatusCode;
            var error = status == HttpStatusCode.Gone
                ? GitHubError.Create(GitHubErrorKind.NotFound, operation, "GitHub reports the artifact as gone (410).")
                : GitHubErrorClassifier.Classify(response, body, operation);

            response.Dispose();
            throw new GitHubException(error);
        }

        throw new GitHubException(GitHubError.Create(
            GitHubErrorKind.Unknown,
            operation,
            "The request was redirected more than " + MaxRedirects + " times."));
    }

    private static bool IsRedirect(HttpStatusCode status) =>
        status is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Found
            or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;

    /// <summary>GitHub's logs arrive with a Latin line feed; the pane and the reader expect the Windows one.</summary>
    private static string NormaliseLineBreaks(string text) =>
        text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", Environment.NewLine);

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
