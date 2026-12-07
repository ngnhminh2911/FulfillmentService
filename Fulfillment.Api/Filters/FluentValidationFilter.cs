namespace Fulfillment.Api.Filters;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

/// <summary>
/// Runs registered FluentValidation validators once at the API boundary before entering controller actions.
/// </summary>
public sealed class FluentValidationFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        foreach (var arg in context.ActionArguments.Values)
        {
            if (arg is null)
            {
                continue;
            }

            var validatorType = typeof(IValidator<>).MakeGenericType(arg.GetType());
            if (context.HttpContext.RequestServices.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var validationContext = new ValidationContext<object>(arg);
            var result = await validator.ValidateAsync(validationContext, context.HttpContext.RequestAborted);
            if (!result.IsValid)
            {
                var errors = result.Errors
                    .GroupBy(e => string.IsNullOrWhiteSpace(e.PropertyName) ? "request" : e.PropertyName)
                    .ToDictionary(
                        g => g.Key,
                        g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

                var firstCustomCode = result.Errors
                    .Select(e => e.ErrorCode)
                    .FirstOrDefault(c => !string.IsNullOrWhiteSpace(c) && !c.EndsWith("Validator", StringComparison.Ordinal));

                var detail = string.Join(" ", result.Errors.Select(e => e.ErrorMessage).Distinct());
                var traceId = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;

                var problem = new
                {
                    type = "https://tools.ietf.org/html/rfc9110#section-15.5.1",
                    title = "One or more validation errors occurred.",
                    status = StatusCodes.Status400BadRequest,
                    errorCode = firstCustomCode ?? "VAL_INVALID_INPUT",
                    detail,
                    errors,
                    traceId,
                    timestamp = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
                };

                context.Result = new ObjectResult(problem)
                {
                    StatusCode = StatusCodes.Status400BadRequest,
                    ContentTypes = { "application/problem+json" }
                };
                return;
            }
        }

        await next();
    }
}
