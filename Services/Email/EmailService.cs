using ECommerceApp.Models;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace ECommerceApp.Services.Email;

// ─── Interface ────────────────────────────────────────────────────────────────

public interface IEmailService
{
    Task SendOrderConfirmationAsync(Order order);
    Task SendShippingUpdateAsync(Order order, string trackingNumber, string carrier);
    Task SendPaymentFailedAsync(Order order);
    Task SendRefundConfirmationAsync(Order order);
    Task SendWelcomeEmailAsync(User user);
    Task SendPasswordResetAsync(User user, string resetToken);
}

// ─── Implementation ───────────────────────────────────────────────────────────

public class SmtpEmailService : IEmailService
{
    private readonly IConfiguration _config;
    private readonly ILogger<SmtpEmailService> _logger;

    public SmtpEmailService(IConfiguration config, ILogger<SmtpEmailService> logger)
    {
        _config = config;
        _logger = logger;
    }

    // ── Public Methods ────────────────────────────────────────────────────────

    public async Task SendOrderConfirmationAsync(Order order)
    {
        var itemsHtml = BuildOrderItemsHtml(order);
        var body = OrderConfirmationTemplate(
            order.User.FirstName,
            order.OrderNumber,
            itemsHtml,
            order.Subtotal,
            order.ShippingCost,
            order.Tax,
            order.Discount,
            order.Total,
            order.ShippingLine1,
            order.ShippingCity,
            order.ShippingState
        );
        await SendAsync(
            order.User.Email,
            $"{order.User.FirstName} {order.User.LastName}",
            $"Order Confirmed #{order.OrderNumber} — Arkhe",
            body
        );
    }

    public async Task SendShippingUpdateAsync(Order order, string trackingNumber, string carrier)
    {
        var body = ShippingUpdateTemplate(
            order.User.FirstName,
            order.OrderNumber,
            trackingNumber,
            carrier,
            order.ShippingName,
            order.ShippingLine1,
            order.ShippingCity,
            order.ShippingState
        );
        await SendAsync(
            order.User.Email,
            $"{order.User.FirstName} {order.User.LastName}",
            $"Your order is on its way! #{order.OrderNumber}",
            body
        );
    }

    public async Task SendPaymentFailedAsync(Order order)
    {
        var body = PaymentFailedTemplate(order.User.FirstName, order.OrderNumber, order.Total);
        await SendAsync(
            order.User.Email,
            $"{order.User.FirstName} {order.User.LastName}",
            $"Payment issue with your order #{order.OrderNumber}",
            body
        );
    }

    public async Task SendRefundConfirmationAsync(Order order)
    {
        var body = RefundTemplate(order.User.FirstName, order.OrderNumber, order.Total);
        await SendAsync(
            order.User.Email,
            $"{order.User.FirstName} {order.User.LastName}",
            $"Refund processed for #{order.OrderNumber}",
            body
        );
    }

    public async Task SendWelcomeEmailAsync(User user)
    {
        var body = WelcomeTemplate(user.FirstName);
        await SendAsync(user.Email, $"{user.FirstName} {user.LastName}",
            "Welcome to Arkhe — your account is ready", body);
    }

    public async Task SendPasswordResetAsync(User user, string resetToken)
    {
        var resetUrl = $"https://arkhe.com/reset-password?token={resetToken}";
        var body = PasswordResetTemplate(user.FirstName, resetUrl);
        await SendAsync(user.Email, $"{user.FirstName} {user.LastName}",
            "Reset your Arkhe password", body);
    }

    // ── Core Send ─────────────────────────────────────────────────────────────

    private async Task SendAsync(string toEmail, string toName, string subject, string htmlBody)
    {
        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(
                _config["Email:FromName"] ?? "Arkhe Store",
                _config["Email:FromAddress"] ?? "noreply@arkhe.com"
            ));
            message.To.Add(new MailboxAddress(toName, toEmail));
            message.Subject = subject;

            var builder = new BodyBuilder { HtmlBody = htmlBody };
            message.Body = builder.ToMessageBody();

            using var client = new SmtpClient();
            await client.ConnectAsync(
                _config["Email:SmtpHost"] ?? "smtp.gmail.com",
                int.Parse(_config["Email:SmtpPort"] ?? "587"),
                bool.Parse(_config["Email:UseSsl"] ?? "true")
                    ? SecureSocketOptions.StartTls
                    : SecureSocketOptions.None
            );
            await client.AuthenticateAsync(
                _config["Email:Username"],
                _config["Email:Password"]
            );
            await client.SendAsync(message);
            await client.DisconnectAsync(true);

            _logger.LogInformation("Email sent to {Email}: {Subject}", toEmail, subject);
        }
        catch (Exception ex)
        {
            // Log but don't throw — email failure shouldn't break the request
            _logger.LogError(ex, "Failed to send email to {Email}: {Subject}", toEmail, subject);
        }
    }

    // ── HTML Templates ────────────────────────────────────────────────────────

    private static string BuildOrderItemsHtml(Order order) =>
        string.Join("", order.Items.Select(i => $"""
            <tr>
              <td style="padding:12px 0;border-bottom:1px solid #e8dfd0;font-size:14px;color:#1a1512">{i.ProductName}</td>
              <td style="padding:12px 0;border-bottom:1px solid #e8dfd0;font-size:14px;color:#8c7b6b;text-align:center">x{i.Quantity}</td>
              <td style="padding:12px 0;border-bottom:1px solid #e8dfd0;font-size:14px;color:#1a1512;text-align:right">${i.LineTotal:F2}</td>
            </tr>
        """));

    private static string BaseTemplate(string content) => $"""
        <!DOCTYPE html>
        <html>
        <head><meta charset="UTF-8"><meta name="viewport" content="width=device-width,initial-scale=1.0"></head>
        <body style="margin:0;padding:0;background:#f5f0e8;font-family:'DM Sans',Arial,sans-serif">
          <table width="100%" cellpadding="0" cellspacing="0">
            <tr><td align="center" style="padding:40px 20px">
              <table width="600" cellpadding="0" cellspacing="0" style="background:#fdfaf6;max-width:600px;width:100%">
                <!-- Header -->
                <tr><td style="background:#1a1512;padding:32px 40px;text-align:center">
                  <span style="font-family:Georgia,serif;font-size:28px;font-weight:300;letter-spacing:8px;color:#fdfaf6;text-transform:uppercase">ARKHE</span>
                </td></tr>
                <!-- Body -->
                <tr><td style="padding:40px">
                  {content}
                </td></tr>
                <!-- Footer -->
                <tr><td style="background:#f5f0e8;padding:24px 40px;text-align:center;border-top:1px solid #e8dfd0">
                  <p style="font-size:12px;color:#8c7b6b;margin:0">© 2025 Arkhe Studio · <a href="#" style="color:#c8a96e;text-decoration:none">Unsubscribe</a> · <a href="#" style="color:#c8a96e;text-decoration:none">Privacy Policy</a></p>
                </td></tr>
              </table>
            </td></tr>
          </table>
        </body>
        </html>
        """;

    private static string OrderConfirmationTemplate(
        string firstName, string orderNumber, string itemsHtml,
        decimal subtotal, decimal shipping, decimal tax, decimal discount, decimal total,
        string address1, string city, string state) => BaseTemplate($"""
        <h2 style="font-family:Georgia,serif;font-size:28px;font-weight:300;color:#1a1512;margin:0 0 8px">Order Confirmed</h2>
        <p style="color:#8c7b6b;font-size:14px;margin:0 0 28px">Hi {firstName}, thank you for your order!</p>

        <div style="background:#f5f0e8;padding:16px 20px;margin-bottom:28px;border-left:3px solid #c8a96e">
          <p style="margin:0;font-size:12px;color:#8c7b6b;letter-spacing:1px;text-transform:uppercase">Order Number</p>
          <p style="margin:4px 0 0;font-size:20px;font-family:Georgia,serif;color:#1a1512">#{orderNumber}</p>
        </div>

        <table width="100%" cellpadding="0" cellspacing="0" style="margin-bottom:28px">
          <tr>
            <th style="text-align:left;font-size:11px;letter-spacing:1px;text-transform:uppercase;color:#8c7b6b;padding-bottom:8px;border-bottom:2px solid #e8dfd0">Item</th>
            <th style="text-align:center;font-size:11px;letter-spacing:1px;text-transform:uppercase;color:#8c7b6b;padding-bottom:8px;border-bottom:2px solid #e8dfd0">Qty</th>
            <th style="text-align:right;font-size:11px;letter-spacing:1px;text-transform:uppercase;color:#8c7b6b;padding-bottom:8px;border-bottom:2px solid #e8dfd0">Price</th>
          </tr>
          {itemsHtml}
          <tr><td colspan="3" style="padding-top:16px">
            <table width="100%">
              <tr><td style="font-size:13px;color:#8c7b6b;padding:3px 0">Subtotal</td><td style="text-align:right;font-size:13px;color:#1a1512">${subtotal:F2}</td></tr>
              <tr><td style="font-size:13px;color:#8c7b6b;padding:3px 0">Shipping</td><td style="text-align:right;font-size:13px;color:#1a1512">{(shipping == 0 ? "Free" : $"${shipping:F2}")}</td></tr>
              <tr><td style="font-size:13px;color:#8c7b6b;padding:3px 0">Tax</td><td style="text-align:right;font-size:13px;color:#1a1512">${tax:F2}</td></tr>
              {(discount > 0 ? $"<tr><td style='font-size:13px;color:#c0392b;padding:3px 0'>Discount</td><td style='text-align:right;font-size:13px;color:#c0392b'>-${discount:F2}</td></tr>" : "")}
              <tr style="border-top:1px solid #e8dfd0"><td style="font-size:16px;font-family:Georgia,serif;color:#1a1512;padding-top:10px"><strong>Total</strong></td><td style="text-align:right;font-size:20px;font-family:Georgia,serif;color:#1a1512;padding-top:10px">${total:F2}</td></tr>
            </table>
          </td></tr>
        </table>

        <div style="border:1px solid #e8dfd0;padding:16px 20px;margin-bottom:28px">
          <p style="font-size:11px;letter-spacing:1px;text-transform:uppercase;color:#8c7b6b;margin:0 0 6px">Shipping To</p>
          <p style="font-size:14px;color:#1a1512;margin:0">{address1}<br>{city}, {state}</p>
        </div>

        <a href="https://arkhe.com/orders" style="display:inline-block;background:#1a1512;color:#fdfaf6;text-decoration:none;padding:14px 32px;font-size:12px;letter-spacing:2px;text-transform:uppercase">Track Your Order →</a>
        """);

    private static string ShippingUpdateTemplate(
        string firstName, string orderNumber, string tracking, string carrier,
        string recipientName, string address1, string city, string state) => BaseTemplate($"""
        <h2 style="font-family:Georgia,serif;font-size:28px;font-weight:300;color:#1a1512;margin:0 0 8px">Your order is on its way</h2>
        <p style="color:#8c7b6b;font-size:14px;margin:0 0 28px">Hi {firstName}, great news — your order #{orderNumber} has shipped!</p>

        <div style="background:#f5f0e8;padding:24px;margin-bottom:28px;text-align:center;border-top:3px solid #c8a96e">
          <p style="font-size:11px;letter-spacing:2px;text-transform:uppercase;color:#8c7b6b;margin:0 0 8px">Tracking Number</p>
          <p style="font-size:24px;font-family:Georgia,serif;color:#1a1512;margin:0 0 4px">{tracking}</p>
          <p style="font-size:12px;color:#8c7b6b;margin:0">via {carrier}</p>
        </div>

        <div style="border:1px solid #e8dfd0;padding:16px 20px;margin-bottom:28px">
          <p style="font-size:11px;letter-spacing:1px;text-transform:uppercase;color:#8c7b6b;margin:0 0 6px">Delivering To</p>
          <p style="font-size:14px;color:#1a1512;margin:0">{recipientName}<br>{address1}<br>{city}, {state}</p>
        </div>

        <a href="https://arkhe.com/orders" style="display:inline-block;background:#1a1512;color:#fdfaf6;text-decoration:none;padding:14px 32px;font-size:12px;letter-spacing:2px;text-transform:uppercase">Track Shipment →</a>
        """);

    private static string PaymentFailedTemplate(string firstName, string orderNumber, decimal amount) => BaseTemplate($"""
        <h2 style="font-family:Georgia,serif;font-size:28px;font-weight:300;color:#c0392b;margin:0 0 8px">Payment unsuccessful</h2>
        <p style="color:#8c7b6b;font-size:14px;margin:0 0 28px">Hi {firstName}, we weren't able to process your payment for order #{orderNumber} (${amount:F2}).</p>
        <p style="font-size:14px;color:#4a3f35;line-height:1.7;margin:0 0 28px">Please check your payment details and try again. Your items are still reserved for 24 hours.</p>
        <a href="https://arkhe.com/orders/{orderNumber}/pay" style="display:inline-block;background:#c0392b;color:#fff;text-decoration:none;padding:14px 32px;font-size:12px;letter-spacing:2px;text-transform:uppercase">Retry Payment →</a>
        """);

    private static string RefundTemplate(string firstName, string orderNumber, decimal amount) => BaseTemplate($"""
        <h2 style="font-family:Georgia,serif;font-size:28px;font-weight:300;color:#1a1512;margin:0 0 8px">Refund processed</h2>
        <p style="color:#8c7b6b;font-size:14px;margin:0 0 28px">Hi {firstName}, your refund of <strong style="color:#1a1512">${amount:F2}</strong> for order #{orderNumber} has been processed.</p>
        <p style="font-size:14px;color:#4a3f35;line-height:1.7;margin:0 0 28px">Please allow 5–10 business days for the funds to appear on your statement, depending on your bank.</p>
        <a href="https://arkhe.com/shop" style="display:inline-block;background:#1a1512;color:#fdfaf6;text-decoration:none;padding:14px 32px;font-size:12px;letter-spacing:2px;text-transform:uppercase">Continue Shopping →</a>
        """);

    private static string WelcomeTemplate(string firstName) => BaseTemplate($"""
        <h2 style="font-family:Georgia,serif;font-size:28px;font-weight:300;color:#1a1512;margin:0 0 8px">Welcome to Arkhe, {firstName}</h2>
        <p style="color:#8c7b6b;font-size:14px;margin:0 0 28px">Your account is all set. Here's what you get as an Arkhe member:</p>
        <table width="100%" cellpadding="0" cellspacing="0" style="margin-bottom:28px">
          <tr><td style="padding:12px 0;border-bottom:1px solid #e8dfd0;font-size:14px;color:#1a1512">✓ &nbsp;Free shipping on orders over $150</td></tr>
          <tr><td style="padding:12px 0;border-bottom:1px solid #e8dfd0;font-size:14px;color:#1a1512">✓ &nbsp;30-day free returns on all orders</td></tr>
          <tr><td style="padding:12px 0;border-bottom:1px solid #e8dfd0;font-size:14px;color:#1a1512">✓ &nbsp;Early access to new arrivals</td></tr>
          <tr><td style="padding:12px 0;font-size:14px;color:#1a1512">✓ &nbsp;Exclusive member-only discounts</td></tr>
        </table>
        <a href="https://arkhe.com/shop" style="display:inline-block;background:#1a1512;color:#fdfaf6;text-decoration:none;padding:14px 32px;font-size:12px;letter-spacing:2px;text-transform:uppercase">Start Shopping →</a>
        """);

    private static string PasswordResetTemplate(string firstName, string resetUrl) => BaseTemplate($"""
        <h2 style="font-family:Georgia,serif;font-size:28px;font-weight:300;color:#1a1512;margin:0 0 8px">Reset your password</h2>
        <p style="color:#8c7b6b;font-size:14px;margin:0 0 28px">Hi {firstName}, click the button below to reset your password. This link expires in 1 hour.</p>
        <a href="{resetUrl}" style="display:inline-block;background:#1a1512;color:#fdfaf6;text-decoration:none;padding:14px 32px;font-size:12px;letter-spacing:2px;text-transform:uppercase">Reset Password →</a>
        <p style="font-size:12px;color:#8c7b6b;margin-top:24px">If you didn't request this, please ignore this email. Your password will not change.</p>
        """);
}
