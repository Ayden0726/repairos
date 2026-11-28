using WorkshopOS.Client.Models;

namespace WorkshopOS.Client.Services;

public sealed class QuoteLabourRequiredException : InvalidOperationException
{
    public QuoteLabourRequiredException(string message, string barcode, IReadOnlyList<LabourChoiceDto> choices)
        : base(message)
    {
        Barcode = barcode;
        Choices = choices;
    }

    public string Barcode { get; }
    public IReadOnlyList<LabourChoiceDto> Choices { get; }
}
