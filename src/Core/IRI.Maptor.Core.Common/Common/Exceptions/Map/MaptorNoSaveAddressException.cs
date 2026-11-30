namespace IRI.Maptor.Core.Common.Exceptions;

/// <summary>
/// A layer's changes were to be saved, but its source has no address to send them to (a web layer without a sync
/// address). Nothing was saved and the changes are still pending.
/// </summary>
public class MaptorNoSaveAddressException : DomainException
{
    public MaptorNoSaveAddressException()
    {
    }

    public MaptorNoSaveAddressException(string? technicalMessage) : base(technicalMessage)
    {
    }

    public override string MessageResourceKey => "message_error_noSaveAddress";

    public override ExceptionType ApiExceptionResultType => ExceptionType.BadRequest;
}
