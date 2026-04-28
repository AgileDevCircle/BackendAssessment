// GlobalExceptionMiddleware.cs
// ─────────────────────────────────────────────────────────────────────────────
// Security hardening (Task 4 / RISK-07):
//   • ex.Message is NEVER forwarded to the caller — prevents leaking table names,
//     constraint names, or query fragments from DB exceptions.
//   • Safe generic messages are returned per status category.
//   • traceId is included in both the log and the response so support teams can
//     correlate a client-reported traceId with server logs.
//   • Added: HasStarted guard prevents writing a body after streaming has begun.
// ─────────────────────────────────────────────────────────────────────────────
using System.Net;
using System.Text.Json;

namespace BackendAssessment.Middleware;

public sealed class GlobalExceptionMiddleware(
    RequestDelegate next,
    ILogger<GlobalExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            // Log full detail server-side, correlated by traceId.
            logger.LogError(ex,
                "Unhandled exception: {ExceptionType} TraceId={TraceId} Path={Path}",
                ex.GetType().Name,
                context.TraceIdentifier,
                context.Request.Path);

            await WriteErrorResponse(context, ex);
        }
    }

    private static Task WriteErrorResponse(HttpContext context, Exception ex)
    {
        // Do not attempt to write a body if the response has already started streaming.
        if (context.Response.HasStarted)
            return Task.CompletedTask;

        var status = ex switch
        {
            ArgumentException => HttpStatusCode.BadRequest,
            InvalidOperationException => HttpStatusCode.BadRequest,
            HttpRequestException => HttpStatusCode.BadGateway,
            OperationCanceledException => HttpStatusCode.ServiceUnavailable,
            _ => HttpStatusCode.InternalServerError
        };

        context.Response.ContentType = "application/problem+json";
        context.Response.StatusCode = (int)status;

        // SECURITY: ex.Message is intentionally excluded from the response.
        // Use traceId to look up the full error in server logs.
        var problem = new
        {
            title = "Request failed",
            status = (int)status,
            detail = GetSafeDetail(status),
            traceId = context.TraceIdentifier
        };

        return context.Response.WriteAsync(JsonSerializer.Serialize(problem));
    }

    private static string GetSafeDetail(HttpStatusCode code) => code switch
    {
        HttpStatusCode.BadRequest => "The request could not be processed. Verify the input and try again.",
        HttpStatusCode.BadGateway => "An external service dependency is unavailable. Please retry later.",
        HttpStatusCode.ServiceUnavailable => "The request was cancelled or a timeout occurred.",
        _ => "An unexpected error occurred. Contact support with the traceId."
    };
}
