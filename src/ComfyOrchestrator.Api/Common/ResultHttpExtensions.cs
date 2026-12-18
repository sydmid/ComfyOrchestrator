using ComfyOrchestrator.Application.Common;

namespace ComfyOrchestrator.Api.Common;

public static class ResultHttpExtensions
{
    public static IResult ToHttpResult(this Result result, Func<IResult>? onSuccess = null)
        => result.IsSuccess
            ? (onSuccess is not null ? onSuccess() : Results.NoContent())
            : ToErrorResult(result.Error!);

    public static IResult ToHttpResult<T>(this Result<T> result, Func<T, IResult>? onSuccess = null)
        => result.IsSuccess
            ? (onSuccess is not null ? onSuccess(result.Value) : Results.Ok(result.Value))
            : ToErrorResult(result.Error!);

    public static IResult ToCreatedResult<T>(this Result<T> result, Func<T, string> uriFactory)
        => result.IsSuccess
            ? Results.Created(uriFactory(result.Value), result.Value)
            : ToErrorResult(result.Error!);

    public static IResult ToErrorResult(AppError error) => error.Kind switch
    {
        AppErrorKind.Validation => Results.BadRequest(error.Payload ?? new { error = error.Message }),
        AppErrorKind.NotFound => string.IsNullOrWhiteSpace(error.Message)
            ? Results.NotFound()
            : Results.NotFound(new { error = error.Message }),
        AppErrorKind.Conflict => Results.Conflict(new { error = error.Message }),
        AppErrorKind.Problem => Results.Problem(
            detail: error.Detail ?? error.Message,
            statusCode: StatusCodes.Status400BadRequest,
            title: error.Message),
        AppErrorKind.Unavailable => error.Payload is not null
            ? Results.Json(error.Payload, statusCode: StatusCodes.Status503ServiceUnavailable)
            : Results.StatusCode(StatusCodes.Status503ServiceUnavailable),
        AppErrorKind.Forbidden => Results.StatusCode(StatusCodes.Status403Forbidden),
        _ => Results.Problem(detail: error.Message)
    };
}
