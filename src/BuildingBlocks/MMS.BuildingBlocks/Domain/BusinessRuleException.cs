namespace MMS.BuildingBlocks;

/// <summary>Vi phạm quy tắc nghiệp vụ -> HTTP 422.</summary>
public sealed class BusinessRuleException : DomainException
{
    public BusinessRuleException(string code, string message)
        : base(code, message, 422) { }

    public BusinessRuleException(string message)
        : base(ErrorCodes.ValidationFailed, message, 422) { }
}
