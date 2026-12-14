namespace Fulfillment.Api.Extensions;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Fulfillment.Application.Common.Results;

public static class ResultExtensions
{
    public static IActionResult ToActionResult<T>(this Result<T> result, ControllerBase controller)
        => result.IsSuccess ? controller.Ok(result.Value) : result.Error.ToProblemResult(controller.HttpContext);

    public static IActionResult ToCreatedResult<T>(this Result<T> result, ControllerBase controller)
        => result.IsSuccess
            ? controller.StatusCode(StatusCodes.Status201Created, result.Value)
            : result.Error.ToProblemResult(controller.HttpContext);

    public static IActionResult ToNoContentResult(this Result result, ControllerBase controller)
        => result.IsSuccess ? controller.NoContent() : result.Error.ToProblemResult(controller.HttpContext);

    public static IActionResult ToProblemResult(this Error error, HttpContext httpContext)
    {
        var status = error.StatusCode != 0 ? error.StatusCode : StatusCodes.Status400BadRequest;
        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        var problemDetails = new Dictionary<string, object?>
        {
            ["type"] = GetRfcType(status),
            ["title"] = GetStatusTitle(status),
            ["status"] = status,
            ["errorCode"] = error.Code,
            ["detail"] = error.Message,
            ["traceId"] = traceId,
            ["timestamp"] = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
        };

        if (error.Extensions != null)
        {
            foreach (var (key, value) in error.Extensions)
            {
                problemDetails[key] = value;
            }
        }

        return new ObjectResult(problemDetails)
        {
            StatusCode = status,
            ContentTypes = { "application/problem+json" }
        };
    }

    private static string GetRfcType(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "https://tools.ietf.org/html/rfc9110#section-15.5.1",
        StatusCodes.Status401Unauthorized => "https://tools.ietf.org/html/rfc9110#section-15.5.3",
        StatusCodes.Status403Forbidden => "https://tools.ietf.org/html/rfc9110#section-15.5.4",
        StatusCodes.Status404NotFound => "https://tools.ietf.org/html/rfc9110#section-15.5.5",
        StatusCodes.Status409Conflict => "https://tools.ietf.org/html/rfc9110#section-15.5.10",
        StatusCodes.Status503ServiceUnavailable => "https://tools.ietf.org/html/rfc9110#section-15.6.4",
        _ => "https://tools.ietf.org/html/rfc9110#section-15.6.1"
    };

    private static string GetStatusTitle(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "Business rule violation",
        StatusCodes.Status401Unauthorized => "Unauthorized",
        StatusCodes.Status403Forbidden => "Forbidden",
        StatusCodes.Status404NotFound => "Not found",
        StatusCodes.Status409Conflict => "Conflict",
        StatusCodes.Status503ServiceUnavailable => "Service unavailable",
        _ => "Error"
    };
}
