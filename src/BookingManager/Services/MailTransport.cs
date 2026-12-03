using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace BookingManager.Services;

/// <summary>メールの送り方の設定（appsettings の "Mail"）。</summary>
public sealed class MailOptions
{
    /// <summary>Outbox（送信箱に残すだけ・既定）か Smtp（実際に送る）。</summary>
    public string Mode { get; set; } = "Outbox";

    /// <summary>メール本文のリンクに使う、このアプリの URL。</summary>
    public string PublicBaseUrl { get; set; } = "http://localhost:5224";

    public string From { get; set; } = "no-reply@example.com";
    public string FromName { get; set; } = "";
    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;
    public bool SmtpUseSsl { get; set; } = true;
    public string? SmtpUser { get; set; }

    /// <summary>パスワードは appsettings に書かず、ユーザーシークレットか環境変数（Mail__SmtpPassword）で渡す。</summary>
    public string? SmtpPassword { get; set; }

    public bool IsSmtp => string.Equals(Mode, "Smtp", StringComparison.OrdinalIgnoreCase);
}

/// <summary>メールを実際に届ける部分。送信箱モードでは何もしない。</summary>
public interface IMailTransport
{
    /// <returns>実際に届けたら true。送信箱モードなら false</returns>
    Task<bool> SendAsync(string to, string subject, string body, CancellationToken ct = default);
}

/// <summary>送信箱モード: 実際には送らない（記録は NotificationService が DB に残す）。</summary>
public sealed class OutboxMailTransport : IMailTransport
{
    public Task<bool> SendAsync(string to, string subject, string body, CancellationToken ct = default) => Task.FromResult(false);
}

/// <summary>SMTP で送る。</summary>
public sealed class SmtpMailTransport(IOptions<MailOptions> options) : IMailTransport
{
    public async Task<bool> SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.SmtpHost))
        {
            throw new InvalidOperationException("Mail:SmtpHost が設定されていません。");
        }

        using var message = new MailMessage
        {
            From = new MailAddress(o.From, string.IsNullOrEmpty(o.FromName) ? null : o.FromName),
            Subject = subject,
            Body = body,
            BodyEncoding = System.Text.Encoding.UTF8,
            SubjectEncoding = System.Text.Encoding.UTF8,
        };
        message.To.Add(to);

        using var client = new SmtpClient(o.SmtpHost, o.SmtpPort) { EnableSsl = o.SmtpUseSsl };
        if (!string.IsNullOrEmpty(o.SmtpUser))
        {
            client.Credentials = new NetworkCredential(o.SmtpUser, o.SmtpPassword);
        }

        await client.SendMailAsync(message, ct);
        return true;
    }
}
