namespace TooGoodToGo.Partners.Application;

/// <summary>An expected failure, sent to the client as a problem response with a stable "code".</summary>
public sealed record Error(int Status, string Code, string Detail)
{
    public static Error Invalid(string code, string detail) => new(400, code, detail);
    public static Error Forbidden(string code, string detail) => new(403, code, detail);
    public static Error NotFound(string code, string detail) => new(404, code, detail);
    public static Error Conflict(string code, string detail) => new(409, code, detail);
}

/// <summary>Either a value or an <see cref="Error"/>; services return it instead of throwing for expected cases.</summary>
public sealed class Result<T>
{
    private Result(T? value, Error? error) { Value = value; Error = error; }

    public T? Value { get; }
    public Error? Error { get; }
    public bool IsOk => Error is null;

    public static implicit operator Result<T>(T value) => new(value, null);
    public static implicit operator Result<T>(Error error) => new(default, error);
}

/// <summary>Value of a <see cref="Result{T}"/> that carries nothing.</summary>
public readonly record struct Done;

internal static class Text
{
    public static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
