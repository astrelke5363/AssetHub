namespace AssetHub.Domain.Exceptions;

//Raised when a reqeust is well-formed but violates a business rule. Maps to HTTP 409 Conflict.
public sealed class BusinessRuleViolationException : DomainException
{
    public BusinessRuleViolationException(string rule, string message) : base(message)
    {
        Rule = rule;
    }

    //Short identifier for the rule that was broken, e.g. "asset.dispose.still_assigned"
    public string Rule { get; }

    public override string ErrorCode => "business_rule_violation";  
}
