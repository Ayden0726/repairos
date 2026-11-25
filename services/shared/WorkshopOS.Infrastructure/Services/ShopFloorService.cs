using System.Globalization;
using Microsoft.EntityFrameworkCore;
using WorkshopOS.Application.Abstractions;
using WorkshopOS.Application.Common;
using WorkshopOS.Contracts.Operations;
using WorkshopOS.Domain.Entities;
using WorkshopOS.Infrastructure.Persistence;

namespace WorkshopOS.Infrastructure.Services;

public sealed class ShopFloorService : IShopFloorService
{
    private readonly WorkshopDbContext _db;
    private readonly IAuditService _audit;
    private readonly INotificationTemplateService _notify;

    public ShopFloorService(WorkshopDbContext db, IAuditService audit, INotificationTemplateService notify)
    {
        _db = db;
        _audit = audit;
        _notify = notify;
    }

    public async Task<RepairLookupDto> LookupAsync(string code, CancellationToken ct = default)
    {
        var trimmed = (code ?? "").Trim();
        if (trimmed.Length == 0)
            throw new ValidationAppException("Scan or type a job number or tray code.");

        var lower = trimmed.ToLowerInvariant();
        var ticket = await _db.RepairTickets.AsNoTracking()
            .Include(t => t.Customer)
            .Where(t => t.ArchivedAt == null)
            .FirstOrDefaultAsync(t =>
                t.TicketNumber.ToLower() == lower ||
                (t.TrayCode != null && t.TrayCode.ToLower() == lower), ct)
            ?? throw new AppException("not_found", "No job matches that label.", 404);

        return new RepairLookupDto(ticket.Id, ticket.TicketNumber, ticket.Customer.DisplayName, ticket.TrayCode);
    }

    public async Task<PickupBalanceDto> PickupAsync(Guid id, CancellationToken ct = default)
    {
        var ticket = await LoadTicketAsync(id, ct);
        return await BuildBalanceAsync(ticket, ct);
    }

    public async Task<PickupBalanceDto> SetTrayAsync(Guid id, string? trayCode, Guid actorId, CancellationToken ct = default)
    {
        var ticket = await LoadTicketAsync(id, ct);
        var next = string.IsNullOrWhiteSpace(trayCode) ? null : trayCode.Trim().ToUpperInvariant();
        if (next is { Length: > 40 })
            throw new ValidationAppException("Tray code must be 40 characters or less.");
        var old = ticket.TrayCode;
        ticket.TrayCode = next;
        ticket.UpdatedAt = DateTimeOffset.UtcNow;
        _db.RepairEvents.Add(new RepairEvent
        {
            TicketId = ticket.Id,
            ActorUserId = actorId,
            EventType = "repair.tray",
            Summary = next is null ? "Tray cleared" : $"Tray set to {next}",
            OldValue = old,
            NewValue = next
        });
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "repair.tray", "RepairTicket", ticket.Id.ToString(), oldValue: old, newValue: next, ct: ct);
        return await BuildBalanceAsync(ticket, ct);
    }

    public async Task<PickupBalanceDto> HandoverAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        var ticket = await LoadTicketAsync(id, ct);
        var balance = await BuildBalanceAsync(ticket, ct);
        if (balance.BalanceDue > 0.009m)
            throw new ValidationAppException($"Take ${balance.BalanceDue.ToString("0.00", CultureInfo.InvariantCulture)} before handing the phone over.");

        var completed = await _db.RepairStatuses.FirstAsync(s => s.Key == "completed", ct);
        ticket.StatusId = completed.Id;
        ticket.CollectedAt = DateTimeOffset.UtcNow;
        ticket.CompletedAt ??= ticket.CollectedAt;
        ticket.TrayCode = null;
        ticket.UpdatedAt = DateTimeOffset.UtcNow;
        _db.RepairEvents.Add(new RepairEvent
        {
            TicketId = ticket.Id,
            ActorUserId = actorId,
            EventType = "repair.handover",
            Summary = "Handed over. Tray cleared.",
            NewValue = "collected"
        });
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "repair.handover", "RepairTicket", ticket.Id.ToString(), ct: ct);
        return await BuildBalanceAsync(ticket, ct);
    }

    public async Task<ReadyMessageDto> SendReadyAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        var ticket = await _db.RepairTickets.Include(t => t.Customer)
            .FirstOrDefaultAsync(t => t.Id == id && t.ArchivedAt == null, ct)
            ?? throw new AppException("not_found", "Repair was not found.", 404);
        var balance = await BuildBalanceAsync(ticket, ct);
        var due = balance.BalanceDue.ToString("0.00", CultureInfo.InvariantCulture);
        var body = $"Your repair {ticket.TicketNumber} is ready for pickup. Amount due ${due}.";
        var to = !string.IsNullOrWhiteSpace(ticket.Customer.Phone)
            ? ticket.Customer.Phone!.Trim()
            : ticket.Customer.Email?.Trim();

        string status;
        string detail;
        if (string.IsNullOrWhiteSpace(to))
        {
            status = "Saved";
            detail = "No phone or email on the customer. The message is saved on the job.";
        }
        else
        {
            await _notify.QueueAsync("ready_for_collection", to, ticket.CustomerId, ticket.Id,
                new Dictionary<string, string>
                {
                    ["ticket"] = ticket.TicketNumber,
                    ["ticket_number"] = ticket.TicketNumber,
                    ["amount_due"] = "$" + due,
                    ["balance"] = "$" + due,
                    ["message"] = body
                }, ct);
            status = "Queued";
            detail = "Queued to " + to + ". A text or email provider is not connected, so it has not left the shop yet.";
        }

        var row = new ShopMessage
        {
            RepairTicketId = ticket.Id,
            Kind = "ReadyForPickup",
            Body = body,
            Status = status,
            Detail = detail
        };
        _db.ShopMessages.Add(row);
        _db.RepairNotes.Add(new RepairNote
        {
            TicketId = ticket.Id,
            AuthorId = actorId,
            Body = body + " (" + status + ")",
            IsInternal = true
        });
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "repair.ready_message", "RepairTicket", ticket.Id.ToString(), newValue: status, ct: ct);
        return new ReadyMessageDto(row.Id, row.Status, row.Body, row.Detail, row.CreatedAt);
    }

    public async Task<IReadOnlyList<ShopMessageDto>> MessagesAsync(Guid id, CancellationToken ct = default)
    {
        return await _db.ShopMessages.AsNoTracking()
            .Where(m => m.RepairTicketId == id)
            .OrderByDescending(m => m.CreatedAt)
            .Select(m => new ShopMessageDto(m.Id, m.Kind, m.Status, m.Body, m.Detail, m.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task MarkPartReceivedAsync(Guid quoteId, Guid lineId, Guid actorId, CancellationToken ct = default)
    {
        var line = await _db.QuoteLines.Include(l => l.Quote)
            .FirstOrDefaultAsync(l => l.Id == lineId && l.QuoteId == quoteId, ct)
            ?? throw new AppException("not_found", "Quote line was not found.", 404);
        line.OrderReceived = true;
        line.NeedsOrdering = false;
        if (line.Quote.RepairTicketId is Guid ticketId)
        {
            _db.RepairNotes.Add(new RepairNote
            {
                TicketId = ticketId,
                AuthorId = actorId,
                Body = "Part arrived: " + line.Description,
                IsInternal = true
            });
        }
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "quote.part_received", "QuoteLine", line.Id.ToString(), ct: ct);
    }

    private async Task<RepairTicket> LoadTicketAsync(Guid id, CancellationToken ct) =>
        await _db.RepairTickets.Include(t => t.Customer)
            .FirstOrDefaultAsync(t => t.Id == id && t.ArchivedAt == null, ct)
        ?? throw new AppException("not_found", "Repair was not found.", 404);

    private async Task<PickupBalanceDto> BuildBalanceAsync(RepairTicket ticket, CancellationToken ct)
    {
        var invoices = await _db.Invoices.AsNoTracking()
            .Include(i => i.Payments)
            .Include(i => i.Lines)
            .Where(i => i.RepairTicketId == ticket.Id && i.ArchivedAt == null && i.Status != "Cancelled" && i.Status != "Refunded")
            .ToListAsync(ct);

        decimal repairTotal = invoices.Sum(i => i.Total);
        if (repairTotal <= 0m)
        {
            var quoteRows = await _db.Quotes.AsNoTracking()
                .Where(q => q.RepairTicketId == ticket.Id && q.ArchivedAt == null && q.Status != "Cancelled")
                .Select(q => new { q.Status, q.Total, q.UpdatedAt })
                .ToListAsync(ct);
            var quoteTotal = quoteRows
                .OrderByDescending(q => q.Status is "Accepted" or "Converted")
                .ThenByDescending(q => q.UpdatedAt)
                .Select(q => (decimal?)q.Total)
                .FirstOrDefault();
            repairTotal = quoteTotal ?? ticket.EstimatedPrice ?? 0m;
        }

        var payments = invoices.SelectMany(i => i.Payments).ToList();
        decimal diagnostic = 0m;
        decimal other = 0m;
        foreach (var pay in payments)
        {
            var invoice = invoices.First(i => i.Id == pay.InvoiceId);
            var looksDiagnostic = pay.IsDeposit
                || (pay.Reference?.Contains("diagnos", StringComparison.OrdinalIgnoreCase) ?? false)
                || invoice.Lines.Any(l => l.Description.Contains("diagnos", StringComparison.OrdinalIgnoreCase));
            if (looksDiagnostic) diagnostic += pay.Amount;
            else other += pay.Amount;
        }
        if (payments.Count == 0 && ticket.DepositAmount is decimal deposit && deposit > 0m)
            diagnostic = deposit;

        var paid = diagnostic + other;
        var balance = repairTotal - paid;
        if (balance < 0m) balance = 0m;
        var collected = ticket.CollectedAt is not null;
        return new PickupBalanceDto(
            ticket.Id, ticket.TicketNumber, ticket.TrayCode,
            decimal.Round(repairTotal, 2), decimal.Round(diagnostic, 2), decimal.Round(other, 2),
            decimal.Round(balance, 2), collected);
    }
}
