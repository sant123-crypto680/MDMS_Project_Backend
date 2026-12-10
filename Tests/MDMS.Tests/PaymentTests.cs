using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;
using MDMS_PRoject_Backend.Middleware;

namespace MDMS.Tests;

public sealed class PaymentTests
{
    [Fact]
    public async Task SuccessfulPaymentMarksBillPaidAndUsesBillAmount()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        context.Bills.Add(TestDatabase.CreateUnpaidBill());
        await context.SaveChangesAsync();
        var service = new MockPaymentService(context);

        var payment = await service.PayAsync(
            TestDatabase.Principal("end_user", "USR-006"),
            "BILL-1001",
            new MockPaymentRequest { Method = "UPI", SimulateSuccess = true },
            CancellationToken.None);

        await using var verificationContext = database.CreateContext();
        var bill = await verificationContext.Bills.SingleAsync(item => item.Id == "BILL-1001");
        Assert.Equal("Succeeded", payment.Status);
        Assert.Equal(100m, payment.Amount);
        Assert.Equal("Paid", bill.Status);
        Assert.NotNull(bill.PaidOn);
        await Assert.ThrowsAsync<ConflictException>(() =>
            service.PayAsync(
                TestDatabase.Principal("end_user", "USR-006"),
                "BILL-1001",
                new MockPaymentRequest { Method = "Card", SimulateSuccess = true },
                CancellationToken.None));
    }

    [Fact]
    public async Task FailedPaymentLeavesBillUnpaid()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        context.Bills.Add(TestDatabase.CreateUnpaidBill());
        await context.SaveChangesAsync();
        var service = new MockPaymentService(context);

        var payment = await service.PayAsync(
            TestDatabase.Principal("end_user", "USR-006"),
            "BILL-1001",
            new MockPaymentRequest { Method = "NetBanking", SimulateSuccess = false },
            CancellationToken.None);

        await using var verificationContext = database.CreateContext();
        var bill = await verificationContext.Bills.SingleAsync(item => item.Id == "BILL-1001");
        Assert.Equal("Failed", payment.Status);
        Assert.Equal(100m, payment.Amount);
        Assert.Equal("Unpaid", bill.Status);
        Assert.Null(bill.PaidOn);
    }
}
