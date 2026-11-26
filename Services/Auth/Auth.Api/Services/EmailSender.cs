using System.Collections.Concurrent;

namespace TrailRent.Auth.Api.Services;

public sealed record EmailMessage(string To, string Subject, string Body, string? Token, DateTimeOffset SentAt);

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, string? token, CancellationToken ct);
}

/// <summary>
/// Development mock: writes letters to the log and keeps the last ones per address so the Postman collection
/// can read the confirmation / reset token from GET /auth/dev/mailbox/{email}. No SMTP is involved.
/// </summary>
public sealed class MockEmailSender(ILogger<MockEmailSender> logger) : IEmailSender
{
    private readonly ConcurrentDictionary<string, ConcurrentQueue<EmailMessage>> _mailboxes = new(StringComparer.OrdinalIgnoreCase);

    public Task SendAsync(string to, string subject, string body, string? token, CancellationToken ct)
    {
        var queue = _mailboxes.GetOrAdd(to, _ => new ConcurrentQueue<EmailMessage>());
        queue.Enqueue(new EmailMessage(to, subject, body, token, DateTimeOffset.UtcNow));
        while (queue.Count > 20) queue.TryDequeue(out _);
        logger.LogInformation("Mock email to {To}: {Subject}\n{Body}", to, subject, body);
        return Task.CompletedTask;
    }

    public IReadOnlyList<EmailMessage> Mailbox(string email) =>
        _mailboxes.TryGetValue(email, out var queue) ? queue.Reverse().ToList() : [];
}
