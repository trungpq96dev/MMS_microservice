using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace MMS.BuildingBlocks;

/// <summary>
/// Dịch mọi exception thành ProblemDetails thống nhất (QĐ-05).
/// Lỗi nghiệp vụ mang mã riêng để Frontend hiển thị đúng tiếng Việt;
/// lỗi không lường trước chỉ trả traceId, không lộ chi tiết nội bộ.
/// </summary>
public sealed class ExceptionMiddleware
{
    private const string ProblemTypeBase = "https://mms.demo/errors/";

    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public ExceptionMiddleware(
        RequestDelegate next,
        ILogger<ExceptionMiddleware> logger,
        IHostEnvironment environment)
    {
        _next        = next;
        _logger      = logger;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (DomainException ex)
        {
            _logger.LogInformation(
                "Lỗi nghiệp vụ {Code} tại {Path}: {Message}",
                ex.Code, context.Request.Path, ex.Message);

            await WriteAsync(context, ex.StatusCode, ex.Code, TitleFor(ex.StatusCode), ex.Message, ex.Extensions);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // Client ngắt kết nối: không phải lỗi hệ thống.
            _logger.LogDebug("Request {Path} bị client hủy.", context.Request.Path);
        }
        catch (SqlException ex) when (ex.Number is 50001 or 50002 or 50003)
        {
            // Thủ tục SQL tự ném lỗi nghiệp vụ: 50001 không thấy, 50002 sai trạng thái, 50003 dữ liệu sai.
            var (status, code) = ex.Number switch
            {
                50001 => (404, ErrorCodes.NotFound),
                50002 => (409, ErrorCodes.InvalidStatusTransition),
                _     => (422, ErrorCodes.ValidationFailed)
            };

            await WriteAsync(context, status, code, TitleFor(status), ex.Message, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi không lường trước tại {Path}.", context.Request.Path);

            var detail = _environment.IsDevelopment()
                ? ex.ToString()
                : "An unexpected error occurred. Please try again or contact an administrator.";

            await WriteAsync(context, 500, ErrorCodes.InternalError, "Internal server error", detail, null);
        }
    }

    private static string TitleFor(int statusCode) => statusCode switch
    {
        400 => "Invalid request data",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not found",
        409 => "Data conflict",
        422 => "Business rule violation",
        _   => "Error"
    };

    private static async Task WriteAsync(
        HttpContext context,
        int statusCode,
        string code,
        string title,
        string detail,
        IDictionary<string, object?>? extensions)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        var problem = new ProblemDetails
        {
            Type     = ProblemTypeBase + code.ToLowerInvariant().Replace('_', '-'),
            Title    = title,
            Status   = statusCode,
            Detail   = detail,
            Instance = context.Request.Path
        };

        problem.Extensions["code"]    = code;
        problem.Extensions["traceId"] = context.TraceIdentifier;

        if (extensions is { Count: > 0 })
        {
            foreach (var (key, value) in extensions)
            {
                problem.Extensions[key] = value;
            }
        }

        context.Response.Clear();
        context.Response.StatusCode  = statusCode;
        context.Response.ContentType = "application/problem+json; charset=utf-8";

        await context.Response.WriteAsync(JsonSerializer.Serialize(problem, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }));
    }
}
