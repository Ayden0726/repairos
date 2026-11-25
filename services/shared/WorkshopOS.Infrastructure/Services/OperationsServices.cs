using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WorkshopOS.Application.Abstractions;
using WorkshopOS.Application.Common;
using WorkshopOS.Contracts.Operations;
using WorkshopOS.Domain;
using WorkshopOS.Domain.Entities;
using WorkshopOS.Infrastructure.Persistence;

namespace WorkshopOS.Infrastructure.Services;

internal static class DocumentNumbering
{
    public static async Task<string> NextAsync(WorkshopDbContext db, string prefix, CancellationToken ct, int digits = 5)
    {
        var year = DateTime.UtcNow.Year;
        var key = $"doc:{prefix}:{year}";
        // Allocate outside the caller's pending graph: use ExecuteUpdate/insert so SaveChanges
        // is not required (avoids flushing half-built invoices/payments).
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var updated = await db.DocumentSequences
            .Where(s => s.Key == key)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.NextValue, x => x.NextValue + 1), ct);

        int value;
        if (updated == 0)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO document_sequences (\"Key\", \"Year\", \"NextValue\") VALUES ({key}, {year}, 2)", ct);
            value = 1;
        }
        else
        {
            value = await db.DocumentSequences.AsNoTracking()
                .Where(s => s.Key == key)
                .Select(s => s.NextValue)
                .SingleAsync(ct) - 1;
        }

        foreach (var entry in db.ChangeTracker.Entries<DocumentSequence>().ToList())
            entry.State = EntityState.Detached;

        await tx.CommitAsync(ct);
        digits = Math.Clamp(digits, 4, 8);
        return $"{prefix}-{year}-{value.ToString().PadLeft(digits, '0')}";
    }
}

public sealed class DashboardService : IDashboardService
{
    private readonly WorkshopDbContext _db;
    public DashboardService(WorkshopDbContext db) => _db = db;

    public async Task<DashboardDto> GetAsync(CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var todayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var todayEnd = todayStart.AddDays(1);
        var since30 = now.AddDays(-30);

        var openTickets = await _db.RepairTickets.AsNoTracking()
            .Include(t => t.Status).Include(t => t.Priority).Include(t => t.Customer)
            .Include(t => t.Device).Include(t => t.AssignedTo)
            .Where(t => t.ArchivedAt == null && !t.Status.IsCompleted && !t.Status.IsCancelled)
            .ToListAsync(ct);

        var openJobs = openTickets.Count;
        var dueToday = openTickets.Count(t => t.DueAt >= todayStart && t.DueAt < todayEnd);
        var awaitingApproval = openTickets.Count(t => t.Status.CountsAsAwaitingApproval);
        var waitingParts = openTickets.Count(t => t.Status.CountsAsWaitingForParts);
        var readyPickup = openTickets.Count(t => t.Status.CountsAsReadyForPickup);
        var overdue = openTickets.Count(t => t.DueAt < now);

        // Revenue = sum of payments in last 30 days.
        var revenue30 = await _db.Payments.AsNoTracking()
            .Where(p => p.PaidAt >= since30)
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

        // COGS from consumed stock only — never invent a percentage when costs are unknown.
        var consumeCost = await _db.InventoryTransactions.AsNoTracking()
            .Include(t => t.Item)
            .Where(t => t.CreatedAt >= since30 && t.QuantityDelta < 0)
            .SumAsync(t => (decimal?)(Math.Abs(t.QuantityDelta) * t.Item.Cost), ct) ?? 0m;
        var grossProfit30 = revenue30 - consumeCost;

        var cards = new DashboardCardsDto(openJobs, dueToday, awaitingApproval, waitingParts, readyPickup, overdue, revenue30, grossProfit30);

        var statuses = await _db.RepairStatuses.AsNoTracking().Where(s => s.ArchivedAt == null).OrderBy(s => s.SortOrder).ToListAsync(ct);
        var counts = await _db.RepairTickets.AsNoTracking()
            .Where(t => t.ArchivedAt == null)
            .GroupBy(t => t.StatusId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var countMap = counts.ToDictionary(x => x.Key, x => x.Count);
        var pipeline = statuses.Select(s => new PipelineStageDto(s.Key, s.Name, countMap.GetValueOrDefault(s.Id), s.Colour)).ToList();

        var urgent = openTickets
            .Where(t => t.DueAt < now || t.Priority.Severity >= 3)
            .OrderByDescending(t => t.DueAt < now)
            .ThenByDescending(t => t.Priority.Severity)
            .ThenBy(t => t.DueAt)
            .Take(12)
            .Select(t => new UrgentJobDto(
                t.Id, t.TicketNumber, t.Customer.DisplayName,
                t.Device is null ? null : $"{t.Device.Brand} {t.Device.Model}".Trim(),
                t.Status.Name, t.Priority.Name, t.AssignedTo?.DisplayName, t.DueAt,
                t.DueAt < now ? "Overdue" : t.DueAt < todayEnd ? "Due today" : ""))
            .ToList();

        var techIds = openTickets.Where(t => t.AssignedToId != null).Select(t => t.AssignedToId!.Value).Distinct().ToList();
        var techs = await _db.Users.AsNoTracking().Where(u => techIds.Contains(u.Id)).ToListAsync(ct);
        var workload = techs.Select(u =>
        {
            var jobs = openTickets.Where(t => t.AssignedToId == u.Id).ToList();
            var active = jobs.OrderByDescending(j => j.UpdatedAt).FirstOrDefault();
            return new TechnicianWorkloadDto(
                u.Id, u.DisplayName, jobs.Count,
                jobs.Count(j => j.DueAt >= todayStart && j.DueAt < todayEnd),
                jobs.Count(j => j.DueAt < now),
                active?.TicketNumber);
        }).OrderByDescending(w => w.OpenJobs).ToList();

        var unassigned = openTickets.Count(t => t.AssignedToId == null);

        var lowStock = await LoadLowStockAsync(openTickets, ct);

        var activity = await _db.AuditEvents.AsNoTracking()
            .OrderByDescending(a => a.CreatedAt).Take(20)
            .Select(a => new ActivityDto(a.Id, a.CreatedAt, a.Action, a.Action + (a.EntityType != null ? " · " + a.EntityType : ""), null))
            .ToListAsync(ct);

        var todaysRepairs = openTickets
            .Where(t => (t.DueAt >= todayStart && t.DueAt < todayEnd) || t.Status.CountsAsReadyForPickup)
            .Take(15)
            .Select(t => new TodayItemDto("Repair", t.TicketNumber + " — " + t.Customer.DisplayName, t.DueAt ?? t.UpdatedAt, $"/repairs/{t.Id}"))
            .ToList();
        var todaysBookings = await _db.Bookings.AsNoTracking()
            .Where(b => b.StartsAt >= todayStart && b.StartsAt < todayEnd
                && b.Status != "Cancelled" && b.Status != "Converted")
            .OrderBy(b => b.StartsAt).Take(10)
            .Select(b => new TodayItemDto("Booking", b.Type, b.StartsAt, "/calendar"))
            .ToListAsync(ct);
        var todaysWork = todaysRepairs.Concat(todaysBookings).OrderBy(x => x.When).ToList();

        var quoteAnalytics = await BuildQuoteAnalyticsAsync(since30, ct);
        var endOfDay = await BuildEndOfDayAsync(ct);
        return new DashboardDto(cards, pipeline, urgent, workload, unassigned, lowStock, activity, todaysWork, quoteAnalytics, endOfDay);
    }

    private async Task<IReadOnlyList<LowStockDto>> LoadLowStockAsync(List<RepairTicket> openTickets, CancellationToken ct)
    {
        var items = await _db.InventoryItems.AsNoTracking()
            .Include(i => i.Supplier)
            .Where(i => i.ArchivedAt == null && (i.QuantityOnHand - i.QuantityReserved) <= i.MinimumStock)
            .OrderBy(i => i.Sku)
            .Take(40)
            .ToListAsync(ct);

        var offered = await DbSeed.GetSettingAsync(
            _db, SettingKeys.OfferedRepairs, new OfferedRepairsDto(Array.Empty<OfferedDeviceDto>()), ct);
        var offeredText = "";
        var offeredDevices = offered.Devices ?? Array.Empty<OfferedDeviceDto>();
        if (offeredDevices.Count > 0)
        {
            var ids = offeredDevices.SelectMany(d => d.ServiceIds ?? Array.Empty<Guid>()).Distinct().ToList();
            if (ids.Count > 0)
            {
                var rows = await _db.ServicePricings.AsNoTracking()
                    .Where(s => ids.Contains(s.Id))
                    .Select(s => new { s.Name, s.Description, s.CustomerDescription, s.PartsRequired })
                    .ToListAsync(ct);
                offeredText = string.Join(" ", rows.Select(r => $"{r.Name} {r.Description} {r.CustomerDescription}"));
            }
        }

        bool Mentioned(string? value) =>
            string.IsNullOrWhiteSpace(offeredText) ||
            Tokens(value).Any(tok => offeredText.Contains(tok, StringComparison.OrdinalIgnoreCase));

        var filtered = offeredDevices.Count > 0
            ? items.Where(i => Mentioned(i.Name) || Mentioned(i.Sku)).ToList()
            : items;
        if (filtered.Count == 0)
            filtered = items;

        return filtered.Take(20).Select(i =>
        {
            var tokens = Tokens(i.Name).Concat(Tokens(i.Sku)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var jobs = openTickets
                .Where(t => tokens.Any(tok =>
                    (t.ReportedIssue?.Contains(tok, StringComparison.OrdinalIgnoreCase) ?? false)))
                .Select(t => t.TicketNumber)
                .Distinct()
                .Take(4)
                .ToList();
            return new LowStockDto(
                i.Id, i.Sku, i.Name,
                Math.Max(0, i.QuantityOnHand - i.QuantityReserved),
                i.QuantityReserved,
                i.MinimumStock,
                i.Supplier != null ? i.Supplier.Name : null,
                jobs.Count == 0 ? null : "Needed on " + string.Join(", ", jobs));
        }).ToList();
    }

    private static IEnumerable<string> Tokens(string? text) =>
        (text ?? "").Split(new[] { ' ', ',', '/', '-', '_' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim())
            .Where(t => t.Length >= 4);

    private async Task<EndOfDayDto> BuildEndOfDayAsync(CancellationToken ct)
    {
        TimeZoneInfo tz;
        try
        {
            tz = TimeZoneInfo.FindSystemTimeZoneById("Australia/Brisbane");
        }
        catch (TimeZoneNotFoundException)
        {
            tz = TimeZoneInfo.CreateCustomTimeZone("Australia/Brisbane", TimeSpan.FromHours(10), "Brisbane", "Brisbane");
        }
        catch (InvalidTimeZoneException)
        {
            tz = TimeZoneInfo.CreateCustomTimeZone("Australia/Brisbane", TimeSpan.FromHours(10), "Brisbane", "Brisbane");
        }

        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz);
        var start = new DateTimeOffset(local.Date, tz.GetUtcOffset(local.DateTime));
        var end = start.AddDays(1);
        var payments = await _db.Payments.AsNoTracking()
            .Where(p => p.PaidAt >= start && p.PaidAt < end)
            .Select(p => new { p.Method, p.Amount })
            .ToListAsync(ct);
        decimal cash = 0m, card = 0m, other = 0m;
        foreach (var pay in payments)
        {
            if (string.Equals(pay.Method, "Cash", StringComparison.OrdinalIgnoreCase)) cash += pay.Amount;
            else if (pay.Method is "Eftpos" or "Card" or "eftpos" or "card") card += pay.Amount;
            else if (string.Equals(pay.Method, "Eftpos", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(pay.Method, "Card", StringComparison.OrdinalIgnoreCase)) card += pay.Amount;
            else other += pay.Amount;
        }
        var owed = await _db.Invoices.AsNoTracking()
            .Where(i => i.ArchivedAt == null && i.Status != "Cancelled" && i.Status != "Refunded" && i.Status != "Draft" && i.Total > i.AmountPaid)
            .SumAsync(i => (decimal?)(i.Total - i.AmountPaid), ct) ?? 0m;
        var label = local.ToString("dddd d MMM", System.Globalization.CultureInfo.GetCultureInfo("en-AU"));
        return new EndOfDayDto(
            decimal.Round(cash, 2), decimal.Round(card, 2), decimal.Round(other, 2), decimal.Round(owed, 2), label);
    }

    private async Task<QuoteAnalyticsDto> BuildQuoteAnalyticsAsync(DateTimeOffset since30, CancellationToken ct)
    {
        var quotes = await _db.Quotes.AsNoTracking()
            .Where(q => q.ArchivedAt == null && q.CreatedAt >= since30)
            .Select(q => new { q.Status, q.Total, q.MarginPercent, q.AcceptedAt })
            .ToListAsync(ct);
        var sentLike = quotes.Count(q => q.Status is "Sent" or "Viewed" or "Accepted" or "Declined" or "Expired" or "Converted");
        var accepted = quotes.Where(q => q.Status is "Accepted" or "Converted").ToList();
        var declined = quotes.Count(q => q.Status == "Declined");
        var expired = quotes.Count(q => q.Status == "Expired");
        var conversion = sentLike > 0
            ? Math.Round(accepted.Count * 100m / sentLike, 2, MidpointRounding.AwayFromZero)
            : 0m;
        var avgTotal = accepted.Count > 0 ? Math.Round(accepted.Average(a => a.Total), 2, MidpointRounding.AwayFromZero) : 0m;
        var avgMargin = accepted.Count > 0 ? Math.Round(accepted.Average(a => a.MarginPercent), 2, MidpointRounding.AwayFromZero) : 0m;
        return new QuoteAnalyticsDto(sentLike, accepted.Count, declined, expired, conversion, avgTotal, avgMargin);
    }
}

public sealed class InvoiceService : IInvoiceService
{
    private readonly WorkshopDbContext _db;
    private readonly IAuditService _audit;

    public InvoiceService(WorkshopDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<IReadOnlyList<InvoiceListItemDto>> ListAsync(CancellationToken ct = default) =>
        await _db.Invoices.AsNoTracking().Include(i => i.Customer)
            .Where(i => i.ArchivedAt == null)
            .OrderByDescending(i => i.CreatedAt)
            .Select(i => new InvoiceListItemDto(i.Id, i.Number, i.Customer.DisplayName, i.Status, i.Total, i.AmountPaid, i.Total - i.AmountPaid, i.CreatedAt))
            .ToListAsync(ct);

    public async Task<InvoiceDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var inv = await _db.Invoices.AsNoTracking()
            .Include(i => i.Customer).Include(i => i.Lines).Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.Id == id && i.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Invoice was not found.", 404);
        return Map(inv);
    }

    public async Task<InvoiceDetailDto> CreateFromRepairAsync(Guid repairTicketId, Guid actorId, CancellationToken ct = default)
    {
        var ticket = await _db.RepairTickets.Include(t => t.Customer)
            .FirstOrDefaultAsync(t => t.Id == repairTicketId && t.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Repair was not found.", 404);

        var existing = await _db.Invoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.RepairTicketId == repairTicketId && i.ArchivedAt == null && i.Status != "Cancelled", ct);
        if (existing is not null)
            return await GetAsync(existing.Id, ct);

        // Prefer accepted quote total when present, else ticket estimate.
        var acceptedQuote = await _db.Quotes.AsNoTracking()
            .Where(q => q.RepairTicketId == repairTicketId && q.ArchivedAt == null
                        && (q.Status == "Accepted" || q.Status == "Converted"))
            .OrderByDescending(q => q.AcceptedAt ?? q.UpdatedAt)
            .FirstOrDefaultAsync(ct);

        var labourInclusive = acceptedQuote?.AcceptedTotal
            ?? (acceptedQuote is not null && acceptedQuote.Total > 0 ? acceptedQuote.Total : (decimal?)null)
            ?? ticket.EstimatedPrice
            ?? 0m;
        if (labourInclusive <= 0)
            throw new ValidationAppException("Repair has no estimated price or accepted quote to invoice.");

        var (sub, gst, total) = MoneyGst.FromInclusiveTotal(labourInclusive);
        var number = await DocumentNumbering.NextAsync(_db, "INV", ct);
        var inv = new Invoice
        {
            Number = number,
            CustomerId = ticket.CustomerId,
            RepairTicketId = ticket.Id,
            QuoteId = acceptedQuote?.Id,
            Status = "Unpaid",
            CreatedById = actorId,
            Subtotal = sub,
            GstAmount = gst,
            Total = total,
            AmountPaid = 0,
            IssuedAt = DateTimeOffset.UtcNow,
            DueAt = DateTimeOffset.UtcNow.AddDays(7)
        };
        var lineDesc = acceptedQuote is not null
            ? $"Repair {ticket.TicketNumber} — quote {acceptedQuote.Number}"
            : $"Labour — {ticket.TicketNumber}";
        inv.Lines.Add(new InvoiceLine
        {
            Type = acceptedQuote is not null ? "SERVICE" : "LABOUR",
            Description = lineDesc,
            Quantity = 1,
            UnitPrice = labourInclusive,
            SortOrder = 0
        });
        _db.Invoices.Add(inv);
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "invoice.create", "Invoice", inv.Id.ToString(),
            newValue: new { inv.Number, ticket.TicketNumber, QuoteNumber = acceptedQuote?.Number }, ct: ct);
        return await GetAsync(inv.Id, ct);
    }

    public async Task<InvoiceDetailDto> RecordPaymentAsync(Guid id, RecordPaymentRequest request, Guid actorId, CancellationToken ct = default)
    {
        if (request.Amount <= 0) throw new ValidationAppException("Payment amount must be positive.");
        var inv = await _db.Invoices.Include(i => i.Payments).FirstOrDefaultAsync(i => i.Id == id && i.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Invoice was not found.", 404);
        if (inv.Status is "Cancelled" or "Refunded")
            throw new ConflictAppException("Cannot record payment on this invoice.");

        var payment = new Payment
        {
            InvoiceId = inv.Id,
            Method = string.IsNullOrWhiteSpace(request.Method) ? "Cash" : request.Method.Trim(),
            Amount = Math.Round(request.Amount, 2, MidpointRounding.AwayFromZero),
            Reference = request.Reference?.Trim(),
            RecordedById = actorId,
            IsDeposit = request.IsDeposit,
            PaidAt = DateTimeOffset.UtcNow
        };
        _db.Set<Payment>().Add(payment);
        inv.AmountPaid = Math.Round(inv.AmountPaid + payment.Amount, 2, MidpointRounding.AwayFromZero);
        inv.Status = inv.AmountPaid >= inv.Total ? "Paid" : inv.AmountPaid > 0 ? "PartiallyPaid" : inv.Status;
        inv.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "payment.record", "Invoice", id.ToString(), newValue: new { request.Amount, request.Method }, ct: ct);
        return await GetAsync(id, ct);
    }

    private static InvoiceDetailDto Map(Invoice i) => new(
        i.Id, i.Number, i.CustomerId, i.Customer.DisplayName, i.RepairTicketId, i.Status,
        i.Subtotal, i.GstAmount, i.Total, i.AmountPaid, i.Total - i.AmountPaid,
        i.Lines.OrderBy(l => l.SortOrder).Select(l => new LineDto(l.Id, l.Type, l.Description, l.Quantity, l.UnitPrice, Math.Round(l.Quantity * l.UnitPrice, 2))).ToList(),
        i.Payments.OrderByDescending(p => p.PaidAt).Select(p => new PaymentDto(p.Id, p.Method, p.Amount, p.Reference, p.PaidAt, p.IsDeposit)).ToList());
}

public sealed class InventoryService : IInventoryService
{
    private readonly WorkshopDbContext _db;
    private readonly IAuditService _audit;

    public InventoryService(WorkshopDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<IReadOnlyList<InventoryListItemDto>> ListAsync(string? componentType = null, bool availableOnly = false, CancellationToken ct = default)
    {
        var query = _db.InventoryItems.AsNoTracking()
            .Include(i => i.Supplier)
            .Where(i => i.ArchivedAt == null);

        if (!string.IsNullOrWhiteSpace(componentType) &&
            !componentType.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var type = PcComponentTypes.Normalize(componentType);
            query = query.Where(i => i.ComponentType == type);
        }

        if (availableOnly)
            query = query.Where(i => (i.QuantityOnHand - i.QuantityReserved - i.QuantityQuarantined) > 0);

        return await query
            .OrderBy(i => i.Sku)
            .Select(i => new InventoryListItemDto(
                i.Id, i.Sku, i.Name, i.Category, i.QuantityOnHand, i.QuantityReserved,
                Math.Max(0, i.QuantityOnHand - i.QuantityReserved - i.QuantityQuarantined), i.MinimumStock, i.SellPrice,
                (i.QuantityOnHand - i.QuantityReserved - i.QuantityQuarantined) <= i.MinimumStock,
                i.Cost, i.Supplier != null ? i.Supplier.Name : null, i.ComponentType,
                i.QuantityQuarantined, i.LocationBin, i.Barcode))
            .ToListAsync(ct);
    }

    public async Task<InventoryListItemDto> UpsertAsync(UpsertInventoryRequest request, Guid actorId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Sku) || string.IsNullOrWhiteSpace(request.Name))
            throw new ValidationAppException("SKU and name are required.");

        InventoryItem item;
        if (request.Id is Guid id)
        {
            item = await _db.InventoryItems.FirstOrDefaultAsync(i => i.Id == id && i.ArchivedAt == null, ct)
                ?? throw new AppException("not_found", "Inventory item was not found.", 404);
        }
        else
        {
            if (await _db.InventoryItems.AnyAsync(i => i.Sku == request.Sku.Trim() && i.ArchivedAt == null, ct))
                throw new ConflictAppException("An item with that SKU already exists.");
            item = new InventoryItem();
            _db.InventoryItems.Add(item);
        }

        item.Sku = request.Sku.Trim();
        item.Barcode = string.IsNullOrWhiteSpace(request.Barcode) ? null : request.Barcode.Trim();
        item.Name = request.Name.Trim();
        item.Category = string.IsNullOrWhiteSpace(request.Category) ? "Parts" : request.Category.Trim();
        item.ComponentType = PcComponentTypes.Normalize(request.ComponentType);
        item.Cost = request.Cost;
        item.SellPrice = request.SellPrice;
        item.QuantityOnHand = request.QuantityOnHand;
        item.MinimumStock = request.MinimumStock;
        item.ReorderQuantity = request.ReorderQuantity;
        item.LocationBin = request.LocationBin?.Trim();
        item.SupplierId = request.SupplierId;
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "inventory.upsert", "InventoryItem", item.Id.ToString(), newValue: new { item.Sku }, ct: ct);
        return (await ListAsync(ct: ct)).First(x => x.Id == item.Id);
    }

    public async Task<InventoryListItemDto> AdjustAsync(Guid id, AdjustStockRequest request, Guid actorId, CancellationToken ct = default)
    {
        if (request.QuantityDelta == 0) throw new ValidationAppException("Quantity delta cannot be zero.");
        var item = await _db.InventoryItems.FirstOrDefaultAsync(i => i.Id == id && i.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Inventory item was not found.", 404);
        if (item.QuantityOnHand + request.QuantityDelta < 0)
            throw new ValidationAppException("Adjustment would make on-hand negative.");

        item.QuantityOnHand += request.QuantityDelta;
        item.UpdatedAt = DateTimeOffset.UtcNow;
        _db.InventoryTransactions.Add(new InventoryTransaction
        {
            ItemId = item.Id,
            Type = "Adjustment",
            QuantityDelta = request.QuantityDelta,
            Reason = string.IsNullOrWhiteSpace(request.Reason) ? "Manual adjustment" : request.Reason.Trim(),
            ActorUserId = actorId
        });
        await _db.SaveChangesAsync(ct);
        return (await ListAsync(ct: ct)).First(x => x.Id == id);
    }

    public async Task ReserveAsync(ReserveStockRequest request, Guid actorId, CancellationToken ct = default)
    {
        if (request.Quantity <= 0) throw new ValidationAppException("Quantity must be positive.");
        var hasTicket = request.TicketId is Guid;
        var hasBuild = request.PcBuildId is Guid;
        if (hasTicket == hasBuild)
            throw new ValidationAppException("Provide exactly one of TicketId or PcBuildId.");

        var item = await _db.InventoryItems.FirstOrDefaultAsync(i => i.Id == request.ItemId && i.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Inventory item was not found.", 404);

        if (hasTicket)
        {
            _ = await _db.RepairTickets.FirstOrDefaultAsync(t => t.Id == request.TicketId && t.ArchivedAt == null, ct)
                ?? throw new AppException("not_found", "Repair was not found.", 404);
        }
        else
        {
            _ = await _db.PcBuilds.FirstOrDefaultAsync(b => b.Id == request.PcBuildId && b.ArchivedAt == null, ct)
                ?? throw new AppException("not_found", "PC build was not found.", 404);
        }

        if (item.Available < request.Quantity)
            throw new ValidationAppException("Insufficient available stock (already reserved or out of stock).");

        item.QuantityReserved += request.Quantity;
        item.UpdatedAt = DateTimeOffset.UtcNow;
        _db.InventoryReservations.Add(new InventoryReservation
        {
            ItemId = item.Id,
            TicketId = request.TicketId,
            PcBuildId = request.PcBuildId,
            Quantity = request.Quantity,
            Status = "Reserved"
        });
        _db.InventoryTransactions.Add(new InventoryTransaction
        {
            ItemId = item.Id,
            Type = "Reserve",
            QuantityDelta = 0,
            Reason = hasTicket
                ? $"Reserved {request.Quantity} for repair"
                : $"Reserved {request.Quantity} for PC build",
            TicketId = request.TicketId,
            ActorUserId = actorId
        });
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "inventory.reserve", "InventoryItem", item.Id.ToString(), newValue: request, ct: ct);
    }

    public async Task ConsumeReservationAsync(Guid reservationId, Guid actorId, CancellationToken ct = default)
    {
        var res = await _db.InventoryReservations.Include(r => r.Item)
            .FirstOrDefaultAsync(r => r.Id == reservationId && r.Status == "Reserved", ct)
            ?? throw new AppException("not_found", "Reservation was not found.", 404);
        var item = res.Item;
        if (item.QuantityOnHand < res.Quantity)
            throw new ValidationAppException("On-hand stock is insufficient to consume reservation.");

        item.QuantityOnHand -= res.Quantity;
        item.QuantityReserved = Math.Max(0, item.QuantityReserved - res.Quantity);
        item.UpdatedAt = DateTimeOffset.UtcNow;
        res.Status = "Consumed";
        _db.InventoryTransactions.Add(new InventoryTransaction
        {
            ItemId = item.Id,
            Type = "Consume",
            QuantityDelta = -res.Quantity,
            Reason = "Consumed reservation",
            TicketId = res.TicketId,
            ActorUserId = actorId
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task ReleaseReservationAsync(Guid reservationId, Guid actorId, CancellationToken ct = default)
    {
        var res = await _db.InventoryReservations.Include(r => r.Item)
            .FirstOrDefaultAsync(r => r.Id == reservationId && r.Status == "Reserved", ct)
            ?? throw new AppException("not_found", "Reservation was not found.", 404);
        var item = res.Item;
        item.QuantityReserved = Math.Max(0, item.QuantityReserved - res.Quantity);
        item.UpdatedAt = DateTimeOffset.UtcNow;
        res.Status = "Released";
        _db.InventoryTransactions.Add(new InventoryTransaction
        {
            ItemId = item.Id,
            Type = "Release",
            QuantityDelta = 0,
            Reason = "Released reservation",
            TicketId = res.TicketId,
            ActorUserId = actorId
        });
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "inventory.release", "InventoryReservation", reservationId.ToString(), ct: ct);
    }

    public async Task<InventoryListItemDto> TransferBinAsync(Guid id, TransferBinRequest request, Guid actorId, CancellationToken ct = default)
    {
        var item = await _db.InventoryItems.FirstOrDefaultAsync(i => i.Id == id && i.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Inventory item was not found.", 404);
        var previous = item.LocationBin;
        item.LocationBin = string.IsNullOrWhiteSpace(request.LocationBin) ? null : request.LocationBin.Trim();
        item.UpdatedAt = DateTimeOffset.UtcNow;
        _db.InventoryTransactions.Add(new InventoryTransaction
        {
            ItemId = item.Id,
            Type = "Transfer",
            QuantityDelta = 0,
            Reason = $"Bin {previous ?? "—"} → {item.LocationBin ?? "—"}",
            ActorUserId = actorId
        });
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "inventory.transfer", "InventoryItem", id.ToString(),
            newValue: new { previous, item.LocationBin }, ct: ct);
        return (await ListAsync(ct: ct)).First(x => x.Id == id);
    }

    public async Task<InventoryListItemDto> QuarantineAsync(Guid id, QuarantineStockRequest request, Guid actorId, CancellationToken ct = default)
    {
        if (request.Quantity == 0) throw new ValidationAppException("Quantity cannot be zero.");
        var item = await _db.InventoryItems.FirstOrDefaultAsync(i => i.Id == id && i.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Inventory item was not found.", 404);
        if (request.Quantity > 0)
        {
            if (item.Available < request.Quantity)
                throw new ValidationAppException("Not enough available stock to quarantine.");
            item.QuantityQuarantined += request.Quantity;
        }
        else
        {
            var release = Math.Abs(request.Quantity);
            if (item.QuantityQuarantined < release)
                throw new ValidationAppException("Cannot release more than quarantined quantity.");
            item.QuantityQuarantined -= release;
        }
        item.UpdatedAt = DateTimeOffset.UtcNow;
        _db.InventoryTransactions.Add(new InventoryTransaction
        {
            ItemId = item.Id,
            Type = "Quarantine",
            QuantityDelta = 0,
            Reason = string.IsNullOrWhiteSpace(request.Reason) ? "Quarantine adjustment" : request.Reason.Trim(),
            ActorUserId = actorId
        });
        await _db.SaveChangesAsync(ct);
        return (await ListAsync(ct: ct)).First(x => x.Id == id);
    }

    public async Task<InventoryListItemDto?> FindByBarcodeAsync(string code, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var c = code.Trim();
        var item = await _db.InventoryItems.AsNoTracking()
            .Include(i => i.Supplier)
            .FirstOrDefaultAsync(i => i.ArchivedAt == null &&
                (i.Barcode == c || i.Sku == c), ct);
        if (item is null) return null;
        return new InventoryListItemDto(
            item.Id, item.Sku, item.Name, item.Category, item.QuantityOnHand, item.QuantityReserved,
            item.Available, item.MinimumStock, item.SellPrice,
            item.Available <= item.MinimumStock, item.Cost, item.Supplier?.Name, item.ComponentType,
            item.QuantityQuarantined, item.LocationBin, item.Barcode);
    }

    public async Task<IReadOnlyList<InventoryReservationDto>> ListReservationsAsync(Guid? itemId = null, CancellationToken ct = default)
    {
        var q = _db.InventoryReservations.AsNoTracking().Include(r => r.Item)
            .Where(r => r.Status == "Reserved");
        if (itemId is Guid id) q = q.Where(r => r.ItemId == id);
        return await q.OrderByDescending(r => r.CreatedAt).Take(100)
            .Select(r => new InventoryReservationDto(
                r.Id, r.ItemId, r.Item.Sku, r.Item.Name, r.Quantity, r.Status,
                r.TicketId, r.PcBuildId, r.CreatedAt))
            .ToListAsync(ct);
    }
}

public sealed class PurchasingService : IPurchasingService
{
    private readonly WorkshopDbContext _db;
    private readonly IAuditService _audit;

    public PurchasingService(WorkshopDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<IReadOnlyList<SupplierDto>> ListSuppliersAsync(CancellationToken ct = default) =>
        await _db.Suppliers.AsNoTracking().Where(s => s.ArchivedAt == null).OrderBy(s => s.Name)
            .Select(s => new SupplierDto(s.Id, s.Name, s.Phone, s.Email)).ToListAsync(ct);

    public async Task<SupplierDto> UpsertSupplierAsync(UpsertSupplierRequest request, Guid actorId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) throw new ValidationAppException("Supplier name is required.");
        Supplier s;
        if (request.Id is Guid id)
        {
            s = await _db.Suppliers.FirstOrDefaultAsync(x => x.Id == id && x.ArchivedAt == null, ct)
                ?? throw new AppException("not_found", "Supplier was not found.", 404);
        }
        else
        {
            s = new Supplier();
            _db.Suppliers.Add(s);
        }
        s.Name = request.Name.Trim();
        s.Contact = request.Contact?.Trim();
        s.Phone = request.Phone?.Trim();
        s.Email = request.Email?.Trim();
        s.Website = request.Website?.Trim();
        s.AccountNumber = request.AccountNumber?.Trim();
        s.Notes = request.Notes?.Trim();
        s.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "supplier.upsert", "Supplier", s.Id.ToString(), ct: ct);
        return new SupplierDto(s.Id, s.Name, s.Phone, s.Email);
    }

    public async Task<IReadOnlyList<PurchaseOrderListItemDto>> ListPurchaseOrdersAsync(CancellationToken ct = default) =>
        await _db.PurchaseOrders.AsNoTracking().Include(p => p.Supplier)
            .Where(p => p.ArchivedAt == null)
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new PurchaseOrderListItemDto(p.Id, p.Number, p.Supplier.Name, p.Status, p.Total, p.ExpectedAt))
            .ToListAsync(ct);

    public async Task<PurchaseOrderDetailDto> GetPurchaseOrderAsync(Guid id, CancellationToken ct = default)
    {
        var po = await _db.PurchaseOrders.AsNoTracking()
            .Include(p => p.Supplier)
            .Include(p => p.Lines)
            .FirstOrDefaultAsync(p => p.Id == id && p.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Purchase order was not found.", 404);
        return MapPoDetail(po);
    }

    private static PurchaseOrderDetailDto MapPoDetail(PurchaseOrder po) =>
        new(po.Id, po.Number, po.SupplierId, po.Supplier.Name, po.Status, po.Total, po.Shipping,
            po.ExpectedAt, po.ReceivedAt,
            po.Lines.OrderBy(l => l.Description).Select(l =>
                new PurchaseOrderLineDto(l.Id, l.ItemId, l.Description, l.QuantityOrdered, l.QuantityReceived, l.UnitCost)).ToList());

    public async Task<PurchaseOrderListItemDto> CreatePurchaseOrderAsync(CreatePurchaseOrderRequest request, Guid actorId, CancellationToken ct = default)
    {
        var supplier = await _db.Suppliers.FirstOrDefaultAsync(s => s.Id == request.SupplierId && s.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Supplier was not found.", 404);
        if (request.Lines is null || request.Lines.Count == 0)
            throw new ValidationAppException("At least one PO line is required.");

        var linesTotal = request.Lines.Sum(l => l.Quantity * l.UnitCost) + request.Shipping;
        var (sub, gst, total) = MoneyGst.FromInclusiveTotal(linesTotal);
        var number = await DocumentNumbering.NextAsync(_db, "PO", ct);
        var po = new PurchaseOrder
        {
            Number = number,
            SupplierId = supplier.Id,
            Status = "Ordered",
            OrderedAt = DateTimeOffset.UtcNow,
            ExpectedAt = request.ExpectedAt,
            CreatedById = actorId,
            Shipping = request.Shipping,
            GstAmount = gst,
            Total = total
        };
        foreach (var line in request.Lines)
        {
            po.Lines.Add(new PurchaseOrderLine
            {
                ItemId = line.ItemId,
                Description = line.Description.Trim(),
                QuantityOrdered = line.Quantity,
                UnitCost = line.UnitCost
            });
        }
        _db.PurchaseOrders.Add(po);
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "po.create", "PurchaseOrder", po.Id.ToString(), newValue: new { po.Number }, ct: ct);
        return new PurchaseOrderListItemDto(po.Id, po.Number, supplier.Name, po.Status, po.Total, po.ExpectedAt);
    }

    public async Task<PurchaseOrderListItemDto> ReceiveLineAsync(Guid poId, ReceivePoLineRequest request, Guid actorId, CancellationToken ct = default)
    {
        var po = await _db.PurchaseOrders.Include(p => p.Supplier).Include(p => p.Lines)
            .FirstOrDefaultAsync(p => p.Id == poId && p.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Purchase order was not found.", 404);
        var line = po.Lines.FirstOrDefault(l => l.Id == request.LineId)
            ?? throw new AppException("not_found", "PO line was not found.", 404);
        if (request.Quantity <= 0) throw new ValidationAppException("Quantity must be positive.");
        if (line.QuantityReceived + request.Quantity > line.QuantityOrdered)
            throw new ValidationAppException("Cannot receive more than ordered.");

        line.QuantityReceived += request.Quantity;
        if (line.ItemId is Guid itemId)
        {
            var item = await _db.InventoryItems.FirstOrDefaultAsync(i => i.Id == itemId && i.ArchivedAt == null, ct);
            if (item is not null)
            {
                item.QuantityOnHand += request.Quantity;
                item.UpdatedAt = DateTimeOffset.UtcNow;
                _db.InventoryTransactions.Add(new InventoryTransaction
                {
                    ItemId = item.Id,
                    Type = "Receive",
                    QuantityDelta = request.Quantity,
                    Reason = $"PO {po.Number}",
                    ActorUserId = actorId
                });
            }
        }

        var allReceived = po.Lines.All(l => l.QuantityReceived >= l.QuantityOrdered);
        var anyReceived = po.Lines.Any(l => l.QuantityReceived > 0);
        po.Status = allReceived ? "Received" : anyReceived ? "PartiallyReceived" : po.Status;
        if (allReceived) po.ReceivedAt = DateTimeOffset.UtcNow;
        po.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "po.receive", "PurchaseOrder", po.Id.ToString(),
            newValue: new { line.Id, request.Quantity, po.Status }, ct: ct);
        return new PurchaseOrderListItemDto(po.Id, po.Number, po.Supplier.Name, po.Status, po.Total, po.ExpectedAt);
    }
}

public sealed class StocktakeService : IStocktakeService
{
    private readonly WorkshopDbContext _db;
    private readonly IAuditService _audit;

    public StocktakeService(WorkshopDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<IReadOnlyList<StocktakeListItemDto>> ListAsync(CancellationToken ct = default)
    {
        var rows = await _db.StocktakeSessions.AsNoTracking()
            .Where(s => s.ArchivedAt == null)
            .OrderByDescending(s => s.StartedAt)
            .Take(50)
            .Select(s => new
            {
                s.Id,
                s.Number,
                s.Status,
                LineCount = s.Lines.Count,
                CountedLines = s.Lines.Count(l => l.CountedQty != null),
                s.StartedAt,
                s.CompletedAt,
                s.Notes
            })
            .ToListAsync(ct);
        return rows.Select(s => new StocktakeListItemDto(
            s.Id, s.Number, s.Status, s.LineCount, s.CountedLines, s.StartedAt, s.CompletedAt, s.Notes)).ToList();
    }

    public async Task<StocktakeDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var s = await _db.StocktakeSessions.AsNoTracking()
            .Include(x => x.Lines).ThenInclude(l => l.InventoryItem)
            .FirstOrDefaultAsync(x => x.Id == id && x.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Stocktake was not found.", 404);
        return Map(s);
    }

    public async Task<StocktakeDetailDto> CreateAsync(CreateStocktakeRequest request, Guid actorId, CancellationToken ct = default)
    {
        var open = await _db.StocktakeSessions.AnyAsync(s => s.ArchivedAt == null && s.Status == "Open", ct);
        if (open)
            throw new ValidationAppException("An open stocktake already exists. Complete or cancel it first.");

        var items = await _db.InventoryItems.AsNoTracking()
            .Where(i => i.ArchivedAt == null)
            .OrderBy(i => i.Sku)
            .ToListAsync(ct);
        if (items.Count == 0)
            throw new ValidationAppException("No inventory items to count.");

        var number = await DocumentNumbering.NextAsync(_db, "STK", ct);
        var session = new StocktakeSession
        {
            Number = number,
            Status = "Open",
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            StartedById = actorId,
            StartedAt = DateTimeOffset.UtcNow
        };
        foreach (var item in items)
        {
            session.Lines.Add(new StocktakeLine
            {
                InventoryItemId = item.Id,
                ExpectedQty = item.QuantityOnHand
            });
        }
        _db.StocktakeSessions.Add(session);
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "stocktake.create", "StocktakeSession", session.Id.ToString(),
            newValue: new { session.Number, lines = session.Lines.Count }, ct: ct);
        return await GetAsync(session.Id, ct);
    }

    public async Task<StocktakeLineDto> SetCountAsync(Guid sessionId, Guid lineId, SetStocktakeCountRequest request, Guid actorId, CancellationToken ct = default)
    {
        if (request.CountedQty < 0)
            throw new ValidationAppException("Counted quantity cannot be negative.");
        var session = await _db.StocktakeSessions.Include(s => s.Lines).ThenInclude(l => l.InventoryItem)
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Stocktake was not found.", 404);
        if (session.Status != "Open")
            throw new ValidationAppException("Stocktake is not open.");
        var line = session.Lines.FirstOrDefault(l => l.Id == lineId)
            ?? throw new AppException("not_found", "Stocktake line was not found.", 404);
        line.CountedQty = request.CountedQty;
        session.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        return MapLine(line);
    }

    public async Task<StocktakeDetailDto> CompleteAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        var session = await _db.StocktakeSessions.Include(s => s.Lines).ThenInclude(l => l.InventoryItem)
            .FirstOrDefaultAsync(s => s.Id == id && s.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Stocktake was not found.", 404);
        if (session.Status != "Open")
            throw new ValidationAppException("Stocktake is not open.");
        if (session.Lines.Any(l => l.CountedQty is null))
            throw new ValidationAppException("Count every line before completing the stocktake.");

        foreach (var line in session.Lines)
        {
            var counted = line.CountedQty!.Value;
            var delta = counted - line.ExpectedQty;
            if (delta == 0) continue;
            var item = await _db.InventoryItems.FirstAsync(i => i.Id == line.InventoryItemId, ct);
            item.QuantityOnHand = counted;
            item.UpdatedAt = DateTimeOffset.UtcNow;
            _db.InventoryTransactions.Add(new InventoryTransaction
            {
                ItemId = item.Id,
                Type = "Stocktake",
                QuantityDelta = delta,
                Reason = $"Stocktake {session.Number}",
                ActorUserId = actorId
            });
        }

        session.Status = "Completed";
        session.CompletedAt = DateTimeOffset.UtcNow;
        session.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "stocktake.complete", "StocktakeSession", session.Id.ToString(),
            newValue: new { session.Number }, ct: ct);
        return await GetAsync(session.Id, ct);
    }

    public async Task<StocktakeDetailDto> CancelAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        var session = await _db.StocktakeSessions.FirstOrDefaultAsync(s => s.Id == id && s.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Stocktake was not found.", 404);
        if (session.Status != "Open")
            throw new ValidationAppException("Only open stocktakes can be cancelled.");
        session.Status = "Cancelled";
        session.CompletedAt = DateTimeOffset.UtcNow;
        session.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "stocktake.cancel", "StocktakeSession", session.Id.ToString(), ct: ct);
        return await GetAsync(session.Id, ct);
    }

    private static StocktakeDetailDto Map(StocktakeSession s) =>
        new(s.Id, s.Number, s.Status, s.Notes, s.StartedAt, s.CompletedAt,
            s.Lines.OrderBy(l => l.InventoryItem.Sku).Select(MapLine).ToList());

    private static StocktakeLineDto MapLine(StocktakeLine l) =>
        new(l.Id, l.InventoryItemId, l.InventoryItem.Sku, l.InventoryItem.Name, l.InventoryItem.LocationBin,
            l.ExpectedQty, l.CountedQty, l.CountedQty is int c ? c - l.ExpectedQty : null);
}

public sealed class NotificationService : INotificationService
{
    private readonly WorkshopDbContext _db;
    public NotificationService(WorkshopDbContext db) => _db = db;

    public async Task<IReadOnlyList<NotificationDto>> ListForUserAsync(Guid userId, CancellationToken ct = default) =>
        await _db.Notifications.AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt).Take(100)
            .Select(n => new NotificationDto(n.Id, n.Title, n.Body, n.Severity, n.Route, n.IsRead, n.CreatedAt))
            .ToListAsync(ct);

    public async Task MarkReadAsync(Guid id, Guid userId, CancellationToken ct = default)
    {
        var n = await _db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct)
            ?? throw new AppException("not_found", "Notification was not found.", 404);
        n.IsRead = true;
        await _db.SaveChangesAsync(ct);
    }

    public async Task NotifyAsync(Guid userId, string title, string body, string severity = "Info", string? route = null, CancellationToken ct = default)
    {
        _db.Notifications.Add(new AppNotification
        {
            UserId = userId,
            Title = title,
            Body = body,
            Severity = severity,
            Route = route
        });
        await _db.SaveChangesAsync(ct);
    }
}

public sealed class BookingService : IBookingService
{
    private static readonly HashSet<string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Intake", "Diagnostic", "Pickup", "Onsite", "Consult", "Repair", "Other"
    };

    private static readonly HashSet<string> AllowedStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Requested", "Confirmed", "Converted", "Cancelled", "Completed", "NoShow"
    };

    private readonly WorkshopDbContext _db;
    private readonly IAuditService _audit;
    private readonly IRepairService _repairs;

    public BookingService(WorkshopDbContext db, IAuditService audit, IRepairService repairs)
    {
        _db = db;
        _audit = audit;
        _repairs = repairs;
    }

    public async Task<IReadOnlyList<BookingDto>> ListAsync(DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct = default)
    {
        // Prefer a SQL projection so missing/soft-deleted navigations cannot NRE in Map().
        var q = _db.Bookings.AsNoTracking().AsQueryable();
        if (from is DateTimeOffset f)
        {
            var fromUtc = f.ToUniversalTime();
            q = q.Where(b => b.EndsAt >= fromUtc);
        }
        if (to is DateTimeOffset t)
        {
            var toUtc = t.ToUniversalTime();
            q = q.Where(b => b.StartsAt <= toUtc);
        }

        return await q.OrderBy(b => b.StartsAt)
            .Select(b => new BookingDto(
                b.Id,
                b.CustomerId,
                b.Customer != null ? b.Customer.DisplayName : "(deleted customer)",
                b.StaffId,
                b.Staff != null ? b.Staff.DisplayName : null,
                b.Type,
                b.Status,
                b.StartsAt,
                b.EndsAt,
                b.Notes,
                b.DeviceBrand,
                b.DeviceModel,
                b.Fault,
                b.RepairTicketId))
            .ToListAsync(ct);
    }

    public async Task<BookingDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var booking = await _db.Bookings.AsNoTracking()
            .Include(b => b.Customer)
            .Include(b => b.Staff)
            .FirstOrDefaultAsync(b => b.Id == id, ct)
            ?? throw new AppException("not_found", "Booking was not found.", 404);
        return Map(booking);
    }

    public async Task<BookingDto> CreateAsync(CreateBookingRequest request, Guid actorId, CancellationToken ct = default)
    {
        if (request.EndsAt <= request.StartsAt) throw new ValidationAppException("End must be after start.");
        var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == request.CustomerId && c.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Customer was not found.", 404);
        string? staffName = null;
        if (request.StaffId is Guid sid)
        {
            var staff = await _db.Users.FirstOrDefaultAsync(u => u.Id == sid && u.ArchivedAt == null, ct)
                ?? throw new ValidationAppException("Staff member was not found.");
            staffName = staff.DisplayName;
        }
        var booking = new Booking
        {
            CustomerId = customer.Id,
            StaffId = request.StaffId,
            Type = NormalizeType(request.Type),
            Status = NormalizeStatus(request.Status, "Confirmed"),
            StartsAt = request.StartsAt,
            EndsAt = request.EndsAt,
            Notes = request.Notes?.Trim(),
            DeviceBrand = Clean(request.DeviceBrand),
            DeviceModel = Clean(request.DeviceModel),
            Fault = Clean(request.Fault)
        };
        _db.Bookings.Add(booking);
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "booking.create", "Booking", booking.Id.ToString(), ct: ct);
        return new BookingDto(booking.Id, booking.CustomerId, customer.DisplayName, booking.StaffId, staffName, booking.Type, booking.Status, booking.StartsAt, booking.EndsAt, booking.Notes, booking.DeviceBrand, booking.DeviceModel, booking.Fault, booking.RepairTicketId);
    }

    public async Task<BookingDto> UpdateAsync(Guid id, UpdateBookingRequest request, Guid actorId, CancellationToken ct = default)
    {
        if (request.EndsAt <= request.StartsAt) throw new ValidationAppException("End must be after start.");
        var booking = await _db.Bookings.Include(b => b.Customer).Include(b => b.Staff)
            .FirstOrDefaultAsync(b => b.Id == id, ct)
            ?? throw new AppException("not_found", "Booking was not found.", 404);

        var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == request.CustomerId && c.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Customer was not found.", 404);

        string? staffName = null;
        if (request.StaffId is Guid sid)
        {
            var staff = await _db.Users.FirstOrDefaultAsync(u => u.Id == sid && u.ArchivedAt == null, ct)
                ?? throw new ValidationAppException("Staff member was not found.");
            staffName = staff.DisplayName;
            booking.StaffId = sid;
        }
        else
        {
            booking.StaffId = null;
        }

        booking.CustomerId = customer.Id;
        booking.Type = NormalizeType(request.Type);
        if (!string.Equals(booking.Status, "Converted", StringComparison.OrdinalIgnoreCase))
            booking.Status = NormalizeStatus(request.Status, booking.Status);
        booking.StartsAt = request.StartsAt;
        booking.EndsAt = request.EndsAt;
        booking.Notes = request.Notes?.Trim();
        booking.DeviceBrand = Clean(request.DeviceBrand);
        booking.DeviceModel = Clean(request.DeviceModel);
        booking.Fault = Clean(request.Fault);

        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "booking.update", "Booking", booking.Id.ToString(), ct: ct);
        return Map(booking);
    }

    public async Task<BookingDto> CancelAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        var booking = await _db.Bookings.Include(b => b.Customer).Include(b => b.Staff)
            .FirstOrDefaultAsync(b => b.Id == id, ct)
            ?? throw new AppException("not_found", "Booking was not found.", 404);
        if (string.Equals(booking.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
            return Map(booking);

        booking.Status = "Cancelled";
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "booking.cancel", "Booking", booking.Id.ToString(), ct: ct);
        return Map(booking);
    }

    public async Task<WorkshopOS.Contracts.Workshop.RepairDetailDto> ConvertToJobAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        var booking = await _db.Bookings.Include(b => b.Customer).Include(b => b.Staff)
            .FirstOrDefaultAsync(b => b.Id == id, ct)
            ?? throw new AppException("not_found", "Booking was not found.", 404);
        if (string.Equals(booking.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
            throw new ValidationAppException("Cancelled bookings cannot become a job.");
        if (booking.RepairTicketId is Guid existing)
            return await _repairs.GetAsync(existing, false, ct);

        var issue = booking.Fault ?? booking.Notes;
        if (string.IsNullOrWhiteSpace(issue))
            issue = booking.Type + " booking";
        var created = await _repairs.CreateAsync(new WorkshopOS.Contracts.Workshop.CreateRepairRequest(
            booking.CustomerId,
            null, null, null, booking.StaffId,
            issue.Trim(),
            null, null, null, null, null,
            false, false, false, false,
            null, null, null,
            booking.EndsAt,
            string.IsNullOrWhiteSpace(booking.DeviceBrand) ? null : WorkshopOS.Contracts.Workshop.DeviceCategory.Phone,
            booking.DeviceBrand,
            booking.DeviceModel,
            null, null), actorId, ct);

        booking.Status = "Converted";
        booking.RepairTicketId = created.Id;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "booking.convert", "Booking", booking.Id.ToString(), newValue: created.TicketNumber, ct: ct);
        return created;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NormalizeType(string? type)
    {
        var t = string.IsNullOrWhiteSpace(type) ? "Intake" : type.Trim();
        return AllowedTypes.Contains(t) ? AllowedTypes.First(a => a.Equals(t, StringComparison.OrdinalIgnoreCase)) : t;
    }

    private static string NormalizeStatus(string? status, string fallback)
    {
        var s = string.IsNullOrWhiteSpace(status) ? fallback : status.Trim();
        if (!AllowedStatuses.Contains(s))
            throw new ValidationAppException("Status must be Requested, Confirmed, Converted, Cancelled, Completed, or NoShow.");
        return AllowedStatuses.First(a => a.Equals(s, StringComparison.OrdinalIgnoreCase));
    }

    private static BookingDto Map(Booking b) =>
        new(b.Id, b.CustomerId, b.Customer.DisplayName, b.StaffId, b.Staff != null ? b.Staff.DisplayName : null, b.Type, b.Status, b.StartsAt, b.EndsAt, b.Notes, b.DeviceBrand, b.DeviceModel, b.Fault, b.RepairTicketId);
}

public sealed class KnowledgeService : IKnowledgeService
{
    private readonly WorkshopDbContext _db;
    private readonly IAuditService _audit;

    public KnowledgeService(WorkshopDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<IReadOnlyList<KnowledgeDto>> ListAsync(string? q, CancellationToken ct = default)
    {
        var query = _db.KnowledgeArticles.AsNoTracking().Where(a => a.ArchivedAt == null);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLowerInvariant();
            query = query.Where(a => a.Title.ToLower().Contains(term) || a.Body.ToLower().Contains(term) || (a.Tags != null && a.Tags.ToLower().Contains(term)));
        }
        return await query.OrderByDescending(a => a.UpdatedAt)
            .Select(a => new KnowledgeDto(a.Id, a.Title, a.Category, a.Body, a.Tags, a.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<KnowledgeDto> UpsertAsync(UpsertKnowledgeRequest request, Guid actorId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Body))
            throw new ValidationAppException("Title and body are required.");
        KnowledgeArticle article;
        if (request.Id is Guid id)
        {
            article = await _db.KnowledgeArticles.FirstOrDefaultAsync(a => a.Id == id && a.ArchivedAt == null, ct)
                ?? throw new AppException("not_found", "Article was not found.", 404);
        }
        else
        {
            article = new KnowledgeArticle { AuthorId = actorId };
            _db.KnowledgeArticles.Add(article);
        }
        article.Title = request.Title.Trim();
        article.Category = string.IsNullOrWhiteSpace(request.Category) ? "General" : request.Category.Trim();
        article.Body = request.Body;
        article.Tags = request.Tags?.Trim();
        article.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "knowledge.upsert", "KnowledgeArticle", article.Id.ToString(), ct: ct);
        return new KnowledgeDto(article.Id, article.Title, article.Category, article.Body, article.Tags, article.CreatedAt);
    }
}

public sealed class PcBuildService : IPcBuildService
{
    private static readonly string[] AllowedStatuses =
        ["Quoted", "Reserved", "Building", "Completed", "Sold", "Cancelled"];

    private readonly WorkshopDbContext _db;
    private readonly IAuditService _audit;

    public PcBuildService(WorkshopDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<IReadOnlyList<PcBuildListItemDto>> ListAsync(CancellationToken ct = default) =>
        await _db.PcBuilds.AsNoTracking()
            .Include(b => b.Customer)
            .Include(b => b.Parts)
            .Where(b => b.ArchivedAt == null)
            .OrderByDescending(b => b.CreatedAt)
            .Select(b => new PcBuildListItemDto(
                b.Id, b.Number, b.Name,
                b.Customer != null ? b.Customer.DisplayName : null,
                b.Status, b.CostTotal, b.SellTotal, b.SellTotal - b.CostTotal, b.Parts.Count))
            .ToListAsync(ct);

    public async Task<PcBuildDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var build = await _db.PcBuilds.AsNoTracking()
            .Include(b => b.Customer)
            .Include(b => b.Parts)
            .FirstOrDefaultAsync(b => b.Id == id && b.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "PC build was not found.", 404);
        return await MapDetailAsync(build, ct);
    }

    public async Task<PcBuildDetailDto> CreateAsync(CreatePcBuildRequest request, Guid actorId, CancellationToken ct = default)
    {
        if (request.CustomerId is Guid cid)
            _ = await _db.Customers.FirstOrDefaultAsync(c => c.Id == cid && c.ArchivedAt == null, ct)
                ?? throw new AppException("not_found", "Customer was not found.", 404);

        var status = NormalizeStatus(request.Status) ?? "Quoted";
        if (IsTerminalConsumed(status) || status == "Cancelled")
            throw new ValidationAppException("Create a build as Quoted, Reserved, or Building first.");

        var number = await DocumentNumbering.NextAsync(_db, "PCB", ct);
        var build = new PcBuild
        {
            Number = number,
            Name = string.IsNullOrWhiteSpace(request.Name) ? null : request.Name.Trim(),
            CustomerId = request.CustomerId,
            Status = status,
            UseCase = request.UseCase?.Trim(),
            Budget = request.Budget,
            Notes = request.Notes?.Trim()
        };
        _db.PcBuilds.Add(build);

        await ApplyPartsAndReservationsAsync(build, request.Parts ?? Array.Empty<PcPartInputDto>(), actorId, releaseExisting: false, ct);
        if (build.Parts.Any(p => p.InventoryItemId != null) && build.Status == "Quoted")
            build.Status = "Reserved";

        await _db.SaveChangesAsync(ct);
        await AttachReservationIdsAsync(build, ct);
        await _audit.WriteAsync(actorId, "build.create", "PcBuild", build.Id.ToString(), newValue: new { build.Number }, ct: ct);
        return await GetAsync(build.Id, ct);
    }

    public async Task<PcBuildDetailDto> UpdateAsync(Guid id, UpdatePcBuildRequest request, Guid actorId, CancellationToken ct = default)
    {
        var build = await _db.PcBuilds.Include(b => b.Parts)
            .FirstOrDefaultAsync(b => b.Id == id && b.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "PC build was not found.", 404);

        if (IsTerminalConsumed(build.Status) || build.Status == "Cancelled")
            throw new ValidationAppException("Cannot edit a completed, sold, or cancelled build.");

        if (request.CustomerId is Guid cid)
            _ = await _db.Customers.FirstOrDefaultAsync(c => c.Id == cid && c.ArchivedAt == null, ct)
                ?? throw new AppException("not_found", "Customer was not found.", 404);

        build.CustomerId = request.CustomerId;
        build.Name = string.IsNullOrWhiteSpace(request.Name) ? null : request.Name.Trim();
        build.UseCase = request.UseCase?.Trim();
        build.Budget = request.Budget;
        build.Notes = request.Notes?.Trim();

        await ApplyPartsAndReservationsAsync(build, request.Parts, actorId, releaseExisting: true, ct);

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var next = NormalizeStatus(request.Status)!;
            await ApplyStatusSideEffectsAsync(build, next, actorId, ct);
            build.Status = next;
        }
        else if (build.Parts.Any(p => p.InventoryItemId.HasValue) && build.Status == "Quoted")
        {
            build.Status = "Reserved";
        }

        build.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        await AttachReservationIdsAsync(build, ct);
        await _audit.WriteAsync(actorId, "build.update", "PcBuild", build.Id.ToString(), ct: ct);
        return await GetAsync(build.Id, ct);
    }

    public async Task<PcBuildDetailDto> UpdateStatusAsync(Guid id, UpdatePcBuildStatusRequest request, Guid actorId, CancellationToken ct = default)
    {
        var build = await _db.PcBuilds.Include(b => b.Parts)
            .FirstOrDefaultAsync(b => b.Id == id && b.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "PC build was not found.", 404);

        var next = NormalizeStatus(request.Status)
            ?? throw new ValidationAppException("Status is required.");
        await ApplyStatusSideEffectsAsync(build, next, actorId, ct);
        build.Status = next;
        build.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "build.status", "PcBuild", build.Id.ToString(), newValue: new { next }, ct: ct);
        return await GetAsync(build.Id, ct);
    }

    public async Task DeleteAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        var build = await _db.PcBuilds.Include(b => b.Parts)
            .FirstOrDefaultAsync(b => b.Id == id && b.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "PC build was not found.", 404);

        await ReleaseBuildReservationsAsync(build, actorId, ct);
        build.Status = "Cancelled";
        build.ArchivedAt = DateTimeOffset.UtcNow;
        build.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "build.delete", "PcBuild", build.Id.ToString(), ct: ct);
    }

    private async Task ApplyStatusSideEffectsAsync(PcBuild build, string next, Guid actorId, CancellationToken ct)
    {
        if (next == build.Status) return;

        if (next == "Cancelled")
        {
            await ReleaseBuildReservationsAsync(build, actorId, ct);
            return;
        }

        if (IsTerminalConsumed(next))
        {
            await ConsumeBuildReservationsAsync(build, actorId, ct);
            return;
        }

        if (IsTerminalConsumed(build.Status) || build.Status == "Cancelled")
            throw new ValidationAppException($"Cannot move a {build.Status} build to {next}.");
    }

    private async Task ApplyPartsAndReservationsAsync(
        PcBuild build,
        IReadOnlyList<PcPartInputDto> parts,
        Guid actorId,
        bool releaseExisting,
        CancellationToken ct)
    {
        if (releaseExisting)
            await ReleaseBuildReservationsAsync(build, actorId, ct);

        if (build.Parts.Count > 0)
        {
            _db.PcBuildParts.RemoveRange(build.Parts);
            build.Parts.Clear();
        }

        // Aggregate demand per inventory item so exclusivity is checked up front.
        var demand = new Dictionary<Guid, int>();
        foreach (var p in parts)
        {
            if (p.InventoryItemId is not Guid iid) continue;
            var qty = p.Quantity <= 0 ? 1 : p.Quantity;
            demand[iid] = demand.GetValueOrDefault(iid) + qty;
        }

        var items = new Dictionary<Guid, InventoryItem>();
        foreach (var (itemId, needed) in demand)
        {
            var item = await _db.InventoryItems.FirstOrDefaultAsync(i => i.Id == itemId && i.ArchivedAt == null, ct)
                ?? throw new AppException("not_found", "Inventory item was not found.", 404);
            if (item.Available < needed)
                throw new ValidationAppException(
                    $"Insufficient available stock for '{item.Sku}' ({item.Available} available, {needed} needed). Already reserved elsewhere.");
            items[itemId] = item;
        }

        foreach (var p in parts)
        {
            var category = PcComponentTypes.Normalize(p.Category);
            var qty = p.Quantity <= 0 ? 1 : p.Quantity;
            var name = string.IsNullOrWhiteSpace(p.Name) ? category : p.Name.Trim();
            Guid? itemId = p.InventoryItemId;
            var cost = p.Cost;
            var sell = p.SellPrice;

            if (itemId is Guid iid)
            {
                var item = items[iid];
                if (!string.Equals(item.ComponentType, category, StringComparison.OrdinalIgnoreCase) &&
                    item.ComponentType != PcComponentTypes.Other)
                {
                    throw new ValidationAppException(
                        $"Inventory item '{item.Sku}' is typed as {item.ComponentType}, not {category}.");
                }

                if (cost == 0) cost = item.Cost;
                if (sell == 0) sell = item.SellPrice;
                if (string.IsNullOrWhiteSpace(p.Name)) name = item.Name;

                item.QuantityReserved += qty;
                item.UpdatedAt = DateTimeOffset.UtcNow;
                _db.InventoryReservations.Add(new InventoryReservation
                {
                    ItemId = item.Id,
                    PcBuildId = build.Id,
                    Quantity = qty,
                    Status = "Reserved"
                });
                _db.InventoryTransactions.Add(new InventoryTransaction
                {
                    ItemId = item.Id,
                    Type = "Reserve",
                    QuantityDelta = 0,
                    Reason = $"Reserved {qty} for PC build {build.Number}",
                    ActorUserId = actorId
                });
            }

            build.Parts.Add(new PcBuildPart
            {
                Category = category,
                Name = name,
                InventoryItemId = itemId,
                Quantity = qty,
                Cost = cost,
                SellPrice = sell
            });
        }

        RecalcTotals(build);
    }

    private async Task AttachReservationIdsAsync(PcBuild build, CancellationToken ct)
    {
        var reservations = await _db.InventoryReservations
            .Where(r => r.PcBuildId == build.Id && r.Status == "Reserved")
            .OrderBy(r => r.CreatedAt)
            .ToListAsync(ct);
        if (reservations.Count == 0) return;

        var tracked = await _db.PcBuilds.Include(b => b.Parts)
            .FirstAsync(b => b.Id == build.Id, ct);
        var unused = reservations.ToList();
        foreach (var part in tracked.Parts.Where(p => p.InventoryItemId.HasValue).OrderBy(p => p.Category))
        {
            var match = unused.FirstOrDefault(r => r.ItemId == part.InventoryItemId && r.Quantity == part.Quantity);
            if (match is null) continue;
            part.ReservationId = match.Id;
            unused.Remove(match);
        }
        await _db.SaveChangesAsync(ct);
    }

    private async Task ReleaseBuildReservationsAsync(PcBuild build, Guid actorId, CancellationToken ct)
    {
        var reservations = await _db.InventoryReservations
            .Include(r => r.Item)
            .Where(r => r.PcBuildId == build.Id && r.Status == "Reserved")
            .ToListAsync(ct);

        foreach (var res in reservations)
        {
            res.Item.QuantityReserved = Math.Max(0, res.Item.QuantityReserved - res.Quantity);
            res.Item.UpdatedAt = DateTimeOffset.UtcNow;
            res.Status = "Released";
            _db.InventoryTransactions.Add(new InventoryTransaction
            {
                ItemId = res.ItemId,
                Type = "Release",
                QuantityDelta = 0,
                Reason = $"Released from PC build {build.Number}",
                ActorUserId = actorId
            });
        }

        foreach (var part in build.Parts)
            part.ReservationId = null;

        if (reservations.Count > 0)
            await _db.SaveChangesAsync(ct);
    }

    private async Task ConsumeBuildReservationsAsync(PcBuild build, Guid actorId, CancellationToken ct)
    {
        var reservations = await _db.InventoryReservations
            .Include(r => r.Item)
            .Where(r => r.PcBuildId == build.Id && r.Status == "Reserved")
            .ToListAsync(ct);

        foreach (var res in reservations)
        {
            if (res.Item.QuantityOnHand < res.Quantity)
                throw new ValidationAppException($"On-hand stock insufficient to complete build for '{res.Item.Sku}'.");

            res.Item.QuantityOnHand -= res.Quantity;
            res.Item.QuantityReserved = Math.Max(0, res.Item.QuantityReserved - res.Quantity);
            res.Item.UpdatedAt = DateTimeOffset.UtcNow;
            res.Status = "Consumed";
            _db.InventoryTransactions.Add(new InventoryTransaction
            {
                ItemId = res.ItemId,
                Type = "Consume",
                QuantityDelta = -res.Quantity,
                Reason = $"Consumed for PC build {build.Number}",
                ActorUserId = actorId
            });
        }

        if (reservations.Count > 0)
            await _db.SaveChangesAsync(ct);
    }

    private static void RecalcTotals(PcBuild build)
    {
        build.CostTotal = build.Parts.Sum(p => p.Cost * p.Quantity);
        build.SellTotal = build.Parts.Sum(p => p.SellPrice * p.Quantity);
    }

    private static bool IsTerminalConsumed(string status) =>
        status is "Completed" or "Sold";

    private static string? NormalizeStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return null;
        var trimmed = status.Trim();
        foreach (var s in AllowedStatuses)
        {
            if (string.Equals(s, trimmed, StringComparison.OrdinalIgnoreCase))
                return s;
        }
        throw new ValidationAppException($"Unknown build status '{status}'. Use: {string.Join(", ", AllowedStatuses)}");
    }

    private async Task<PcBuildDetailDto> MapDetailAsync(PcBuild build, CancellationToken ct)
    {
        var itemIds = build.Parts.Where(p => p.InventoryItemId.HasValue).Select(p => p.InventoryItemId!.Value).Distinct().ToList();
        var skus = itemIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _db.InventoryItems.AsNoTracking()
                .Where(i => itemIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, i => i.Sku, ct);

        return new PcBuildDetailDto(
            build.Id, build.Number, build.Name, build.CustomerId,
            build.Customer?.DisplayName,
            build.Status, build.UseCase, build.Budget, build.Notes,
            build.CostTotal, build.SellTotal, build.SellTotal - build.CostTotal,
            build.Parts.Select(p => new PcBuildPartDto(
                p.Id, p.Category, p.Name, p.InventoryItemId,
                p.InventoryItemId is Guid iid && skus.TryGetValue(iid, out var sku) ? sku : null,
                p.Quantity, p.Cost, p.SellPrice, p.ReservationId)).ToList());
    }
}

public sealed class UsedTechService : IUsedTechService
{
    /// <summary>Full refurb + store lifecycle (WordPress/Sell Your Tech). Canonical casing returned.</summary>
    private static readonly string[] AllowedStatuses =
    [
        "Purchased", "Inspection", "Parts Required", "Repair", "Testing", "Cleaning",
        "Final Quality Check", "Ready for Sale", "Listed", "Reserved", "Sold", "Parts Only",
        // Legacy aliases kept for existing Windows client rows
        "In stock", "Refurbishing"
    ];
    private static readonly string[] AllowedConditions =
        ["New refurbished", "Excellent", "Good", "Fair", "A", "B", "C", "D"];

    private readonly WorkshopDbContext _db;
    private readonly IAuditService _audit;

    public UsedTechService(WorkshopDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<IReadOnlyList<UsedDeviceDto>> ListAsync(string? q = null, string? status = null, CancellationToken ct = default)
    {
        var query = _db.UsedDevices.AsNoTracking().Where(d => d.ArchivedAt == null);

        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("All", StringComparison.OrdinalIgnoreCase))
            query = query.Where(d => d.Status == status.Trim());

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLowerInvariant();
            query = query.Where(d =>
                d.Summary.ToLower().Contains(term) ||
                (d.Brand != null && d.Brand.ToLower().Contains(term)) ||
                (d.Model != null && d.Model.ToLower().Contains(term)) ||
                (d.Category != null && d.Category.ToLower().Contains(term)) ||
                (d.Serial != null && d.Serial.ToLower().Contains(term)) ||
                (d.Imei != null && d.Imei.ToLower().Contains(term)) ||
                (d.Colour != null && d.Colour.ToLower().Contains(term)) ||
                (d.StorageCapacity != null && d.StorageCapacity.ToLower().Contains(term)) ||
                (d.Source != null && d.Source.ToLower().Contains(term)) ||
                (d.Notes != null && d.Notes.ToLower().Contains(term)));
        }

        var rows = await query.OrderByDescending(d => d.CreatedAt).ToListAsync(ct);
        return rows.Select(MapList).ToList();
    }

    public async Task<UsedDeviceDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var d = await _db.UsedDevices.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Used device was not found.", 404);
        return await MapDetailAsync(d, ct);
    }

    public async Task<UsedDeviceDetailDto> CreateAsync(CreateUsedDeviceRequest request, Guid actorId, CancellationToken ct = default)
    {
        var brand = Norm(request.Brand);
        var model = Norm(request.Model);
        var summary = BuildSummary(request.Summary, brand, model, request.Category, request.StorageCapacity);
        if (string.IsNullOrWhiteSpace(summary))
            throw new ValidationAppException("Brand/model or summary is required.");

        var condition = NormalizeCondition(request.ConditionGrade);
        var status = string.IsNullOrWhiteSpace(request.Status) ? "Purchased" : NormalizeStatus(request.Status);

        var stockId = await NextRefurbStockIdAsync(ct);
        var d = new UsedDevice
        {
            Summary = summary,
            Brand = brand,
            Model = model,
            Category = Norm(request.Category),
            Serial = Norm(request.Serial),
            Imei = Norm(request.Imei),
            Colour = Norm(request.Colour),
            StorageCapacity = Norm(request.StorageCapacity),
            Specs = Norm(request.Specs),
            ConditionGrade = condition,
            Status = status,
            PurchasePrice = request.PurchasePrice,
            ExpectedResale = request.AskingPrice,
            ExpectedRepairCost = request.PartsCost,
            Faults = Norm(request.Faults),
            Notes = Norm(request.Notes),
            Source = Norm(request.Source),
            SellerCustomerId = request.SellerCustomerId,
            CustomerId = request.CustomerId,
            RepairTicketId = request.RepairTicketId,
            StockId = stockId,
            Sku = stockId,
            PurchaseDate = DateTimeOffset.UtcNow,
            BatteryHealthPercent = NormalizeBattery(request.BatteryHealthPercent),
            FunctionalGrade = Norm(request.FunctionalGrade),
            IsPartsOnly = request.IsPartsOnly
        };
        _db.UsedDevices.Add(d);
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "used.create", "UsedDevice", d.Id.ToString(), ct: ct);
        return await MapDetailAsync(d, ct);
    }

    public async Task<UsedDeviceDetailDto> UpdateAsync(Guid id, UpdateUsedDeviceRequest request, Guid actorId, CancellationToken ct = default)
    {
        var d = await _db.UsedDevices.FirstOrDefaultAsync(x => x.Id == id && x.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Used device was not found.", 404);

        var brand = Norm(request.Brand);
        var model = Norm(request.Model);
        var summary = BuildSummary(request.Summary, brand, model, request.Category, request.StorageCapacity);
        if (string.IsNullOrWhiteSpace(summary))
            throw new ValidationAppException("Brand/model or summary is required.");

        d.Summary = summary;
        d.Brand = brand;
        d.Model = model;
        d.Category = Norm(request.Category);
        d.Serial = Norm(request.Serial);
        d.Imei = Norm(request.Imei);
        d.Colour = Norm(request.Colour);
        d.StorageCapacity = Norm(request.StorageCapacity);
        d.Specs = Norm(request.Specs);
        d.ConditionGrade = NormalizeCondition(request.ConditionGrade);
        d.Status = NormalizeStatus(request.Status);
        d.PurchasePrice = request.PurchasePrice;
        d.ExpectedResale = request.AskingPrice;
        d.ExpectedRepairCost = request.PartsCost;
        d.ActualSalePrice = request.ActualSalePrice;
        d.Faults = Norm(request.Faults);
        d.Notes = Norm(request.Notes);
        d.Source = Norm(request.Source);
        d.SellerCustomerId = request.SellerCustomerId;
        d.CustomerId = request.CustomerId;
        d.RepairTicketId = request.RepairTicketId;
        d.BatteryHealthPercent = NormalizeBattery(request.BatteryHealthPercent);
        d.FunctionalGrade = Norm(request.FunctionalGrade);
        d.IsPartsOnly = request.IsPartsOnly;
        d.UpdatedAt = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "used.update", "UsedDevice", id.ToString(), ct: ct);
        return await MapDetailAsync(d, ct);
    }

    private static int? NormalizeBattery(int? pct)
    {
        if (pct is null) return null;
        if (pct < 0 || pct > 100)
            throw new ValidationAppException("Battery health must be between 0 and 100, or left blank when untested.");
        return pct;
    }

    public async Task<UsedDeviceDetailDto> UpdateStatusAsync(Guid id, UpdateUsedStatusRequest request, Guid actorId, CancellationToken ct = default)
    {
        var d = await _db.UsedDevices.FirstOrDefaultAsync(x => x.Id == id && x.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Used device was not found.", 404);
        var next = NormalizeStatus(request.Status);
        // Phase 1: security-check completeness is reported on the detail DTO; hard gating ships in Phase 3 once the inspection UI is live.
        d.Status = next;
        if (request.ActualSalePrice is decimal sale) d.ActualSalePrice = sale;
        if (next == "Listed" && d.ListedAt is null) d.ListedAt = DateTimeOffset.UtcNow;
        if (next == "Sold")
        {
            d.SoldAt ??= DateTimeOffset.UtcNow;
            if (request.ActualSalePrice is decimal soldPrice) d.ActualSalePrice = soldPrice;
        }

        d.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "used.status", "UsedDevice", id.ToString(), newValue: d.Status, ct: ct);
        return await MapDetailAsync(d, ct);
    }

    private static UsedDeviceDto MapList(UsedDevice d)
    {
        var total = d.TotalCost;
        var margin = d.ActualSalePrice.HasValue
            ? d.ActualSalePrice.Value - total
            : d.ExpectedResale - total;
        return new UsedDeviceDto(
            d.Id, d.Summary, d.Brand, d.Model, d.Category, d.Status, d.ConditionGrade,
            d.PurchasePrice, d.ExpectedRepairCost, total, d.ExpectedResale, d.ActualSalePrice, margin,
            d.Serial, d.Colour, d.StorageCapacity, d.StockId, d.LocationBin, d.IsPartsOnly);
    }

    private async Task<UsedDeviceDetailDto> MapDetailAsync(UsedDevice d, CancellationToken ct)
    {
        string? sellerName = null;
        string? customerName = null;
        string? ticketNumber = null;

        if (d.SellerCustomerId is Guid sellerId)
            sellerName = await _db.Customers.AsNoTracking()
                .Where(c => c.Id == sellerId).Select(c => c.DisplayName).FirstOrDefaultAsync(ct);
        if (d.CustomerId is Guid customerId)
            customerName = await _db.Customers.AsNoTracking()
                .Where(c => c.Id == customerId).Select(c => c.DisplayName).FirstOrDefaultAsync(ct);
        if (d.RepairTicketId is Guid ticketId)
            ticketNumber = await _db.RepairTickets.AsNoTracking()
                .Where(t => t.Id == ticketId).Select(t => t.TicketNumber).FirstOrDefaultAsync(ct);

        var total = d.TotalCost;
        var margin = d.ActualSalePrice.HasValue
            ? d.ActualSalePrice.Value - total
            : d.ExpectedResale - total;

        var securityComplete = d.IsPartsOnly ||
            (d.OwnershipDeclared && d.FactoryResetConfirmed && d.DataSanitisedConfirmed &&
             (d.FindMyRemoved || string.Equals(d.ActivationLockStatus, "Cleared", StringComparison.OrdinalIgnoreCase) ||
              string.Equals(d.ActivationLockStatus, "Not Applicable", StringComparison.OrdinalIgnoreCase)));

        return new UsedDeviceDetailDto(
            d.Id, d.Summary, d.Brand, d.Model, d.Category,
            d.Serial, d.Imei, d.Colour, d.StorageCapacity, d.Specs,
            d.Status, d.ConditionGrade,
            d.PurchasePrice, d.ExpectedRepairCost, total, d.ExpectedResale, d.ActualSalePrice, margin,
            d.Faults, d.Notes, d.Source,
            d.SellerCustomerId, sellerName,
            d.CustomerId, customerName,
            d.RepairTicketId, ticketNumber,
            d.CreatedAt, d.UpdatedAt,
            d.StockId, d.Sku, d.LocationBin, d.AssignedTechnicianId, d.AcquisitionLeadId,
            d.IsPartsOnly, d.FunctionalGrade, d.BatteryHealthPercent,
            new UsedDeviceSecurityDto(
                d.OwnershipDeclared, d.OwnershipEvidenceOnFile, d.ActivationLockStatus, d.FindMyRemoved,
                d.FrpStatus, d.CarrierLockStatus, d.LostStolenStatus, d.FactoryResetConfirmed,
                d.DataSanitisedConfirmed, d.SecurityCheckNotes, securityComplete),
            new UsedDeviceCostBreakdownDto(
                d.PurchasePrice, d.ExpectedRepairCost, d.LabourCost, d.ShippingInCost, d.ShippingOutCost,
                d.PackagingCost, d.MarketplaceFees, d.PaymentFees, d.WarrantyAllowance, total,
                d.ExpectedResale, d.ActualSalePrice,
                d.ActualSalePrice.HasValue ? null : d.ExpectedResale - total,
                d.ActualSalePrice.HasValue ? d.ActualSalePrice.Value - total : null));
    }

    private async Task<string> NextRefurbStockIdAsync(CancellationToken ct)
    {
        var key = "doc:RFB:stock";
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var seq = await _db.DocumentSequences.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (seq is null)
        {
            seq = new DocumentSequence { Key = key, Year = DateTime.UtcNow.Year, NextValue = 1 };
            _db.DocumentSequences.Add(seq);
        }

        var value = seq.NextValue++;
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        _db.Entry(seq).State = EntityState.Detached;
        return $"TB-RFB-{value:D5}";
    }

    private static string BuildSummary(string? summary, string? brand, string? model, string? category, string? storage)
    {
        if (!string.IsNullOrWhiteSpace(summary)) return summary.Trim();
        var parts = new[] { brand, model, storage, category }
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!.Trim());
        return string.Join(" ", parts);
    }

    private static string NormalizeCondition(string? value)
    {
        var v = string.IsNullOrWhiteSpace(value) ? "Good" : value.Trim();
        var match = AllowedConditions.FirstOrDefault(a => a.Equals(v, StringComparison.OrdinalIgnoreCase));
        return match ?? (v.Length <= 32 ? v : v[..32]);
    }

    private static string NormalizeStatus(string? value)
    {
        var v = string.IsNullOrWhiteSpace(value) ? "Purchased" : value.Trim();
        if (v.Equals("Listed for sale", StringComparison.OrdinalIgnoreCase)) return "Listed";
        if (v.Equals("In stock", StringComparison.OrdinalIgnoreCase)) return "Ready for Sale";
        if (v.Equals("Refurbishing", StringComparison.OrdinalIgnoreCase)) return "Repair";
        if (v.Equals("Final QC", StringComparison.OrdinalIgnoreCase)) return "Final Quality Check";
        var match = AllowedStatuses.FirstOrDefault(a => a.Equals(v, StringComparison.OrdinalIgnoreCase));
        if (match is null)
            throw new ValidationAppException(
                "Status must be one of: Purchased, Inspection, Parts Required, Repair, Testing, Cleaning, Final Quality Check, Ready for Sale, Listed, Reserved, Sold, Parts Only.");
        return match;
    }

    private static string? Norm(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class QaService : IQaService
{
    private static readonly string[] DefaultItems =
    [
        "Powers on",
        "Touchscreen / display",
        "Buttons / ports",
        "Wi-Fi / connectivity",
        "Camera / speakers",
        "No residual damage noted",
        "Customer data / passcode cleared if required"
    ];

    private readonly WorkshopDbContext _db;
    public QaService(WorkshopDbContext db) => _db = db;

    public async Task EnsureDefaultChecklistAsync(Guid ticketId, CancellationToken ct = default)
    {
        var ticket = await _db.RepairTickets.Include(t => t.Status)
            .FirstOrDefaultAsync(t => t.Id == ticketId && t.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Repair was not found.", 404);

        // Seed whenever empty so WinUI QA can run before the job reaches testing.
        if (await _db.QaChecklists.AnyAsync(q => q.TicketId == ticketId, ct))
            return;

        var order = 0;
        foreach (var item in DefaultItems)
        {
            _db.QaChecklists.Add(new QaChecklist
            {
                TicketId = ticketId,
                Item = item,
                Result = "NotTested",
                SortOrder = order++
            });
        }
        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<QaItemDto>> ListForTicketAsync(Guid ticketId, CancellationToken ct = default)
    {
        await EnsureDefaultChecklistAsync(ticketId, ct);
        return await _db.QaChecklists.AsNoTracking()
            .Where(q => q.TicketId == ticketId)
            .OrderBy(q => q.SortOrder)
            .Select(q => new QaItemDto(q.Id, q.Item, q.Result, q.SortOrder))
            .ToListAsync(ct);
    }

    public async Task<QaItemDto> SetResultAsync(Guid ticketId, Guid itemId, string result, Guid actorId, CancellationToken ct = default)
    {
        var allowed = new[] { "Pass", "Fail", "NotApplicable", "NotTested" };
        if (!allowed.Contains(result, StringComparer.OrdinalIgnoreCase))
            throw new ValidationAppException("Invalid QA result.");
        var row = await _db.QaChecklists.FirstOrDefaultAsync(q => q.Id == itemId && q.TicketId == ticketId, ct)
            ?? throw new AppException("not_found", "QA item was not found.", 404);
        row.Result = allowed.First(a => a.Equals(result, StringComparison.OrdinalIgnoreCase));
        await _db.SaveChangesAsync(ct);
        return new QaItemDto(row.Id, row.Item, row.Result, row.SortOrder);
    }
}

public sealed class ReportService : IReportService
{
    private readonly WorkshopDbContext _db;
    public ReportService(WorkshopDbContext db) => _db = db;

    public async Task<ReportSummaryDto> SummaryAsync(DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct = default)
    {
        var end = to ?? DateTimeOffset.UtcNow;
        var start = from ?? end.AddDays(-30);

        var payments = await _db.Payments.AsNoTracking()
            .Where(p => p.PaidAt >= start && p.PaidAt <= end).ToListAsync(ct);
        var revenue = payments.Sum(p => p.Amount);
        var cogs = await _db.InventoryTransactions.AsNoTracking().Include(t => t.Item)
            .Where(t => t.CreatedAt >= start && t.CreatedAt <= end && t.QuantityDelta < 0)
            .SumAsync(t => (decimal?)(Math.Abs(t.QuantityDelta) * t.Item.Cost), ct) ?? 0m;
        var hasConsumeTx = await _db.InventoryTransactions.AsNoTracking()
            .AnyAsync(t => t.CreatedAt >= start && t.CreatedAt <= end && t.QuantityDelta < 0, ct);
        var cogsKnown = hasConsumeTx;
        var cogsNote = cogsKnown
            ? null
            : "No stock-consume costs in this period — COGS shown as $0 (not estimated). Gross profit equals revenue until inventory costs are recorded.";

        var completed = await _db.RepairTickets.AsNoTracking()
            .CountAsync(t => t.ArchivedAt == null && t.CompletedAt >= start && t.CompletedAt <= end, ct);
        var opened = await _db.RepairTickets.AsNoTracking()
            .CountAsync(t => t.ArchivedAt == null && t.CreatedAt >= start && t.CreatedAt <= end, ct);

        var byStatus = await _db.RepairTickets.AsNoTracking().Include(t => t.Status)
            .Where(t => t.ArchivedAt == null && t.CreatedAt >= start && t.CreatedAt <= end)
            .GroupBy(t => t.Status.Name)
            .Select(g => new NamedCountDto(g.Key, g.Count()))
            .ToListAsync(ct);

        var byMethod = payments.GroupBy(p => p.Method)
            .Select(g => new NamedMoneyDto(g.Key, g.Sum(x => x.Amount)))
            .OrderByDescending(x => x.Amount).ToList();

        return new ReportSummaryDto(start, end, revenue, cogs, revenue - cogs, completed, opened, byStatus, byMethod, cogsKnown, cogsNote);
    }
}

public sealed class AiService : IAiService
{
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _http;
    private readonly WorkshopDbContext _db;

    public AiService(IConfiguration config, IHttpClientFactory http, WorkshopDbContext db)
    {
        _config = config;
        _http = http;
        _db = db;
    }

    public async Task<AiAssistResponse> AssistAsync(AiAssistRequest request, Guid actorId, CancellationToken ct = default)
    {
        var enabled = _config.GetValue("Integrations:Ollama:Enabled", false);
        var baseUrl = _config["Integrations:Ollama:BaseUrl"] ?? "http://127.0.0.1:11434";
        var model = _config["Integrations:Ollama:Model"] ?? "llama3.2";
        const string disclaimer = "AI suggestions must be reviewed before applying. WorkshopOS never auto-applies AI output.";

        if (!enabled)
        {
            return new AiAssistResponse(false, "none",
                "AI assistant is disabled. Set Integrations:Ollama:Enabled=true and run a local Ollama instance to enable.",
                disclaimer);
        }

        if (string.IsNullOrWhiteSpace(request.Prompt))
            throw new ValidationAppException("Prompt is required.");

        var context = "";
        if (request.TicketId is Guid tid)
        {
            var ticket = await _db.RepairTickets.AsNoTracking().Include(t => t.Customer).Include(t => t.Device)
                .FirstOrDefaultAsync(t => t.Id == tid, ct);
            if (ticket is not null)
                context = $"Ticket {ticket.TicketNumber}: {ticket.ReportedIssue}. Diagnosis: {ticket.Diagnosis}. Customer: {ticket.Customer.DisplayName}.";
        }

        try
        {
            var client = _http.CreateClient("ollama");
            client.Timeout = TimeSpan.FromSeconds(60);
            var payload = new
            {
                model,
                prompt = string.IsNullOrEmpty(context) ? request.Prompt : $"{context}\n\nUser request: {request.Prompt}",
                stream = false
            };
            using var response = await client.PostAsJsonAsync($"{baseUrl.TrimEnd('/')}/api/generate", payload, ct);
            if (!response.IsSuccessStatusCode)
            {
                var err = await response.Content.ReadAsStringAsync(ct);
                return new AiAssistResponse(true, "ollama",
                    $"Ollama request failed ({(int)response.StatusCode}): {Truncate(err, 400)}",
                    disclaimer);
            }
            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var output = doc.RootElement.TryGetProperty("response", out var r) ? r.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(output))
                return new AiAssistResponse(true, "ollama", "Ollama returned an empty response.", disclaimer);
            return new AiAssistResponse(true, "ollama", output.Trim(), disclaimer);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new AiAssistResponse(true, "ollama",
                $"Could not reach Ollama at {baseUrl}: {ex.Message}",
                disclaimer);
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}

public sealed class BackupService : IBackupService
{
    private readonly WorkshopDbContext _db;
    private readonly IConfiguration _config;
    private readonly IAuditService _audit;

    public BackupService(WorkshopDbContext db, IConfiguration config, IAuditService audit)
    {
        _db = db;
        _config = config;
        _audit = audit;
    }

    public async Task<IReadOnlyList<BackupDto>> ListAsync(CancellationToken ct = default) =>
        await _db.BackupRecords.AsNoTracking().OrderByDescending(b => b.StartedAt).Take(50)
            .Select(b => new BackupDto(b.Id, b.Type, b.Status, b.Path, b.StartedAt, b.FinishedAt,
                b.Method, b.SizeBytes, b.Verified, b.Sha256, b.Detail))
            .ToListAsync(ct);

    public async Task<BackupDto> CreateAsync(Guid actorId, CancellationToken ct = default)
    {
        var dir = Environment.GetEnvironmentVariable("BACKUP_DIR");
        if (string.IsNullOrWhiteSpace(dir))
            dir = _config["Backup:Directory"];
        if (string.IsNullOrWhiteSpace(dir))
            dir = Path.Combine(Path.GetTempPath(), "workshopos-backups");
        Directory.CreateDirectory(dir);

        var started = DateTimeOffset.UtcNow;
        var stamp = started.ToString("yyyyMMdd-HHmmss");
        var record = new BackupRecord
        {
            Type = "Manual",
            Status = "Running",
            StartedById = actorId,
            StartedAt = started
        };
        _db.BackupRecords.Add(record);
        await _db.SaveChangesAsync(ct);

        try
        {
            var pgPath = Path.Combine(dir, $"workshopos-backup-{stamp}.dump");
            var (pgOk, pgDetail) = await TryPgDumpAsync(pgPath, ct);
            string path;
            string method;
            string detail;
            if (pgOk)
            {
                path = pgPath;
                method = "pg_dump";
                detail = pgDetail;
            }
            else
            {
                path = Path.Combine(dir, $"workshopos-backup-{stamp}.json.gz");
                await WriteLogicalDumpAsync(path, actorId, started, ct);
                method = "LogicalJsonGzip";
                detail = string.IsNullOrWhiteSpace(pgDetail)
                    ? "Logical JSON gzip dump (pg_dump unavailable)."
                    : $"Logical JSON gzip dump. pg_dump skipped: {pgDetail}";
            }

            var info = new FileInfo(path);
            if (!info.Exists || info.Length <= 0)
                throw new InvalidOperationException("Backup file was not written or is empty.");

            var hash = await Sha256FileAsync(path, ct);
            record.Path = path;
            record.Method = method;
            record.SizeBytes = info.Length;
            record.Sha256 = hash;
            record.Verified = await VerifyBackupFileAsync(path, hash, ct);
            record.Status = record.Verified ? "Completed" : "Failed";
            record.Detail = record.Verified
                ? detail
                : "File written but verification failed (hash/size mismatch).";
            record.FinishedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(ct);

            if (!record.Verified)
                throw new AppException("backup_unverified", "Backup file failed verification.", 500);

            await _audit.WriteAsync(actorId, "backup.create", "BackupRecord", record.Id.ToString(),
                newValue: new { path, method, record.SizeBytes, record.Sha256, record.Verified }, ct: ct);
        }
        catch (Exception ex) when (ex is not AppException)
        {
            record.Status = "Failed";
            record.Detail = ex.Message;
            record.FinishedAt = DateTimeOffset.UtcNow;
            record.Verified = false;
            await _db.SaveChangesAsync(ct);
            throw new AppException("backup_failed", $"Backup failed: {ex.Message}", 500);
        }

        return MapBackup(record);
    }

    private static BackupDto MapBackup(BackupRecord b) =>
        new(b.Id, b.Type, b.Status, b.Path, b.StartedAt, b.FinishedAt, b.Method, b.SizeBytes, b.Verified, b.Sha256, b.Detail);

    private async Task<(bool Ok, string Detail)> TryPgDumpAsync(string path, CancellationToken ct)
    {
        var cs = _config.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(cs))
            return (false, "ConnectionStrings:Default missing.");

        try
        {
            var builder = new Npgsql.NpgsqlConnectionStringBuilder(cs);
            var pgDump = FindOnPath("pg_dump");
            if (pgDump is null)
                return (false, "pg_dump not found on PATH (install postgresql-client on the API host).");

            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = pgDump,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-h");
            psi.ArgumentList.Add(string.IsNullOrWhiteSpace(builder.Host) ? "127.0.0.1" : builder.Host);
            psi.ArgumentList.Add("-p");
            psi.ArgumentList.Add(builder.Port.ToString());
            psi.ArgumentList.Add("-U");
            psi.ArgumentList.Add(builder.Username ?? "workshopos");
            psi.ArgumentList.Add("-d");
            psi.ArgumentList.Add(builder.Database ?? "workshopos");
            psi.ArgumentList.Add("-F");
            psi.ArgumentList.Add("c");
            psi.ArgumentList.Add("-f");
            psi.ArgumentList.Add(path);
            if (!string.IsNullOrEmpty(builder.Password))
                psi.Environment["PGPASSWORD"] = builder.Password;

            using var proc = System.Diagnostics.Process.Start(psi)
                ?? throw new InvalidOperationException("Failed to start pg_dump.");
            var stderr = await proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);
            if (proc.ExitCode != 0)
                return (false, $"pg_dump exit {proc.ExitCode}: {Truncate(stderr, 240)}");
            return (true, "Custom-format pg_dump completed.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private async Task WriteLogicalDumpAsync(string path, Guid actorId, DateTimeOffset started, CancellationToken ct)
    {
        var payload = new
        {
            product = "WorkshopOS",
            format = "LogicalJsonGzip",
            startedAt = started,
            actorId,
            database = _db.Database.GetDbConnection().Database,
            note = "Logical export when pg_dump is unavailable. Prefer pg_dump for full disaster recovery.",
            counts = new
            {
                customers = await _db.Customers.AsNoTracking().CountAsync(ct),
                repairs = await _db.RepairTickets.AsNoTracking().CountAsync(ct),
                inventory = await _db.InventoryItems.AsNoTracking().CountAsync(ct),
                invoices = await _db.Invoices.AsNoTracking().CountAsync(ct),
                quotes = await _db.Quotes.AsNoTracking().CountAsync(ct),
                usedDevices = await _db.UsedDevices.AsNoTracking().CountAsync(ct),
                payments = await _db.Payments.AsNoTracking().CountAsync(ct),
                users = await _db.Users.AsNoTracking().CountAsync(ct)
            },
            customers = await _db.Customers.AsNoTracking().OrderBy(c => c.CreatedAt).Take(5000)
                .Select(c => new { c.Id, c.DisplayName, c.Email, c.Phone, c.CreatedAt, c.ArchivedAt }).ToListAsync(ct),
            repairs = await _db.RepairTickets.AsNoTracking().OrderByDescending(t => t.CreatedAt).Take(5000)
                .Select(t => new { t.Id, t.TicketNumber, t.CustomerId, t.DeviceId, t.StatusId, t.ReportedIssue, t.CreatedAt, t.CompletedAt }).ToListAsync(ct),
            inventory = await _db.InventoryItems.AsNoTracking().OrderBy(i => i.Sku).Take(10000)
                .Select(i => new { i.Id, i.Sku, i.Name, i.QuantityOnHand, i.Cost, i.SellPrice, i.LocationBin }).ToListAsync(ct)
        };

        await using var fs = File.Create(path);
        await using var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionLevel.Optimal);
        await JsonSerializer.SerializeAsync(gz, payload, new JsonSerializerOptions { WriteIndented = false }, ct);
    }

    private static async Task<string> Sha256FileAsync(string path, CancellationToken ct)
    {
        await using var fs = File.OpenRead(path);
        var hash = await System.Security.Cryptography.SHA256.HashDataAsync(fs, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static async Task<bool> VerifyBackupFileAsync(string path, string expectedSha, CancellationToken ct)
    {
        if (!File.Exists(path)) return false;
        var info = new FileInfo(path);
        if (info.Length <= 0) return false;
        var actual = await Sha256FileAsync(path, ct);
        return string.Equals(actual, expectedSha, StringComparison.OrdinalIgnoreCase);
    }

    private static string? FindOnPath(string fileName)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir, fileName);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private static string Truncate(string s, int max) =>
        string.IsNullOrEmpty(s) ? "" : s.Length <= max ? s : s[..max] + "…";

    public async Task<SystemHealthDetailDto> HealthDetailAsync(CancellationToken ct = default)
    {
        var dbOk = false;
        try { dbOk = await _db.Database.CanConnectAsync(ct); } catch { /* degraded */ }

        var lastBackup = await _db.BackupRecords.AsNoTracking()
            .Where(b => b.Status == "Completed")
            .OrderByDescending(b => b.FinishedAt)
            .Select(b => (DateTimeOffset?)b.FinishedAt)
            .FirstOrDefaultAsync(ct);
        var lastVerified = await _db.BackupRecords.AsNoTracking()
            .Where(b => b.Status == "Completed" && b.Verified)
            .OrderByDescending(b => b.FinishedAt)
            .Select(b => (DateTimeOffset?)b.FinishedAt)
            .FirstOrDefaultAsync(ct);
        var backupCount = await _db.BackupRecords.AsNoTracking().LongCountAsync(ct);

        // Worker heartbeat not wired yet — report false rather than inventing success.
        return new SystemHealthDetailDto(
            dbOk ? "Healthy" : "Degraded",
            dbOk,
            WorkerHeartbeat: false,
            WorkshopOS.Contracts.Common.ProductVersions.Api,
            WorkshopOS.Contracts.Common.ProductVersions.ClientMinimum,
            lastBackup,
            backupCount,
            lastVerified);
    }

    public async Task<BackupRestoreTestDto> RestoreTestAsync(Guid backupId, Guid actorId, CancellationToken ct = default)
    {
        var record = await _db.BackupRecords.FirstOrDefaultAsync(b => b.Id == backupId, ct)
            ?? throw new AppException("not_found", "Backup was not found.", 404);
        var exists = !string.IsNullOrWhiteSpace(record.Path) && File.Exists(record.Path);
        long? size = exists ? new FileInfo(record.Path!).Length : null;
        var rehash = exists ? await Sha256FileAsync(record.Path!, ct) : null;
        var hashOk = exists && !string.IsNullOrWhiteSpace(record.Sha256) &&
                     string.Equals(rehash, record.Sha256, StringComparison.OrdinalIgnoreCase);
        var verified = exists && size is > 0 && hashOk;
        record.Verified = verified;
        if (verified && record.Status != "Completed")
            record.Status = "Completed";
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "backup.restore_test", "BackupRecord", backupId.ToString(),
            newValue: new { verified, size, rehash }, ct: ct);

        var detail = !exists
            ? "Backup file missing on disk — restore drill cannot proceed."
            : !hashOk
                ? "File present but SHA-256 does not match recorded hash."
                : record.Method == "pg_dump"
                    ? "Verified custom-format dump on disk. Full restore drill: create an isolated DB and run pg_restore -d <drill_db> <file> (not executed automatically against production)."
                    : "Verified logical JSON gzip dump on disk. Prefer pg_dump backups for full disaster recovery restores.";

        return new BackupRestoreTestDto(record.Id, verified, exists, size, rehash ?? record.Sha256, detail, DateTimeOffset.UtcNow);
    }
}
