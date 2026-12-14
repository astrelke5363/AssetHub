namespace AssetHub.Domain.Exceptions;

//Raised when a unique constraint is violated, e.g. creating a user with an email that already exists. Maps to HTTP 409 Conflict.
public sealed class DuplicateResourceException : DomainException
{
    public DuplicateResourceException(string entityName, string field, object value) : base($"{entityName} with {field} '{value}' already exists.")
    {
        EntityName = entityName;
        Field = field;
        Value = value;
    }

    public string EntityName { get; }

    public string Field { get; }

    public object Value { get; }

    public override string ErrorCode => "duplicate_resource";
}
