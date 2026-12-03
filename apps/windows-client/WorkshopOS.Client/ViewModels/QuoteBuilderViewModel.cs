using WorkshopOS.Client.Services;

namespace WorkshopOS.Client.ViewModels;

/// <summary>
/// Dedicated quote-builder VM (Workshop OS 3.0). Extends the ticket VM so the
/// builder page does not depend on unrelated repair-ticket chrome, while
/// reusing the same quote/pricing/payment commands and load path.
/// </summary>
public partial class QuoteBuilderViewModel : JobDetailViewModel
{
    public QuoteBuilderViewModel(ApiClient api) : base(api)
    {
    }
}
