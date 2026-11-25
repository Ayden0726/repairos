namespace WorkshopOS.Contracts.Operations;

public sealed record OfferedDeviceDto(
    string Brand,
    string Model,
    IReadOnlyList<Guid> ServiceIds);

public sealed record OfferedRepairsDto(IReadOnlyList<OfferedDeviceDto> Devices);

public sealed record OfferedDeviceServicesDto(
    bool Configured,
    IReadOnlyList<CatalogueServiceDto> Services);

public sealed record UpsertOfferedDeviceRequest(string Brand, string Model, IReadOnlyList<Guid> ServiceIds);

public sealed record RepairLookupDto(Guid Id, string TicketNumber, string CustomerName, string? TrayCode);

public sealed record PickupBalanceDto(
    Guid RepairId,
    string TicketNumber,
    string? TrayCode,
    decimal RepairTotal,
    decimal DiagnosticPaid,
    decimal OtherPaid,
    decimal BalanceDue,
    bool Collected);

public sealed record SetTrayRequest(string? TrayCode);

public sealed record ReadyMessageDto(Guid Id, string Status, string Body, string? Detail, DateTimeOffset CreatedAt);

public sealed record ShopMessageDto(Guid Id, string Kind, string Status, string Body, string? Detail, DateTimeOffset CreatedAt);
