using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using WeCan.Application.Failures;

namespace WeCan.Api.Common;

/// <summary>
/// Turns every unhandled exception into one Problem Details response and one log entry.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>A request the client cancelled gets status 499, no body and a Debug entry, since nobody is waiting for an
/// answer. The exception handler middleware already treats an aborted request this way before calling handlers; the
/// handler applies the same rule in case it is reached anyway.</item>
/// <item>A temporary dependency failure, as recognized by an <see cref="IFailureClassifier"/>, or a server-side
/// timeout returns 503 <c>service_unavailable</c> with <c>Retry-After</c>. The response does not claim the work was
/// undone, since a failure during commit leaves the outcome unknown. Clients repeat only what is safe to repeat:
/// reads, sends with the same Idempotency-Key, and steps whose single-use credential makes a second attempt harmless.
/// The server itself never retries.</item>
/// <item>Anything else returns 500 <c>server_error</c>.</item>
/// </list>
/// Responses carry only the status, the code and the trace ID. Logs carry exception types, stack traces, the route
/// template and a fixed diagnostic code, never exception messages, request values or headers, because a message can
/// quote personal data. The exception handler middleware's own logging is turned off in Program, so each failure is
/// logged exactly once.
/// </remarks>
internal sealed partial class GlobalExceptionHandler(IEnumerable<IFailureClassifier> classifiers,
    IProblemDetailsService problems, ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    /// <summary>The Problem Details code for a temporary failure.</summary>
    internal const string UnavailableCode = "service_unavailable";

    /// <summary>Status reported for a request the client abandoned, following the common proxy convention.</summary>
    internal const int ClientClosedRequest = 499;

    /// <summary>Seconds a client is asked to wait before sending the same request again.</summary>
    internal static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(5);

    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);
        // The middleware clears the endpoint before calling handlers; the feature keeps the one that failed. The
        // route template is logged rather than the path, which could carry a value.
        var endpoint = httpContext.Features.Get<IExceptionHandlerFeature>()?.Endpoint ?? httpContext.GetEndpoint();
        var route = (endpoint as RouteEndpoint)?.RoutePattern.RawText ?? "unmatched";
        var traceId = httpContext.TraceIdentifier;

        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            LogClientCancelled(logger, httpContext.Request.Method, route, traceId);
            httpContext.Response.StatusCode = ClientClosedRequest;
            return true;
        }

        var classification = Classify(exception);
        var types = TypeChain(exception);
        switch (classification.Kind)
        {
            case FailureKind.Unavailable:
                LogUnavailable(logger, types, classification.DiagnosticCode, httpContext.Request.Method, route, traceId);
                break;
            case FailureKind.TimedOut:
                LogTimedOut(logger, types, classification.DiagnosticCode, httpContext.Request.Method, route, traceId);
                break;
            default:
                LogUnexpected(logger, types, classification.DiagnosticCode, httpContext.Request.Method, route, traceId,
                    StackTraces(exception));
                break;
        }

        var temporary = classification.Kind is not FailureKind.Unexpected;
        httpContext.Response.StatusCode = temporary
            ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status500InternalServerError;
        var problem = new ProblemDetails { Status = httpContext.Response.StatusCode };
        if (temporary)
        {
            httpContext.Response.Headers.RetryAfter = RetryAfter.TotalSeconds.ToString(CultureInfo.InvariantCulture);
            problem.Extensions["code"] = UnavailableCode;
        }

        // The exception is deliberately not passed on, so no writer can add its message to the response.
        await problems.WriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem });
        return true;
    }

    private FailureClassification Classify(Exception exception)
    {
        foreach (var classifier in classifiers)
        {
            if (classifier.Classify(exception) is { } classification)
            {
                return classification;
            }
        }

        // The request was not cancelled, so a cancellation or timeout came from a server-side time limit.
        return exception is OperationCanceledException or TimeoutException
            ? new FailureClassification(FailureKind.TimedOut, "timeout")
            : new FailureClassification(FailureKind.Unexpected);
    }

    // "InvalidOperationException > NpgsqlException > SocketException": types only, outermost first.
    private static string TypeChain(Exception exception)
    {
        var names = new List<string>();
        for (Exception? current = exception; current is not null && names.Count < 8; current = current.InnerException)
        {
            names.Add(current.GetType().FullName ?? current.GetType().Name);
        }

        return string.Join(" > ", names);
    }

    // Stack traces hold method names and line numbers only, unlike Exception.ToString, which includes messages.
    private static string StackTraces(Exception exception)
    {
        var text = new StringBuilder();
        var depth = 0;
        for (Exception? current = exception; current is not null && depth < 8; current = current.InnerException, depth++)
        {
            text.Append("--- ").AppendLine(current.GetType().FullName).AppendLine(current.StackTrace);
        }

        return text.ToString();
    }

    [LoggerMessage(Level = LogLevel.Debug,
        Message = "Request {Method} {Route} was cancelled by the client (trace {TraceId}).")]
    private static partial void LogClientCancelled(ILogger logger, string method, string route, string traceId);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Dependency unavailable during {Method} {Route}: {ExceptionTypes} ({DiagnosticCode}, trace {TraceId}).")]
    private static partial void LogUnavailable(ILogger logger, string exceptionTypes, string? diagnosticCode,
        string method, string route, string traceId);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Server-side timeout during {Method} {Route}: {ExceptionTypes} ({DiagnosticCode}, trace {TraceId}).")]
    private static partial void LogTimedOut(ILogger logger, string exceptionTypes, string? diagnosticCode,
        string method, string route, string traceId);

    [LoggerMessage(Level = LogLevel.Error,
        Message = "Unhandled failure during {Method} {Route}: {ExceptionTypes} ({DiagnosticCode}, trace {TraceId}).\n{StackTraces}")]
    private static partial void LogUnexpected(ILogger logger, string exceptionTypes, string? diagnosticCode,
        string method, string route, string traceId, string stackTraces);
}
