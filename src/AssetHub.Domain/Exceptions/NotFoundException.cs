namespace AssetHub.Domain.Exceptions;

//Raised when an entity referenced by id does not exist. Maps to HTTP 404
public sealed class NotFoundException : DomainException
{
    public NotFoundException(string entityName, object key) : base($"{entityName} with key '{key}' was not found.")
    {
        EntityName = entityName;
        Key = key;
    }

    public string EntityName { get; }
    public object Key
    {
        get;
    }

    public override string ErrorCode => "resource_not_found";
}
