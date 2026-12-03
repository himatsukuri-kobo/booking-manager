using System.Globalization;
using System.Threading.RateLimiting;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using BookingManager.Data;
using BookingManager.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.WebEncoders;

var builder = WebApplication.CreateBuilder(args);

// 業種プリセット（yoga / salon / seitai）。環境変数 Shop__Preset=salon などでも切り替えられる
var preset = builder.Configuration["Shop:Preset"] ?? ShopPresets.DefaultKey;
if (!ShopPresets.Exists(preset))
{
    throw new InvalidOperationException($"Shop:Preset「{preset}」はありません。{string.Join(" / ", ShopPresets.All.Select(p => p.Key))} から選んでください。");
}

// DB: SQLite。プリセットごとに別のファイル（App_Data/booking-yoga.db など）にするので、切り替えて起動し直せば別のお店になる
var connectionString = (builder.Configuration.GetConnectionString("Default") ?? "Data Source=App_Data/booking-{preset}.db")
    .Replace("{preset}", preset.ToLowerInvariant());
var dataSource = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connectionString).DataSource;
if (Path.GetDirectoryName(Path.GetFullPath(dataSource)) is { } dir) Directory.CreateDirectory(dir);
builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(connectionString));

// 管理者ログイン（ASP.NET Core Identity）。お客さんはログインなしで予約できる
builder.Services
    .AddIdentity<IdentityUser, IdentityRole>(o =>
    {
        o.Password.RequiredLength = 8;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        o.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.LogoutPath = "/Account/Logout";
    o.AccessDeniedPath = "/Account/Login";
    o.Cookie.Name = "BookingManager.Auth";
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
});

builder.Services.AddRazorPages(o =>
{
    o.Conventions.AuthorizeFolder("/Admin");
});

// 日本語を &#x...; にせず、そのまま HTML に出す
builder.Services.Configure<WebEncoderOptions>(o => o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(sp => new ShopClock(sp.GetRequiredService<TimeProvider>(), builder.Configuration["Shop:TimeZone"]));
builder.Services.AddScoped<AvailabilityService>();
builder.Services.AddScoped<BookingService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddSingleton<ManageTokens>();

// 外部の予約サイト（ホットペッパービューティー・楽天ビューティ）: 通知メールの取り込み・枠の同期・経路ごとの集計
builder.Services.AddScoped<BookingManager.Services.Channels.SlotSyncService>();
builder.Services.AddScoped<BookingManager.Services.Channels.ExternalImportService>();
builder.Services.AddScoped<BookingManager.Services.Channels.ImapMailImporter>();
builder.Services.AddScoped<BookingManager.Services.Channels.ChannelReport>();
builder.Services.AddHostedService<BookingManager.Services.Channels.ImapPollingService>();

// メール: 既定は送信箱（DB に残すだけ）。Mail:Mode=Smtp で実際に送る
builder.Services.Configure<MailOptions>(builder.Configuration.GetSection("Mail"));
if (string.Equals(builder.Configuration["Mail:Mode"], "Smtp", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<IMailTransport, SmtpMailTransport>();
}
else
{
    builder.Services.AddSingleton<IMailTransport, OutboxMailTransport>();
}

// 前日のリマインドを定期的に送る（Mail:ReminderEnabled=false で止められる）
if (builder.Configuration.GetValue("Mail:ReminderEnabled", true))
{
    builder.Services.AddHostedService<ReminderBackgroundService>();
}

// 「予約の確認・変更」の総当たり対策: 同じ IP から 1 分に 20 回まで
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(RateLimits.Lookup, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

var app = builder.Build();

// 初回起動時: マイグレーションを当て、架空のサンプルデータと管理者を作る
using (var scope = app.Services.CreateScope())
{
    await SeedData.InitializeAsync(scope.ServiceProvider, app.Configuration);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

var ja = new CultureInfo("ja-JP");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(ja),
    SupportedCultures = [ja],
    SupportedUICultures = [ja],
});

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages().WithStaticAssets();

app.Run();

// WebApplicationFactory などから参照できるようにする
public partial class Program;
