using System.Text.RegularExpressions;

namespace IRI.Maptor.Core.Common.Exceptions;

/// <summary>
/// The server refused a request for a reason of its own: a resource key of the application, with the values for the
/// placeholders of its text. The application's resources hold the text, so the user reads the reason in their language.
/// </summary>
public class ServerRefusedException : DomainException
{
    private static readonly Regex _resourceKey = new Regex("^[A-Za-z][A-Za-z0-9]*(_[A-Za-z0-9]+)+$", RegexOptions.CultureInvariant);

    private readonly string _messageResourceKey;

    private readonly object[]? _parameters;

    public ServerRefusedException(string messageResourceKey, object[]? parameters) : base(messageResourceKey)
    {
        _messageResourceKey = messageResourceKey;
        _parameters = parameters;
    }

    public override string MessageResourceKey => _messageResourceKey;

    public override object[]? MessageResourceParameters => _parameters;

    /// <summary>Null when the server's detail is not a resource key but a plain text.</summary>
    public static ServerRefusedException? TryCreate(string? detail, object[]? parameters) =>
        detail != null && _resourceKey.IsMatch(detail) ? new ServerRefusedException(detail, parameters) : null;
}
