namespace Pantheon.Platform;

/// <summary>A refusal the client can act on: an HTTP status and a snake_case code, sent as {"error": code}.</summary>
public sealed class ApiError : Exception
{
    public int Status { get; }
    public string Code { get; }
    public ApiError(int status, string code) : base(code) { Status = status; Code = code; }
}
