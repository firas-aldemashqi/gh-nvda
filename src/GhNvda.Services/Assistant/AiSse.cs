using System.Runtime.CompilerServices;
using System.Text;

namespace GhNvda.Services.Assistant;

/// <summary>One server-sent event: its name, when the stream gave one, and its data.</summary>
public sealed record AiSseEvent(string? Name, string Data);

/// <summary>
/// The reader for a text/event-stream body. Both providers this build carries answer with server-sent
/// events, so the line handling lives here once instead of in each provider.
/// </summary>
public static class AiSse
{
    /// <summary>Yields one event per blank line, as the format says, until the stream ends.</summary>
    public static async IAsyncEnumerable<AiSseEvent> ReadAsync(Stream stream, [EnumeratorCancellation] CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        string? name = null;
        var data = new StringBuilder();

        while (true)
        {
            var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);

            if (line is null)
            {
                break;
            }

            if (line.Length == 0)
            {
                if (data.Length > 0)
                {
                    yield return new AiSseEvent(name, data.ToString());
                    name = null;
                    data.Clear();
                }

                continue;
            }

            if (line.StartsWith("event:", StringComparison.Ordinal))
            {
                name = line[6..].Trim();
                continue;
            }

            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }

            var value = line[5..];

            if (value.StartsWith(' '))
            {
                value = value[1..];
            }

            if (data.Length > 0)
            {
                data.Append('\n');
            }

            data.Append(value);
        }

        if (data.Length > 0)
        {
            yield return new AiSseEvent(name, data.ToString());
        }
    }
}
