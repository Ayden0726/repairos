using WorkshopOS.Client.Services;

namespace WorkshopOS.Client.ViewModels;

/// <summary>
/// Dedicated quote-builder VM (Workshop OS 3.1.1). Still inherits <see cref="JobDetailViewModel"/>
/// because QuoteBuilderPage XAML binds the shared ticket quote surface (lines, presets,
/// templates, payments). Pricing composition is delegated to <see cref="QuotePricingService"/>
/// inside the shared load path — no silent “first Screen service” / brand-only template
/// fallbacks, and issued/approved quotes are not rewritten on open.
/// </summary>
public partial class QuoteBuilderViewModel : JobDetailViewModel
{
    public QuoteBuilderViewModel(ApiClient api) : base(api)
    {
    }

    /// <summary>True when the loaded quote may still be rewritten by seed / template apply.</summary>
    public bool CanMutateLoadedQuotePricing =>
        QuotePricingService.CanMutateQuotePricing(Bundle?.Quote?.Status);
}
