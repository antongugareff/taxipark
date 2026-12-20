using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Services;

public sealed class TicketService
{
    private readonly AppDbContext _db;
    private readonly SettingsService _settings;
    private readonly ChargeService _charges;

    public TicketService(AppDbContext db, SettingsService settings, ChargeService charges)
    {
        _db = db;
        _settings = settings;
        _charges = charges;
    }

    public Task<List<Ticket>> GetForUserAsync(Guid userId)
        => _db.Tickets
            .Include(ticket => ticket.Order)
            .Include(ticket => ticket.Charge)
            .Where(ticket => ticket.CreatedByUserId == userId)
            .OrderByDescending(ticket => ticket.CreatedAtUtc)
            .ToListAsync();

    public Task<List<Ticket>> GetAllAsync()
        => _db.Tickets
            .Include(ticket => ticket.Order)
            .Include(ticket => ticket.Charge)
            .OrderByDescending(ticket => ticket.CreatedAtUtc)
            .ToListAsync();

    public Task<Ticket?> GetAsync(Guid ticketId)
        => _db.Tickets
            .Include(ticket => ticket.Order)
            .ThenInclude(order => order!.Charges)
            .Include(ticket => ticket.Charge)
            .Include(ticket => ticket.Messages)
            .FirstOrDefaultAsync(ticket => ticket.Id == ticketId);

    public async Task<Ticket> CreateAsync(
        Guid userId,
        TicketType type,
        Guid? orderId,
        Guid? chargeId,
        string subject,
        string description)
    {
        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new InvalidOperationException("Укажите тему обращения.");
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            throw new InvalidOperationException("Опишите ситуацию.");
        }

        var ticket = new Ticket
        {
            Type = type,
            CreatedByUserId = userId,
            OrderId = orderId,
            ChargeId = chargeId,
            Subject = subject.Trim(),
            Description = description.Trim(),
            Status = TicketStatus.Open,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        if (orderId is not null)
        {
            var order = await _db.Orders
                .Include(item => item.AssignedDriver)
                .FirstOrDefaultAsync(item => item.Id == orderId);
            if (order is null ||
                (order.CustomerUserId != userId && order.AssignedDriver?.UserId != userId))
            {
                throw new UnauthorizedAccessException("Этот заказ не относится к вам.");
            }
        }

        if (chargeId is not null)
        {
            var charge = await _db.Charges
                .Include(item => item.Order)
                .FirstOrDefaultAsync(item => item.Id == chargeId)
                ?? throw new InvalidOperationException("Удержание не найдено.");

            if (charge.PayerUserId != userId)
            {
                throw new UnauthorizedAccessException("Это удержание не относится к вам.");
            }

            if (charge.Status == ChargeStatus.Refunded)
            {
                throw new InvalidOperationException("Удержание уже возвращено.");
            }

            var ticketHours = await _settings.GetIntAsync(SettingsKeys.TicketHours);
            if (DateTimeOffset.UtcNow > charge.CreatedAtUtc.AddHours(ticketHours))
            {
                throw new InvalidOperationException("Срок оспаривания через поддержку истёк.");
            }

            if (charge.Status is ChargeStatus.Frozen or ChargeStatus.Disputed)
            {
                charge.Status = ChargeStatus.Disputed;
            }

            ticket.OrderId = charge.OrderId;
        }

        _db.Tickets.Add(ticket);
        _db.TicketMessages.Add(new TicketMessage
        {
            Ticket = ticket,
            TicketId = ticket.Id,
            AuthorUserId = userId,
            IsStaff = false,
            Body = description.Trim(),
            CreatedAtUtc = ticket.CreatedAtUtc
        });

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("По этому удержанию уже открыт тикет.");
        }

        return ticket;
    }

    public async Task AddMessageAsync(Guid ticketId, Guid userId, bool isStaff, string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return;
        }

        var ticket = await _db.Tickets.FirstOrDefaultAsync(item => item.Id == ticketId)
            ?? throw new InvalidOperationException("Тикет не найден.");
        ticket.UpdatedAtUtc = DateTimeOffset.UtcNow;
        _db.TicketMessages.Add(new TicketMessage
        {
            TicketId = ticketId,
            AuthorUserId = userId,
            IsStaff = isStaff,
            Body = body.Trim(),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync();
    }

    public async Task ResolveAsync(Guid ticketId, Guid supportUserId, bool refund, string? note)
    {
        var ticket = await _db.Tickets
            .Include(item => item.Charge)
            .FirstOrDefaultAsync(item => item.Id == ticketId)
            ?? throw new InvalidOperationException("Тикет не найден.");

        if (ticket.Status is TicketStatus.Resolved or TicketStatus.Closed)
        {
            throw new InvalidOperationException("Тикет уже закрыт.");
        }

        if (ticket.Charge is not null)
        {
            if (refund)
            {
                await _charges.RefundChargeAsync(ticket.Charge, note ?? "Возврат по решению поддержки");
            }
            else
            {
                await _charges.FinalizeChargeAsync(ticket.Charge);
            }
        }

        ticket.Status = TicketStatus.Resolved;
        ticket.Resolution = refund ? "Refunded" : "Upheld";
        ticket.ResolutionNote = note;
        ticket.ResolvedByUserId = supportUserId;
        ticket.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();
    }

    public async Task IssueDriverNoShowFineAsync(Guid ticketId, Guid supportUserId)
    {
        var ticket = await _db.Tickets
            .Include(item => item.Order)
            .ThenInclude(order => order!.AssignedDriver)
            .FirstOrDefaultAsync(item => item.Id == ticketId)
            ?? throw new InvalidOperationException("Тикет не найден.");

        if (ticket.Order is null || ticket.Order.AssignedDriver is null)
        {
            throw new InvalidOperationException("В тикете нет заказа с назначенным водителем.");
        }

        var policy = await _settings.GetFinePolicyAsync();
        if (policy.NoShow <= 0m)
        {
            throw new InvalidOperationException("Штраф за неявку водителя отключён.");
        }

        await _charges.CreateDriverFineAsync(
            ticket.Order,
            ticket.Order.AssignedDriver,
            ChargeType.DriverNoShowFine,
            policy.NoShow,
            DateTimeOffset.UtcNow.AddHours(policy.FreezeHours),
            "Неявка водителя по обращению в поддержку");
    }
}
