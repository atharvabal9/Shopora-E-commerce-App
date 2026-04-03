using ECommerceApp.Data;
using ECommerceApp.Models;
using Microsoft.EntityFrameworkCore;
using Stripe;

namespace ECommerceApp.Services.Payment;

// ─── DTOs ─────────────────────────────────────────────────────────────────────

public record CreatePaymentIntentRequest(int OrderId);

public record PaymentIntentResult(
    string ClientSecret,
    string PaymentIntentId,
    decimal Amount,
    string Currency
);

public record StripeWebhookResult(bool Success, string Message);

// ─── Interface ────────────────────────────────────────────────────────────────

public interface IPaymentService
{
    Task<PaymentIntentResult> CreatePaymentIntentAsync(int orderId, int userId);
    Task<StripeWebhookResult> HandleWebhookAsync(string payload, string signature);
    string GetPublishableKey();
}

// ─── Implementation ───────────────────────────────────────────────────────────

public class StripePaymentService : IPaymentService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly IEmailService _email;
    private readonly ILogger<StripePaymentService> _logger;

    public StripePaymentService(
        AppDbContext db,
        IConfiguration config,
        IEmailService email,
        ILogger<StripePaymentService> logger)
    {
        _db = db;
        _config = config;
        _email = email;
        _logger = logger;

        StripeConfiguration.ApiKey = config["Stripe:SecretKey"]
            ?? throw new InvalidOperationException("Stripe SecretKey not configured.");
    }

    public string GetPublishableKey() =>
        _config["Stripe:PublishableKey"] ?? "";

    /// <summary>
    /// Creates a Stripe PaymentIntent for the given order.
    /// Returns the client_secret needed by the frontend to confirm payment.
    /// </summary>
    public async Task<PaymentIntentResult> CreatePaymentIntentAsync(int orderId, int userId)
    {
        var order = await _db.Orders
            .Include(o => o.User)
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId)
            ?? throw new KeyNotFoundException("Order not found.");

        if (order.PaymentStatus == PaymentStatus.Paid)
            throw new InvalidOperationException("Order is already paid.");

        // Convert to cents (Stripe uses smallest currency unit)
        var amountInCents = (long)(order.Total * 100);

        var options = new PaymentIntentCreateOptions
        {
            Amount = amountInCents,
            Currency = "usd",
            AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions
            {
                Enabled = true
            },
            Metadata = new Dictionary<string, string>
            {
                { "order_id", order.Id.ToString() },
                { "order_number", order.OrderNumber },
                { "user_id", userId.ToString() }
            },
            Description = $"Arkhe Order #{order.OrderNumber}",
            ReceiptEmail = order.User.Email
        };

        var service = new PaymentIntentService();
        var intent = await service.CreateAsync(options);

        // Store the PaymentIntent ID on the order
        order.PaymentIntentId = intent.Id;
        await _db.SaveChangesAsync();

        _logger.LogInformation("PaymentIntent {Id} created for Order #{OrderNumber}",
            intent.Id, order.OrderNumber);

        return new PaymentIntentResult(
            intent.ClientSecret,
            intent.Id,
            order.Total,
            "usd"
        );
    }

    /// <summary>
    /// Handles incoming Stripe webhooks (payment_intent.succeeded, etc.)
    /// </summary>
    public async Task<StripeWebhookResult> HandleWebhookAsync(string payload, string signature)
    {
        var webhookSecret = _config["Stripe:WebhookSecret"] ?? "";

        Event stripeEvent;
        try
        {
            stripeEvent = EventUtility.ConstructEvent(payload, signature, webhookSecret);
        }
        catch (StripeException ex)
        {
            _logger.LogWarning("Invalid Stripe webhook signature: {Message}", ex.Message);
            return new StripeWebhookResult(false, "Invalid signature.");
        }

        switch (stripeEvent.Type)
        {
            case "payment_intent.succeeded":
                await HandlePaymentSucceededAsync(stripeEvent);
                break;

            case "payment_intent.payment_failed":
                await HandlePaymentFailedAsync(stripeEvent);
                break;

            case "charge.refunded":
                await HandleRefundAsync(stripeEvent);
                break;

            default:
                _logger.LogInformation("Unhandled Stripe event: {Type}", stripeEvent.Type);
                break;
        }

        return new StripeWebhookResult(true, "Webhook processed.");
    }

    private async Task HandlePaymentSucceededAsync(Event stripeEvent)
    {
        var intent = stripeEvent.Data.Object as PaymentIntent;
        if (intent == null) return;

        if (!intent.Metadata.TryGetValue("order_id", out var orderIdStr)) return;
        if (!int.TryParse(orderIdStr, out var orderId)) return;

        var order = await _db.Orders
            .Include(o => o.User)
            .Include(o => o.Items).ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == orderId);

        if (order == null) return;

        order.PaymentStatus = PaymentStatus.Paid;
        order.Status = OrderStatus.Confirmed;
        order.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        // Send confirmation email
        await _email.SendOrderConfirmationAsync(order);

        _logger.LogInformation("Payment succeeded for Order #{OrderNumber}", order.OrderNumber);
    }

    private async Task HandlePaymentFailedAsync(Event stripeEvent)
    {
        var intent = stripeEvent.Data.Object as PaymentIntent;
        if (intent == null) return;

        if (!intent.Metadata.TryGetValue("order_id", out var orderIdStr)) return;
        if (!int.TryParse(orderIdStr, out var orderId)) return;

        var order = await _db.Orders
            .Include(o => o.User)
            .FirstOrDefaultAsync(o => o.Id == orderId);

        if (order == null) return;

        order.PaymentStatus = PaymentStatus.Failed;
        order.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        await _email.SendPaymentFailedAsync(order);

        _logger.LogWarning("Payment failed for Order #{OrderNumber}", order.OrderNumber);
    }

    private async Task HandleRefundAsync(Event stripeEvent)
    {
        var charge = stripeEvent.Data.Object as Charge;
        if (charge?.PaymentIntentId == null) return;

        var order = await _db.Orders
            .Include(o => o.User)
            .FirstOrDefaultAsync(o => o.PaymentIntentId == charge.PaymentIntentId);

        if (order == null) return;

        order.PaymentStatus = PaymentStatus.Refunded;
        order.Status = OrderStatus.Refunded;
        order.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        await _email.SendRefundConfirmationAsync(order);

        _logger.LogInformation("Refund processed for Order #{OrderNumber}", order.OrderNumber);
    }
}
