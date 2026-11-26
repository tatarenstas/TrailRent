using Microsoft.AspNetCore.Mvc;
using TrailRent.ServiceDefaults.Security;

namespace TrailRent.Payments.Api.Controllers;

public sealed record ProcessPaymentRequest(Guid OrderId, decimal Amount, string Currency = "UAH");
public sealed record RefundRequest(Guid PaymentId, decimal Amount, string Reason);
public sealed record PaymentDto(Guid Id, Guid OrderId, decimal Amount, string Currency, string Status, DateTimeOffset At);

/// <summary>
/// Demo stub for table 3.3.3. Payments are the most sensitive resource: Keycloak grants payments:* to admin only,
/// so manager, user and guest get 403 on every endpoint. Nothing is charged — the responses are fake.
/// </summary>
[ApiController]
[Route("payments")]
public sealed class PaymentsController : ControllerBase
{
    private static readonly PaymentDto[] Sample =
    [
        new(Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001"), Guid.Parse("11111111-1111-1111-1111-111111111111"), 900m, "UAH", "Captured", DateTimeOffset.UtcNow.AddDays(-1)),
    ];

    [HttpGet]
    [RequirePermission(Permissions.Payments.Read)]
    public IEnumerable<PaymentDto> List() => Sample;

    [HttpPost("process")]
    [RequirePermission(Permissions.Payments.Process)]
    public ActionResult<PaymentDto> Process(ProcessPaymentRequest request) =>
        request.Amount <= 0
            ? ValidationProblem("Amount must be positive.")
            : Ok(new PaymentDto(Guid.NewGuid(), request.OrderId, request.Amount, request.Currency, "Captured (stub)", DateTimeOffset.UtcNow));

    [HttpPost("refund")]
    [RequirePermission(Permissions.Payments.Refund)]
    public ActionResult<PaymentDto> Refund(RefundRequest request) =>
        request.Amount <= 0
            ? ValidationProblem("Amount must be positive.")
            : Ok(new PaymentDto(Guid.NewGuid(), Guid.Empty, -request.Amount, "UAH", $"Refunded (stub): {request.Reason}", DateTimeOffset.UtcNow));
}
