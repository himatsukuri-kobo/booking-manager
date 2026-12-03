using BookingManager.Data;
using BookingManager.Models;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Services.Channels;

/// <summary>
/// お店のメールボックス（IMAP）から、外部の予約サイトの通知メールを読んで取り込む。
/// まだ読んでいないメールのうち、送り主が SenderFilter を含むものだけを取り込み、既読にする。
/// パスワードは DB や appsettings に書かず、ユーザーシークレットか環境変数で渡す:
///   Channels__HotPepper__ImapPassword / Channels__Rakuten__ImapPassword
/// </summary>
public sealed class ImapMailImporter(AppDbContext db, ExternalImportService importer, IConfiguration config, ShopClock clock, ILogger<ImapMailImporter> logger)
{
    public async Task<int> PollAsync(ChannelSetting channel, CancellationToken ct = default)
    {
        var password = config[$"Channels:{channel.Source}:ImapPassword"];
        if (string.IsNullOrWhiteSpace(channel.ImapHost) || string.IsNullOrWhiteSpace(channel.ImapUser) || string.IsNullOrEmpty(password))
        {
            await SetErrorAsync(channel.Id, $"IMAP の設定が足りません（サーバー・ユーザー・パスワード Channels__{channel.Source}__ImapPassword）。", ct);
            return 0;
        }

        try
        {
            using var client = new ImapClient();
            await client.ConnectAsync(channel.ImapHost, channel.ImapPort, MailKit.Security.SecureSocketOptions.Auto, ct);
            await client.AuthenticateAsync(channel.ImapUser, password, ct);
            var folder = await client.GetFolderAsync(channel.ImapFolder, ct);
            await folder.OpenAsync(FolderAccess.ReadWrite, ct);

            SearchQuery query = SearchQuery.NotSeen;
            if (!string.IsNullOrWhiteSpace(channel.SenderFilter)) query = query.And(SearchQuery.FromContains(channel.SenderFilter));
            var count = 0;
            foreach (var uid in await folder.SearchAsync(query, ct))
            {
                var message = await folder.GetMessageAsync(uid, ct);
                var text = $"件名: {message.Subject}\n\n{message.TextBody ?? message.HtmlBody ?? ""}";
                await importer.ImportAsync(text, message.Date.LocalDateTime, channel.Source, message.Subject, ct);
                await folder.AddFlagsAsync(uid, MessageFlags.Seen, true, ct);
                count++;
            }

            await client.DisconnectAsync(true, ct);
            return count;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "{Channel} のメールを読めませんでした", channel.Source);
            await SetErrorAsync(channel.Id, "メールボックスに接続できませんでした: " + ex.Message, ct);
            return 0;
        }
    }

    private async Task SetErrorAsync(int channelId, string message, CancellationToken ct)
    {
        var c = await db.ChannelSettings.FirstAsync(x => x.Id == channelId, ct);
        c.LastError = message.Length > 300 ? message[..300] : message;
        c.LastErrorAt = clock.Now;
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>IMAP で取り込む設定の経路を、定期的に（既定は 5 分ごと）見に行く。</summary>
public sealed class ImapPollingService(IServiceScopeFactory scopes, IConfiguration config, ILogger<ImapPollingService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, config.GetValue("Channels:PollMinutes", 5))));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var channels = await db.ChannelSettings.AsNoTracking()
                    .Where(c => c.Enabled && c.ImportMode == ChannelImportMode.Imap).ToListAsync(stoppingToken);
                foreach (var c in channels)
                {
                    var n = await scope.ServiceProvider.GetRequiredService<ImapMailImporter>().PollAsync(c, stoppingToken);
                    if (n > 0) logger.LogInformation("{Channel} の通知メールを {Count} 件取り込みました", c.Source, n);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "通知メールの取り込みで問題が起きました");
            }
        }
    }
}
