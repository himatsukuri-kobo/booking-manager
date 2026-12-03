using BookingManager.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<Menu> Menus => Set<Menu>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<BusinessHour> BusinessHours => Set<BusinessHour>();
    public DbSet<Holiday> Holidays => Set<Holiday>();
    public DbSet<ShopSetting> ShopSettings => Set<ShopSetting>();
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<MailLog> MailLogs => Set<MailLog>();
    public DbSet<ChannelSetting> ChannelSettings => Set<ChannelSetting>();
    public DbSet<ChannelImportLog> ChannelImportLogs => Set<ChannelImportLog>();
    public DbSet<SlotSyncTask> SlotSyncTasks => Set<SlotSyncTask>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Reservation>(e =>
        {
            e.Property(r => r.Code).HasMaxLength(9).IsRequired();
            e.HasIndex(r => r.Code).IsUnique();
            e.Property(r => r.CustomerName).HasMaxLength(50).IsRequired();
            e.Property(r => r.Phone).HasMaxLength(20).IsRequired();
            e.Property(r => r.Email).HasMaxLength(100);
            e.Property(r => r.Note).HasMaxLength(500);
            e.HasIndex(r => new { r.StartAt, r.EndAt });
            e.HasIndex(r => new { r.StaffId, r.StartAt });
            e.Property(r => r.ExternalId).HasMaxLength(50);
            e.HasIndex(r => new { r.Source, r.ExternalId }).IsUnique().HasFilter("\"ExternalId\" IS NOT NULL");

            // 二重予約の防止は BookingService が行う（アプリ内のロック＋書き込みロックを取ったトランザクション内での再チェック）。
            // 定員のあるグループレッスンや、担当ごとの重なりは「開始時刻ごとに 1 件」の一意制約では表せないため、DB の一意制約は使わない。

            e.HasOne(r => r.Menu).WithMany().HasForeignKey(r => r.MenuId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(r => r.Staff).WithMany().HasForeignKey(r => r.StaffId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Menu>()
            .HasMany(m => m.Staff)
            .WithMany(s => s.Menus)
            .UsingEntity(j => j.ToTable("MenuStaff"));

        builder.Entity<Staff>(e =>
        {
            e.Property(s => s.Color).HasMaxLength(7);
        });

        builder.Entity<MailLog>(e =>
        {
            e.Property(m => m.To).HasMaxLength(200).IsRequired();
            e.Property(m => m.Subject).HasMaxLength(200).IsRequired();
            e.HasIndex(m => m.CreatedAt);
            e.HasOne(m => m.Reservation).WithMany().HasForeignKey(m => m.ReservationId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ChannelSetting>(e =>
        {
            e.HasIndex(c => c.Source).IsUnique();
            e.Property(c => c.SenderFilter).HasMaxLength(100);
            e.Property(c => c.ImapHost).HasMaxLength(100);
            e.Property(c => c.ImapUser).HasMaxLength(100);
            e.Property(c => c.ImapFolder).HasMaxLength(50);
            e.Property(c => c.LastError).HasMaxLength(300);
        });

        builder.Entity<ChannelImportLog>(e =>
        {
            e.HasIndex(l => l.ReceivedAt);
            e.Property(l => l.Subject).HasMaxLength(200);
            e.Property(l => l.Message).HasMaxLength(300);
            e.Property(l => l.ExternalId).HasMaxLength(50);
            e.HasOne(l => l.Reservation).WithMany().HasForeignKey(l => l.ReservationId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<SlotSyncTask>(e =>
        {
            e.HasIndex(t => new { t.Status, t.StartAt });
            e.Property(t => t.StaffName).HasMaxLength(30);
            e.Property(t => t.MenuName).HasMaxLength(50);
            e.HasOne(t => t.Reservation).WithMany().HasForeignKey(t => t.ReservationId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<BusinessHour>().HasIndex(b => b.DayOfWeek).IsUnique();
        builder.Entity<Holiday>().HasIndex(h => h.Date).IsUnique();
        builder.Entity<Holiday>().Property(h => h.Note).HasMaxLength(50);
    }
}
