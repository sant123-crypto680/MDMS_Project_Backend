using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;
using Npgsql;

namespace MDMS_PRoject_Backend.Services;

public interface IMockPaymentService
{
    Task<PaymentTransactionResponse> PayAsync(
        ClaimsPrincipal caller,
        string billId,
        MockPaymentRequest request,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<PaymentTransactionResponse>> GetHistoryAsync(
        ClaimsPrincipal caller,
        string billId,
        CancellationToken cancellationToken);
}

public sealed class MockPaymentService : IMockPaymentService
{
    private const string SuccessfulPaymentIndex = "UX_PaymentTransactions_BillId_Succeeded";
    private static readonly string[] SupportedMethods = ["UPI", "Card", "NetBanking"];
    private readonly ApplicationDbContext _context;

    public MockPaymentService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<PaymentTransactionResponse> PayAsync(
        ClaimsPrincipal caller,
        string billId,
        MockPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var ownerId = caller.GetUserId()
            ?? throw new UnauthorizedDomainException("The authenticated user identifier is missing.");
        var method = SupportedMethods.FirstOrDefault(
            supported => string.Equals(supported, request.Method?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new BusinessRuleException("Method must be UPI, Card, or NetBanking.");

        try
        {
            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                await using var dbTransaction = await _context.Database.BeginTransactionAsync(cancellationToken);

                var bill = await _context.Bills.AsNoTracking()
                    .FirstOrDefaultAsync(b => b.Id == billId && b.UserId == ownerId, cancellationToken)
                    ?? throw new NotFoundException($"Bill '{billId}' not found.");

                if (bill.Status == "Paid" ||
                    await _context.PaymentTransactions.AnyAsync(
                        payment => payment.BillId == billId && payment.Status == "Succeeded",
                        cancellationToken))
                {
                    throw new ConflictException($"Bill '{billId}' has already been paid.");
                }

                var timestamp = DateTime.UtcNow;
                var status = request.SimulateSuccess ? "Succeeded" : "Failed";
                var billRowsUpdated = request.SimulateSuccess
                    ? await _context.Bills
                        .Where(b => b.Id == billId && b.UserId == ownerId && b.Status != "Paid")
                        .ExecuteUpdateAsync(
                            updates => updates
                                .SetProperty(b => b.Status, "Paid")
                                .SetProperty(b => b.PaidOn, timestamp),
                            cancellationToken)
                    : await _context.Bills
                        .Where(b => b.Id == billId && b.UserId == ownerId && b.Status != "Paid")
                        .ExecuteUpdateAsync(
                            updates => updates
                                .SetProperty(b => b.Status, "Unpaid")
                                .SetProperty(b => b.PaidOn, (DateTime?)null),
                            cancellationToken);

                if (request.SimulateSuccess && billRowsUpdated == 0)
                    throw new ConflictException($"Bill '{billId}' has already been paid.");

                var payment = new PaymentTransaction
                {
                    Id = Guid.NewGuid().ToString("N"),
                    BillId = bill.Id,
                    Reference = $"MOCK-{Guid.NewGuid():N}",
                    Amount = bill.Amount,
                    Method = method,
                    Status = status,
                    Timestamp = timestamp
                };

                _context.PaymentTransactions.Add(payment);
                await _context.SaveChangesAsync(cancellationToken);
                await dbTransaction.CommitAsync(cancellationToken);
                return payment.ToResponse();
            });
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: SuccessfulPaymentIndex
            })
        {
            throw new ConflictException($"Bill '{billId}' has already been paid.");
        }

    }

    public async Task<IReadOnlyList<PaymentTransactionResponse>> GetHistoryAsync(
        ClaimsPrincipal caller,
        string billId,
        CancellationToken cancellationToken)
    {
        var ownerId = caller.GetUserId()
            ?? throw new UnauthorizedDomainException("The authenticated user identifier is missing.");

        var billExists = await _context.Bills.AsNoTracking()
            .AnyAsync(b => b.Id == billId && b.UserId == ownerId, cancellationToken);
        if (!billExists)
            throw new NotFoundException($"Bill '{billId}' not found.");

        return await _context.PaymentTransactions.AsNoTracking()
            .Where(payment => payment.BillId == billId)
            .OrderByDescending(payment => payment.Timestamp)
            .Select(payment => new PaymentTransactionResponse(
                payment.Id,
                payment.BillId,
                payment.Reference,
                payment.Amount,
                payment.Method,
                payment.Status,
                payment.Timestamp))
            .ToListAsync(cancellationToken);
    }
}

internal static class PaymentTransactionMapping
{
    public static PaymentTransactionResponse ToResponse(this PaymentTransaction payment) => new(
        payment.Id,
        payment.BillId,
        payment.Reference,
        payment.Amount,
        payment.Method,
        payment.Status,
        payment.Timestamp);
}
