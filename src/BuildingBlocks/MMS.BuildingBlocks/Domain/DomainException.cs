namespace MMS.BuildingBlocks;

/// <summary>
/// Gốc của mọi lỗi nghiệp vụ. ExceptionMiddleware dịch sang ProblemDetails.
/// </summary>
public abstract class DomainException : Exception
{
    protected DomainException(string code, string message, int statusCode)
        : base(message)
    {
        Code       = code;
        StatusCode = statusCode;
    }

    /// <summary>Mã lỗi nghiệp vụ, xem <see cref="Common.ErrorCodes"/>.</summary>
    public string Code { get; }

    /// <summary>HTTP status tương ứng.</summary>
    public int StatusCode { get; }

    /// <summary>Dữ liệu phụ đưa vào ProblemDetails.extensions (ví dụ remaining/required).</summary>
    public IDictionary<string, object?> Extensions { get; } = new Dictionary<string, object?>();

    public DomainException With(string key, object? value)
    {
        Extensions[key] = value;
        return this;
    }
}
