namespace AssetHub.Domain.Exceptions;

//Raised when a user attempts to perform an operation they are not authorized to perform. Maps to HTTP 403 Forbidden.
public sealed class ForbiddenOperationException : DomainException
{
    public ForbiddenOperationException(string message) : base(message)
    {
    }

    public override string ErrorCode => "operation_forbidden";
}
