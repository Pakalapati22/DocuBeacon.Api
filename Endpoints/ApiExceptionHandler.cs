using DocuBeacon.Api.Options;
using DocuBeacon.Api.Services;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.Options;
using OllamaSharp.Models.Exceptions;

namespace DocuBeacon.Api.Endpoints;

/// <summary>Turns known failures into problem+json responses with a status code and a message people can act on.</summary>
public class ApiExceptionHandler(
    IProblemDetailsService problemDetails,
    IOptions<OllamaOptions> ollama,
    ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
        {
            return true; // The client has gone, so nobody reads the response.
        }

        var (status, detail) = Describe(exception);
        if (status is null)
        {
            return false;
        }

        if (status >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Ollama request failed");
        }
        else
        {
            logger.LogInformation("Request rejected with status {Status}: {Reason}", status, exception.Message);
        }

        context.Response.StatusCode = status.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = { Status = status, Detail = detail },
        });
    }

    private (int? Status, string? Detail) Describe(Exception exception) => exception switch
    {
        RequestRejectedException e => (e.StatusCode, e.Message),
        BadHttpRequestException e => (e.StatusCode, e.Message),
        HttpRequestException { StatusCode: null } => (StatusCodes.Status503ServiceUnavailable,
            $"Can't reach Ollama at {ollama.Value.Endpoint}. Start it with \"ollama serve\" and try again."),
        HttpRequestException or OllamaException => (StatusCodes.Status502BadGateway,
            "Ollama returned an error. Check that both models are installed: "
            + $"\"ollama pull {ollama.Value.ChatModel}\" and \"ollama pull {ollama.Value.EmbeddingModel}\"."),
        OperationCanceledException => (StatusCodes.Status504GatewayTimeout,
            $"Ollama did not answer within {ollama.Value.TimeoutSeconds} seconds."),
        _ => (null, null),
    };
}
