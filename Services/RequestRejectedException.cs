namespace DocuBeacon.Api.Services;

/// <summary>
/// The request can't be processed because of its input. The message is safe to
/// show to the caller and is returned with the given HTTP status code.
/// </summary>
public class RequestRejectedException(int statusCode, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public int StatusCode { get; } = statusCode;
}
