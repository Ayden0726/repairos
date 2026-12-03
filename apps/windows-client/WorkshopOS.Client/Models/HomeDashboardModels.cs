namespace WorkshopOS.Client.Models;

public sealed class HomeWidgetPrefRow
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public bool Permitted { get; set; }
    public bool Hidden { get; set; }
    public bool VisibleOnDashboard => Permitted && !Hidden;
    public string StateLabel => !Permitted ? "Not available for your role" : Hidden ? "Hidden" : "Shown";
}

public sealed class SupplierListDto
{
    [System.Text.Json.Serialization.JsonPropertyName("suppliers")]
    public List<SupplierEntryDto> Suppliers { get; set; } = new();
}

public sealed class SupplierEntryDto
{
    [System.Text.Json.Serialization.JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [System.Text.Json.Serialization.JsonPropertyName("phone")]
    public string? Phone { get; set; }

    [System.Text.Json.Serialization.JsonPropertyName("email")]
    public string? Email { get; set; }

    [System.Text.Json.Serialization.JsonPropertyName("notes")]
    public string? Notes { get; set; }

    public string DetailLine
    {
        get
        {
            var bits = new List<string>();
            if (!string.IsNullOrWhiteSpace(Phone)) bits.Add(Phone!);
            if (!string.IsNullOrWhiteSpace(Email)) bits.Add(Email!);
            return bits.Count == 0 ? "No contact on file" : string.Join(" · ", bits);
        }
    }
}