namespace IRI.Maptor.Core.Common.Exceptions;

/// <summary>
/// The PMTiles archive holds vector tiles (MVT); only archives of pictures can be shown as a layer yet.
/// </summary>
public class MaptorVectorPmTilesNotSupportedException : DomainException
{
    public MaptorVectorPmTilesNotSupportedException(string? technicalMessage = null) : base(technicalMessage)
    {
    }

    public override string MessageResourceKey => "message_error_vectorPmTilesNotSupported";

    public override ExceptionType ApiExceptionResultType => ExceptionType.BadRequest;
}
