// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using Microsoft.Extensions.Logging;

namespace Pdnd.Metadata.AspNetCore.Middleware;

/// <summary>
/// Logs a problem that may recur on every request without flooding the log: a warning the first
/// time, debug entries afterwards.
/// </summary>
/// <remarks>Never throws: a failing logger must not turn a fail-soft path into a failed request.</remarks>
internal sealed class ThrottledWarning
{
    private readonly ILogger? _logger;
    private readonly string _message;
    private int _occurrences;

    /// <param name="logger">Destination, or <c>null</c> to log nothing.</param>
    /// <param name="message">Constant message, without placeholders.</param>
    internal ThrottledWarning(ILogger? logger, string message)
    {
        _logger = logger;
        _message = message;
    }

    internal void Report(Exception? exception = null)
    {
        try
        {
            if (Interlocked.Exchange(ref _occurrences, 1) == 0)
                _logger?.LogWarning(exception, _message);
            else if (exception is not null)
                _logger?.LogDebug("{Message} Reason: {Reason}", _message, exception.Message);
        }
        catch
        {
            // See the remarks on the type.
        }
    }
}
