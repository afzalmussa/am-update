using System.Text.Json;
using System.Text.Json.Serialization;
using AMUpdate.Core.Logging;

namespace AMUpdate.Core.DriverInstalls;

/// <summary>
/// The window and the part that installs drivers are two copies of AM Update: the window runs as the person, and the
/// other one runs with administrator permission just for the installing. They send each other one line at a time.
/// </summary>
internal sealed record HelperLine
{
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>From the window: what to install. Always the first line.</summary>
    public IReadOnlyList<DriverRequest>? Wanted { get; init; }

    /// <summary>From the window: the answer to a question.</summary>
    public bool? Answer { get; init; }

    /// <summary>From the window: don't start another one.</summary>
    public bool? Stop { get; init; }

    public DriverProgress? Progress { get; init; }

    public DriverQuestion? Question { get; init; }

    /// <summary>The terms with a question, or the words of a log line.</summary>
    public string? Text { get; init; }

    public LogLevel? Log { get; init; }

    /// <summary>How it all went. Always the last line.</summary>
    public DriverRun? Done { get; init; }

    public string Write() => JsonSerializer.Serialize(this, Options);

    /// <returns>Null if it isn't a line either side would send.</returns>
    public static HelperLine? Read(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<HelperLine>(line, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

internal sealed class HelperStream(Stream stream) : IDisposable
{
    private readonly StreamReader _reader = new(stream, leaveOpen: true);
    private readonly StreamWriter _writer = new(stream, leaveOpen: true) { AutoFlush = true };
    private readonly Lock _writing = new();

    /// <returns>Null when the other side has gone.</returns>
    public async Task<HelperLine?> ReadAsync()
    {
        try
        {
            while (await _reader.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                if (HelperLine.Read(line) is { } read)
                {
                    return read;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // The other side closed. The same as reaching the end.
        }

        return null;
    }

    public void Write(HelperLine line)
    {
        try
        {
            lock (_writing)
            {
                _writer.WriteLine(line.Write());
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // Nobody's listening any more. A driver being installed still has to finish.
        }
    }

    public void Dispose() => _reader.Dispose();
}

/// <summary>The end that installs. Everything it logs goes to the window, so there's only one log.</summary>
public sealed class HelperEnd : IDriverTalk, IAppLog
{
    private readonly HelperStream _stream;
    private TaskCompletionSource<bool>? _answer;

    private HelperEnd(Stream stream) => _stream = new HelperStream(stream);

    public string LogDirectory => "";

    public string CurrentLogFile => "";

    /// <summary>Reads what's wanted, runs it and says how it went.</summary>
    /// <param name="install">Given this end to talk through and log to.</param>
    public static async Task RunAsync(Stream stream, Func<HelperEnd, IReadOnlyList<DriverRequest>, CancellationToken, Task<DriverRun>> install)
    {
        var end = new HelperEnd(stream);
        using var _ = end._stream;
        if ((await end._stream.ReadAsync().ConfigureAwait(false))?.Wanted is not { Count: > 0 } asked)
        {
            return;
        }

        using var stop = new CancellationTokenSource();
        var listening = end.ListenAsync(stop);
        var wanted = asked.DistinctBy(w => w.Id).ToList();
        DriverRun run;
        try
        {
            run = await install(end, wanted, stop.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            end.Error("Installing drivers didn't finish.", ex);
            run = DriverRun.All(wanted, DriverOutcome.Failed);
        }

        end._stream.Write(new HelperLine { Done = run });

        // Leave once the window has read the last line and closed its end.
        await Task.WhenAny(listening, Task.Delay(TimeSpan.FromSeconds(10))).ConfigureAwait(false);
    }

    public void Report(DriverProgress progress) => _stream.Write(new HelperLine { Progress = progress });

    public Task<bool> AskAsync(DriverQuestion question, string? detail = null)
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _answer, answer);
        if (Volatile.Read(ref _hasGone))
        {
            return Task.FromResult(false);
        }

        _stream.Write(new HelperLine { Question = question, Text = detail });
        return answer.Task;
    }

    public void Write(LogLevel level, string message, Exception? exception = null) =>
        _stream.Write(new HelperLine { Log = level, Text = exception is null ? message : $"{message} {exception}" });

    private bool _hasGone;

    private async Task ListenAsync(CancellationTokenSource stop)
    {
        while (await _stream.ReadAsync().ConfigureAwait(false) is { } line)
        {
            if (line.Stop is true)
            {
                await stop.CancelAsync().ConfigureAwait(false);
            }

            if (line.Answer is { } answer)
            {
                Volatile.Read(ref _answer)?.TrySetResult(answer);
            }
        }

        // The window closed. Finish the driver being installed, start nothing else and take silence as a no.
        Volatile.Write(ref _hasGone, true);
        try
        {
            await stop.CancelAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // Already finished.
        }

        Volatile.Read(ref _answer)?.TrySetResult(false);
    }
}

/// <summary>The window's end.</summary>
public static class WindowEnd
{
    /// <returns>How it went. Drivers with no answer are marked as having lost touch.</returns>
    public static async Task<DriverRun> RunAsync(Stream stream, IReadOnlyList<DriverRequest> wanted, IDriverTalk talk, IAppLog log, CancellationToken stop = default)
    {
        using var lines = new HelperStream(stream);
        lines.Write(new HelperLine { Wanted = wanted });
        using var _ = stop.Register(() => lines.Write(new HelperLine { Stop = true }));
        while (await lines.ReadAsync().ConfigureAwait(false) is { } line)
        {
            switch (line)
            {
                case { Log: { } level }:
                    log.Write(level, "Installing: " + line.Text);
                    break;
                case { Progress: { } progress }:
                    talk.Report(progress);
                    break;
                case { Question: { } question }:
                    lines.Write(new HelperLine { Answer = await talk.AskAsync(question, line.Text).ConfigureAwait(false) });
                    break;
                case { Done: { } done }:
                    return done;
            }
        }

        log.Error("The part that installs drivers closed before saying how it went.");
        return DriverRun.All(wanted, DriverOutcome.LostTouch);
    }
}
