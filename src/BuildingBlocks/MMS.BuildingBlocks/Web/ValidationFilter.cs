using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MMS.BuildingBlocks;

/// <summary>
/// Chạy FluentValidation cho mọi tham số của action trước khi vào controller.
/// Trả về ProblemDetails cùng định dạng với các lỗi khác (QĐ-05), kèm danh sách
/// lỗi theo từng trường để Frontend gắn vào đúng ô nhập.
/// </summary>
public sealed class ValidationFilter : IAsyncActionFilter
{
    private readonly IServiceProvider _services;

    public ValidationFilter(IServiceProvider services) => _services = services;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var errors = new Dictionary<string, string[]>();

        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null)
            {
                continue;
            }

            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());

            if (_services.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var validationContext = new ValidationContext<object>(argument);
            var result = await validator.ValidateAsync(validationContext, context.HttpContext.RequestAborted);

            if (result.IsValid)
            {
                continue;
            }

            foreach (var group in result.Errors.GroupBy(e => e.PropertyName))
            {
                var key = string.IsNullOrEmpty(group.Key) ? "_" : ToCamelCase(group.Key);

                errors[key] = errors.TryGetValue(key, out var existing)
                    ? [.. existing, .. group.Select(e => e.ErrorMessage)]
                    : group.Select(e => e.ErrorMessage).ToArray();
            }
        }

        if (errors.Count > 0)
        {
            var problem = new ValidationProblemDetails(errors)
            {
                Type     = "https://mms.demo/errors/validation-failed",
                Title    = "Validation failed",
                Status   = StatusCodes.Status400BadRequest,
                Instance = context.HttpContext.Request.Path
            };

            problem.Extensions["code"]    = ErrorCodes.ValidationFailed;
            problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;

            context.Result = new BadRequestObjectResult(problem)
            {
                ContentTypes = { "application/problem+json" }
            };

            return;
        }

        await next();
    }

    private static string ToCamelCase(string value) =>
        string.IsNullOrEmpty(value) || char.IsLower(value[0])
            ? value
            : char.ToLowerInvariant(value[0]) + value[1..];
}
