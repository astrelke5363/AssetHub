namespace AssetHub.Domain.Exceptions;

//Uses one message for every failture (AUTH-01)
public sealed class InvalidCredentialsException : DomainException
{
    public InvalidCredentialsException(string message = "Email or password is incorrect.") : base(message)
    {
    }

    public override string ErrorCode => "unauthenticated";
}
