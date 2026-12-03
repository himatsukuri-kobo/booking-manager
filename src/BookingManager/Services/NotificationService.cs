using BookingManager.Data;
using BookingManager.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookingManager.Services;

/// <summary>
/// 予約の登録・変更・キャンセル・前日のリマインドで、お客さんとお店にメールを出す。
/// 送ったメールは、送信箱モードでも SMTP モードでも MailLogs に残す（管理画面の「送信したメール」で見られる）。
/// メールが送れなくても予約そのものは成り立っているので、例外は外に出さずに記録だけ残す。
/// </summary>
public sealed class NotificationService(
    AppDbContext db,
    AvailabilityService availability,
    IMailTransport transport,
    IOptions<MailOptions> options,
    ShopClock clock,
    ILogger<NotificationService> logger)
{
    private MailOptions Options => options.Value;

    public string ManageUrl(Reservation r) => $"{Options.PublicBaseUrl.TrimEnd('/')}/Book/Manage?code={Uri.EscapeDataString(r.Code)}";
    public string AdminUrl(Reservation r) => $"{Options.PublicBaseUrl.TrimEnd('/')}/Admin/Reservations?q={Uri.EscapeDataString(r.Code)}&status=all";

    public async Task ReservationCreatedAsync(Reservation r, CancellationToken ct = default)
    {
        var shop = await availability.GetSettingsAsync(ct);
        await SendCustomerAsync(MailKind.Confirmation, r, shop, null, ct);
        await SendShopAsync(r, shop, r.Source switch
        {
            ReservationSource.Web => "新しい予約が入りました",
            ReservationSource.HotPepper or ReservationSource.Rakuten => $"{MailTemplates.SourceName(r.Source)}の予約を取り込みました",
            _ => $"{MailTemplates.SourceName(r.Source)}予約を登録しました",
        }, ct);
    }

    public async Task ReservationChangedAsync(Reservation r, DateTime oldStart, CancellationToken ct = default)
    {
        var shop = await availability.GetSettingsAsync(ct);
        await SendCustomerAsync(MailKind.Changed, r, shop, oldStart, ct);
        await SendShopAsync(r, shop, "予約の日時が変わりました", ct);
    }

    public async Task ReservationCancelledAsync(Reservation r, CancellationToken ct = default)
    {
        var shop = await availability.GetSettingsAsync(ct);
        await SendCustomerAsync(MailKind.Cancelled, r, shop, null, ct);
        await SendShopAsync(r, shop, "予約がキャンセルされました", ct);
    }

    /// <summary>明日の予約のうち、まだリマインドを送っていないものに送る。送った件数を返す。</summary>
    public async Task<int> SendDueRemindersAsync(CancellationToken ct = default)
    {
        var tomorrow = clock.Today.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var due = await db.Reservations.Include(r => r.Menu).Include(r => r.Staff)
            .Where(r => r.Status == ReservationStatus.Confirmed && r.ReminderSentAt == null && r.Email != null)
            .Where(r => r.StartAt >= tomorrow && r.StartAt < tomorrow.AddDays(1))
            .OrderBy(r => r.StartAt)
            .ToListAsync(ct);
        if (due.Count == 0) return 0;

        var shop = await availability.GetSettingsAsync(ct);
        foreach (var r in due)
        {
            await SendCustomerAsync(MailKind.Reminder, r, shop, null, ct);
            r.ReminderSentAt = clock.Now;
        }

        await db.SaveChangesAsync(ct);
        return due.Count;
    }

    private async Task SendCustomerAsync(MailKind kind, Reservation r, ShopSetting shop, DateTime? oldStart, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(r.Email)) return;
        var mail = MailTemplates.ForCustomer(kind, r, shop, ManageUrl(r), oldStart, demo: !Options.IsSmtp);
        await DeliverAsync(kind, r, r.Email, mail, ct);
    }

    private async Task SendShopAsync(Reservation r, ShopSetting shop, string what, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(shop.NotifyEmail)) return;
        var mail = MailTemplates.ForShop(r, shop, AdminUrl(r), what, demo: !Options.IsSmtp);
        await DeliverAsync(MailKind.ShopNotice, r, shop.NotifyEmail, mail, ct);
    }

    private async Task DeliverAsync(MailKind kind, Reservation r, string to, MailContent mail, CancellationToken ct)
    {
        var log = new MailLog
        {
            ReservationId = r.Id == 0 ? null : r.Id,
            Kind = kind,
            To = to,
            Subject = mail.Subject,
            Body = mail.Body,
            CreatedAt = clock.Now,
        };

        try
        {
            log.Delivered = await transport.SendAsync(to, mail.Subject, mail.Body, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "メールを送れませんでした（{Kind} / 予約 {Code}）", kind, r.Code);
            log.Error = ex.Message.Length > 300 ? ex.Message[..300] : ex.Message;
        }

        db.MailLogs.Add(log);
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>前日のリマインドを、定期的に（既定は 30 分ごと）送る。</summary>
public sealed class ReminderBackgroundService(IServiceScopeFactory scopes, ILogger<ReminderBackgroundService> logger, IConfiguration config)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(Math.Max(1, config.GetValue("Mail:ReminderIntervalMinutes", 30)));
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var count = await scope.ServiceProvider.GetRequiredService<NotificationService>().SendDueRemindersAsync(stoppingToken);
                if (count > 0) logger.LogInformation("前日のリマインドを {Count} 件送りました", count);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "前日のリマインドの送信で問題が起きました");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
