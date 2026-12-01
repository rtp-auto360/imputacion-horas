using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HorasProyecto.Api.Common;

/// <summary>Error de negocio o de acceso con mensaje para el usuario (en español).</summary>
public sealed class ApiException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;

    public static ApiException BadRequest(string message) => new(StatusCodes.Status400BadRequest, message);
    public static ApiException Forbidden(string message) => new(StatusCodes.Status403Forbidden, message);
    public static ApiException NotFound(string message) => new(StatusCodes.Status404NotFound, message);
    public static ApiException Conflict(string message) => new(StatusCodes.Status409Conflict, message);
}

public sealed record ApiError(string Detail);

public sealed class ApiExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not ApiException exception)
        {
            return;
        }

        context.Result = new ObjectResult(new ApiError(exception.Message)) { StatusCode = exception.StatusCode };
        context.ExceptionHandled = true;
    }
}
