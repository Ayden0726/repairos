namespace WorkshopOS.Domain.Entities;

public class Quote : SoftDeleteEntity
{
    public string Number { get; set; } = string.Empty;
    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;
    public Guid? RepairTicketId { get; set; }
    public RepairTicket? RepairTicket { get; set; }
    /// <summary>Draft|Sent|Viewed|Accepted|Declined|Expired|Converted|Cancelled</summary>
    public string Status { get; set; } = "Draft";
    public string? Issue { get; set; }
    public string? CustomerNotes { get; set; }
    public string? InternalNotes { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public int ValidityDays { get; set; } = 14;
    public int RevisionNumber { get; set; } = 1;
    public Guid CreatedById { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public Guid? AcceptedById { get; set; }
    public decimal? AcceptedTotal { get; set; }
    public int? AcceptedVersion { get; set; }
    public bool IsFrozen { get; set; }
    public string? DeviceBrand { get; set; }
    public string? DeviceModel { get; set; }
    public string? DeviceSerial { get; set; }
    public string? DeviceImei { get; set; }
    public string? DeviceCategory { get; set; }
    /// <summary>Optional colour filled from IMEI lookup (confirm with customer).</summary>
    public string? DeviceColour { get; set; }
    /// <summary>Optional storage capacity (e.g. 128GB) from IMEI lookup.</summary>
    public string? DeviceStorage { get; set; }
    /// <summary>Manufacturer model / order number (e.g. A2890).</summary>
    public string? DeviceModelNumber { get; set; }
    /// <summary>Parts sell after job markup (synced with PartsSellTotal).</summary>
    public decimal PartsSubtotal { get; set; }
    /// <summary>Job labour fee (synced with LabourFee).</summary>
    public decimal LabourSubtotal { get; set; }
    public decimal DiscountTotal { get; set; }
    /// <summary>Σ landed part costs (synced with PartsCostTotal).</summary>
    public decimal CostTotal { get; set; }
    public decimal ProfitTotal { get; set; }
    public decimal MarginPercent { get; set; }
    public bool RequiresApproval { get; set; }
    public string? RoundingMethod { get; set; }
    public decimal PreRoundTotal { get; set; }
    public decimal Subtotal { get; set; }
    public decimal GstAmount { get; set; }
    public decimal Total { get; set; }
    /// <summary>Σ landed part costs before job markup.</summary>
    public decimal PartsCostTotal { get; set; }
    /// <summary>Parts sell after applying job markup once to PartsCostTotal.</summary>
    public decimal PartsSellTotal { get; set; }
    /// <summary>Job-level markup percent applied to PartsCostTotal.</summary>
    public decimal MarkupPercent { get; set; }
    /// <summary>Job-level markup dollar amount.</summary>
    public decimal MarkupAmount { get; set; }
    /// <summary>Single labour/service fee for the whole quote/job.</summary>
    public decimal LabourFee { get; set; }
    public decimal AdditionalTotal { get; set; }
    public ICollection<QuoteLine> Lines { get; set; } = new List<QuoteLine>();
    public ICollection<QuoteRevision> Revisions { get; set; } = new List<QuoteRevision>();
    public ICollection<QuoteAuditEntry> AuditEntries { get; set; } = new List<QuoteAuditEntry>();
}

public class QuoteLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid QuoteId { get; set; }
    public Quote Quote { get; set; } = null!;
    public string Type { get; set; } = "SERVICE"; // SERVICE, PART, LABOUR, OTHER
    public string Description { get; set; } = string.Empty;
    public string? ServiceName { get; set; }
    public string? PartName { get; set; }
    public string? SupplierName { get; set; }
    public string? Sku { get; set; }
    public Guid? InventoryItemId { get; set; }
    public InventoryItem? InventoryItem { get; set; }
    public Guid? ServicePricingId { get; set; }
    public ServicePricing? ServicePricing { get; set; }
    public string? DifficultyLevelKey { get; set; }
    public decimal Quantity { get; set; } = 1;
    public decimal PartCost { get; set; }
    public decimal ShippingCost { get; set; }
    public decimal OtherCost { get; set; }
    public decimal LandedCost { get; set; }
    public decimal MarkupPercent { get; set; }
    public decimal MarkupAmount { get; set; }
    public decimal PartSell { get; set; }
    public decimal LabourAmount { get; set; }
    public decimal AdditionalAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineSubtotal { get; set; }
    public decimal LineTotal { get; set; }
    public decimal LineProfit { get; set; }
    public int SortOrder { get; set; }
    /// <summary>Part is not on the shelf and must be ordered before the repair can finish.</summary>
    public bool NeedsOrdering { get; set; }
    /// <summary>Supplier product page shown on the customer quote.</summary>
    public string? OrderUrl { get; set; }
    public bool OrderReceived { get; set; }
}

public class MarkupTier : SoftDeleteEntity
{
    public decimal MinCost { get; set; }
    public decimal? MaxCost { get; set; }
    public decimal MarkupPercent { get; set; }
    public int SortOrder { get; set; }
}

public class ServicePricing : SoftDeleteEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string? Description { get; set; }
    public decimal DefaultLabourFee { get; set; }
    public decimal? DefaultPartMarkupPercent { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public string? Code { get; set; }
    public string? Subcategory { get; set; }
    public string? DeviceType { get; set; }
    public string? CompatibleBrandsJson { get; set; }
    public string? CompatibleModelsJson { get; set; }
    public decimal ServiceFee { get; set; }
    public int? EstimatedMinutes { get; set; }
    public decimal? MinCharge { get; set; }
    public decimal? DiagnosticFee { get; set; }
    public bool PartsRequired { get; set; }
    public bool SerialRequired { get; set; }
    public int? WarrantyDays { get; set; }
    public string? TechNotes { get; set; }
    public string? CustomerDescription { get; set; }
    public bool IsSystem { get; set; }
    public Guid? CategoryId { get; set; }
    public ServiceCategory? ServiceCategory { get; set; }
}

public class QuoteRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid QuoteId { get; set; }
    public Quote Quote { get; set; } = null!;
    public int RevisionNumber { get; set; }
    public string SnapshotJson { get; set; } = "{}";
    public Guid CreatedById { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? Reason { get; set; }
}

public class QuoteAuditEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid QuoteId { get; set; }
    public Quote Quote { get; set; } = null!;
    public string Action { get; set; } = string.Empty;
    public string? Detail { get; set; }
    public Guid? ActorUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? OldValueJson { get; set; }
    public string? NewValueJson { get; set; }
}

public class Invoice : SoftDeleteEntity
{
    public string Number { get; set; } = string.Empty;
    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;
    public Guid? RepairTicketId { get; set; }
    public RepairTicket? RepairTicket { get; set; }
    public Guid? QuoteId { get; set; }
    public string Status { get; set; } = "Draft"; // Draft, Unpaid, PartiallyPaid, Paid, Refunded, Cancelled
    public Guid CreatedById { get; set; }
    public decimal Subtotal { get; set; }
    public decimal GstAmount { get; set; }
    public decimal Total { get; set; }
    public decimal AmountPaid { get; set; }
    public DateTimeOffset? IssuedAt { get; set; }
    public DateTimeOffset? DueAt { get; set; }
    public ICollection<InvoiceLine> Lines { get; set; } = new List<InvoiceLine>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
}

public class InvoiceLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = null!;
    public string Type { get; set; } = "SERVICE";
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; } = 1;
    public decimal UnitPrice { get; set; }
    public int SortOrder { get; set; }
}

public class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = null!;
    public string Method { get; set; } = "Cash"; // Cash, Eftpos, BankTransfer, Other
    public decimal Amount { get; set; }
    public string? Reference { get; set; }
    public Guid RecordedById { get; set; }
    public DateTimeOffset PaidAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsDeposit { get; set; }
}

public class InventoryItem : SoftDeleteEntity
{
    public string Sku { get; set; } = string.Empty;
    public string? Barcode { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Category { get; set; } = "Parts";
    /// <summary>PC part slot type: CPU, Motherboard, RAM, GPU, Storage, PSU, Case, Cooler, OS, Peripheral, Other.</summary>
    public string ComponentType { get; set; } = "Other";
    public string? Manufacturer { get; set; }
    public Guid? SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public decimal Cost { get; set; }
    public decimal SellPrice { get; set; }
    public int QuantityOnHand { get; set; }
    public int QuantityReserved { get; set; }
    public int QuantityQuarantined { get; set; }
    public int MinimumStock { get; set; }
    public int ReorderQuantity { get; set; }
    public string? LocationBin { get; set; }
    public int Available => Math.Max(0, QuantityOnHand - QuantityReserved - QuantityQuarantined);
}

public class InventoryTransaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ItemId { get; set; }
    public InventoryItem Item { get; set; } = null!;
    public string Type { get; set; } = "Adjustment";
    public int QuantityDelta { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Guid? TicketId { get; set; }
    public Guid? ActorUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class InventoryReservation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ItemId { get; set; }
    public InventoryItem Item { get; set; } = null!;
    /// <summary>Repair ticket holding this reservation (mutually exclusive with PcBuildId).</summary>
    public Guid? TicketId { get; set; }
    public RepairTicket? Ticket { get; set; }
    /// <summary>PC build holding this reservation (mutually exclusive with TicketId).</summary>
    public Guid? PcBuildId { get; set; }
    public PcBuild? PcBuild { get; set; }
    public int Quantity { get; set; }
    public string Status { get; set; } = "Reserved"; // Reserved, Consumed, Released
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class Supplier : SoftDeleteEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Contact { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? AccountNumber { get; set; }
    public string? Notes { get; set; }
}

public class PurchaseOrder : SoftDeleteEntity
{
    public string Number { get; set; } = string.Empty;
    public Guid SupplierId { get; set; }
    public Supplier Supplier { get; set; } = null!;
    public string Status { get; set; } = "Draft"; // Draft, Ordered, PartiallyReceived, Received, Cancelled
    public DateTimeOffset? OrderedAt { get; set; }
    public DateTimeOffset? ExpectedAt { get; set; }
    public DateTimeOffset? ReceivedAt { get; set; }
    public Guid CreatedById { get; set; }
    public decimal Shipping { get; set; }
    public decimal GstAmount { get; set; }
    public decimal Total { get; set; }
    public ICollection<PurchaseOrderLine> Lines { get; set; } = new List<PurchaseOrderLine>();
}

public class PurchaseOrderLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;
    public Guid? ItemId { get; set; }
    public InventoryItem? Item { get; set; }
    public string Description { get; set; } = string.Empty;
    public int QuantityOrdered { get; set; }
    public int QuantityReceived { get; set; }
    public decimal UnitCost { get; set; }
}

public class AppNotification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string Severity { get; set; } = "Info"; // Info, Warning, Critical, Success
    public string? Route { get; set; }
    public bool IsRead { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class Booking
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;
    public Guid? StaffId { get; set; }
    public AppUser? Staff { get; set; }
    public string Type { get; set; } = "Intake"; // Intake, Diagnostic, Pickup, Onsite, Consult
    public string Status { get; set; } = "Confirmed";
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public string? Notes { get; set; }
    public string? DeviceBrand { get; set; }
    public string? DeviceModel { get; set; }
    public string? Fault { get; set; }
    /// <summary>Set when the booking has been turned into a job. Converted bookings are not counted again on the day.</summary>
    public Guid? RepairTicketId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class ShopMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? RepairTicketId { get; set; }
    public string Kind { get; set; } = "ReadyForPickup";
    public string Body { get; set; } = string.Empty;
    public string Status { get; set; } = "Saved";
    public string? Detail { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class KnowledgeArticle : SoftDeleteEntity
{
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = "General";
    public string Body { get; set; } = string.Empty;
    public string? Tags { get; set; }
    public Guid AuthorId { get; set; }
}

public class PcBuild : SoftDeleteEntity
{
    public string Number { get; set; } = string.Empty;
    public string? Name { get; set; }
    public Guid? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public Guid? AssignedToId { get; set; }
    public string Status { get; set; } = "Quoted"; // Quoted, Reserved, Building, Completed, Sold, Cancelled
    public string? UseCase { get; set; }
    public decimal? Budget { get; set; }
    public decimal CostTotal { get; set; }
    public decimal SellTotal { get; set; }
    public string? Notes { get; set; }
    public ICollection<PcBuildPart> Parts { get; set; } = new List<PcBuildPart>();
}

public class PcBuildPart
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PcBuildId { get; set; }
    public PcBuild PcBuild { get; set; } = null!;
    public string Category { get; set; } = "Other";
    public string Name { get; set; } = string.Empty;
    public Guid? InventoryItemId { get; set; }
    public InventoryItem? InventoryItem { get; set; }
    public int Quantity { get; set; } = 1;
    public decimal Cost { get; set; }
    public decimal SellPrice { get; set; }
    public Guid? ReservationId { get; set; }
}

public class UsedDevice : SoftDeleteEntity
{
    public string Summary { get; set; } = string.Empty;
    public string? Brand { get; set; }
    public string? Model { get; set; }
    public string? Category { get; set; }
    public string? Serial { get; set; }
    public string? Imei { get; set; }
    public string? Colour { get; set; }
    public string? StorageCapacity { get; set; }
    public string? Specs { get; set; }
    /// <summary>New refurbished / Excellent / Good / Fair (legacy grades A/B/C still accepted).</summary>
    public string ConditionGrade { get; set; } = "Good";
    /// <summary>In stock / Reserved / Sold / Listed (legacy Purchased/Refurbishing still accepted).</summary>
    public string Status { get; set; } = "In stock";
    public decimal PurchasePrice { get; set; }
    public decimal ExpectedResale { get; set; }
    public decimal ExpectedRepairCost { get; set; }
    public decimal? ActualSalePrice { get; set; }
    public string? Faults { get; set; }
    public string? Notes { get; set; }
    public string? Source { get; set; }
    public Guid? SellerCustomerId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? RepairTicketId { get; set; }

    // —— Phase 1 refurbished foundations (additive) ——
    /// <summary>Canonical internal stock id, e.g. TB-RFB-00382.</summary>
    public string? StockId { get; set; }
    public string? Sku { get; set; }
    public string? Barcode { get; set; }
    public string? LocationBin { get; set; }
    public Guid? AssignedTechnicianId { get; set; }
    public string? ModelNumber { get; set; }
    public string? Carrier { get; set; }
    /// <summary>Physical SIM | eSIM | Dual | Unknown</summary>
    public string? SimConfiguration { get; set; }
    public Guid? AcquisitionLeadId { get; set; }
    public DateTimeOffset? PurchaseDate { get; set; }
    public DateTimeOffset? ReceivedAt { get; set; }
    public DateTimeOffset? ListedAt { get; set; }
    public DateTimeOffset? SoldAt { get; set; }
    public decimal LabourCost { get; set; }
    public decimal ShippingInCost { get; set; }
    public decimal ShippingOutCost { get; set; }
    public decimal PackagingCost { get; set; }
    public decimal MarketplaceFees { get; set; }
    public decimal PaymentFees { get; set; }
    public decimal WarrantyAllowance { get; set; }
    public bool IsPartsOnly { get; set; }
    /// <summary>Separate from cosmetic ConditionGrade. Pass | Fail | Partial | Untested</summary>
    public string? FunctionalGrade { get; set; }
    public int? BatteryHealthPercent { get; set; }

    // Security / compliance checks (required before Ready for Sale / Listed for normal resale)
    public bool OwnershipDeclared { get; set; }
    public bool OwnershipEvidenceOnFile { get; set; }
    public string? ActivationLockStatus { get; set; }
    public bool FindMyRemoved { get; set; }
    public string? FrpStatus { get; set; }
    public string? CarrierLockStatus { get; set; }
    public string? LostStolenStatus { get; set; }
    public bool FactoryResetConfirmed { get; set; }
    public bool DataSanitisedConfirmed { get; set; }
    public string? SecurityCheckNotes { get; set; }

    public string? WooCommerceProductId { get; set; }
    public string? ListingUrl { get; set; }

    /// <summary>Purchase + parts + labour + inbound shipping + packaging (AUD, GST treatment applied at reporting layer).</summary>
    public decimal TotalCost => PurchasePrice + ExpectedRepairCost + LabourCost + ShippingInCost + PackagingCost;
}

public class QaChecklist
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TicketId { get; set; }
    public RepairTicket Ticket { get; set; } = null!;
    public string Item { get; set; } = string.Empty;
    public string Result { get; set; } = "NotTested"; // Pass, Fail, NotApplicable, NotTested
    public int SortOrder { get; set; }
}

public class BackupRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Type { get; set; } = "Manual";
    public string Status { get; set; } = "Completed";
    public string? Path { get; set; }
    public string? Detail { get; set; }
    public Guid? StartedById { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FinishedAt { get; set; }
    /// <summary>pg_dump | LogicalJsonGzip</summary>
    public string? Method { get; set; }
    public long? SizeBytes { get; set; }
    public string? Sha256 { get; set; }
    /// <summary>True only after file exists, size &gt; 0, and hash matches on-disk content.</summary>
    public bool Verified { get; set; }
}

public class StocktakeSession : SoftDeleteEntity
{
    public string Number { get; set; } = string.Empty;
    public string Status { get; set; } = "Open"; // Open, Completed, Cancelled
    public string? Notes { get; set; }
    public Guid StartedById { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
    public ICollection<StocktakeLine> Lines { get; set; } = new List<StocktakeLine>();
}

public class StocktakeLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; }
    public StocktakeSession Session { get; set; } = null!;
    public Guid InventoryItemId { get; set; }
    public InventoryItem InventoryItem { get; set; } = null!;
    public int ExpectedQty { get; set; }
    public int? CountedQty { get; set; }
}
