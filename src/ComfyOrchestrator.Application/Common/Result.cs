namespace ComfyOrchestrator.Application.Common;

public enum AppErrorKind
{
    Validation,
    NotFound,
    Conflict,
    Problem,
    Unavailable,
    Forbidden
}

public sealed record AppError(
    AppErrorKind Kind,
    string Message,
    string? Detail = null,
    object? Payload = null);

public class Result
{
    protected Result(bool isSuccess, AppError? error)
    {
        IsSuccess = isSuccess;
        Error = error;
    }

    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public AppError? Error { get; }

    public static Result Ok() => new(true, null);
    public static Result Fail(AppError error) => new(false, error);
    public static Result NotFound(string message, string? detail = null) => Fail(new(AppErrorKind.NotFound, message, detail));
    public static Result Validation(string message, string? detail = null, object? payload = null) => Fail(new(AppErrorKind.Validation, message, detail, payload));
    public static Result Conflict(string message, string? detail = null) => Fail(new(AppErrorKind.Conflict, message, detail));
    public static Result Problem(string message, string? detail = null) => Fail(new(AppErrorKind.Problem, message, detail));
    public static Result Unavailable(string message, string? detail = null) => Fail(new(AppErrorKind.Unavailable, message, detail));
}

public sealed class Result<T> : Result
{
    private readonly T? _value;

    private Result(bool isSuccess, T? value, AppError? error)
        : base(isSuccess, error)
    {
        _value = value;
    }

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"Cannot access Value on a failed Result: {Error?.Message}");

    public static Result<T> Ok(T value) => new(true, value, null);
    public new static Result<T> Fail(AppError error) => new(false, default, error);
    public new static Result<T> NotFound(string message, string? detail = null) => Fail(new(AppErrorKind.NotFound, message, detail));
    public new static Result<T> Validation(string message, string? detail = null, object? payload = null) => Fail(new(AppErrorKind.Validation, message, detail, payload));
    public new static Result<T> Conflict(string message, string? detail = null) => Fail(new(AppErrorKind.Conflict, message, detail));
    public new static Result<T> Problem(string message, string? detail = null) => Fail(new(AppErrorKind.Problem, message, detail));
    public new static Result<T> Unavailable(string message, string? detail = null) => Fail(new(AppErrorKind.Unavailable, message, detail));
}
