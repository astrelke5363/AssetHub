namespace AssetHub.Contracts.Common;
public static class ApiErrorCodes
{
    public const string ValidationFailed = "validation_failed";
    public const string ResourceNotFound = "resource_not_found";
    public const string BusinessRuleViolation = "business_rule_violation";
    public const string DuplicateResource = "duplicate_resource";
    public const string OperationForbidden = "operation_forbidden";
    public const string ConcurrencyConflict = "concurrency_conflict";
    public const string Unauthenticated = "unauthenticated";
    public const string UnexpectedError = "unexpected_error";
}
