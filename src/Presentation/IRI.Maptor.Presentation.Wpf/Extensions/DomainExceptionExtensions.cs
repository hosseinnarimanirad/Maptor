using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Core.Common.Exceptions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace IRI.Maptor.Extensions;

public static class DomainExceptionExtensions
{
    /// <summary>The exception's message in the current language, with its parameters (if any) put into the placeholders.</summary>
    public static string GetLocalizedMessage(this DomainException exception)
    {
        var message = LocalizationManager.Instance[exception.MessageResourceKey];

        var parameters = exception.MessageResourceParameters;

        if (parameters is null || parameters.Length == 0 || string.IsNullOrEmpty(message))
            return message;

        try
        {
            return string.Format(message, parameters);
        }
        catch (FormatException)
        {
            return message;
        }
    }
}
