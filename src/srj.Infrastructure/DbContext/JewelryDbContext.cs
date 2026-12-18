
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using srj.Domain.Models;
using srj.Infrastructure.Identity;

namespace srj.Infrastructure.DbContext;

public class JewelryDbContext : IdentityDbContext<ApplicationUser>
{
    public JewelryDbContext(DbContextOptions<JewelryDbContext> options) : base(options) { }

    public DbSet<JewelryItem> JewelryItems { get; set; }
    public DbSet<ItemCategory> ItemCategories { get; set; }
    public DbSet<MiscItemCategorySettings> MiscItemCategorySettings { get; set; }
    public DbSet<GoldPrice> GoldPrices { get; set; }
    public DbSet<SilverPrice> SilverPrices { get; set; }
    public DbSet<OutboxMessage> OutboxMessages { get; set; }
    public DbSet<PrintJob> PrintJobs { get; set; }
    public DbSet<PrinterSettings> PrinterSettings { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ApplicationUser>().Property(x => x.IsVerifiedAccess).HasDefaultValue(false);

        // --------------------------
        // Item Category
        // --------------------------
        modelBuilder.Entity<ItemCategory>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Metal).HasConversion<string>().HasMaxLength(10);
            entity.Property(e => e.IsMisc).HasDefaultValue(false);
            entity.HasIndex(e => new { e.Metal, e.Name, e.IsMisc }).IsUnique();
            entity.HasOne(e => e.MiscSettings)
                .WithOne(e => e.ItemCategory)
                .HasForeignKey<MiscItemCategorySettings>(e => e.ItemCategoryId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // --------------------------
        // Misc Item Category Settings
        // --------------------------
        modelBuilder.Entity<MiscItemCategorySettings>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.ItemCategoryId).IsUnique();
            entity.Property(e => e.PurityInPercentage).HasColumnType("decimal(5,2)");
            entity.Property(e => e.MakingChargePercentage).HasColumnType("decimal(10,2)");
            entity.Property(e => e.MakingChargeWeight).HasColumnType("decimal(10,2)");
            entity.Property(e => e.HallMarkCharge).HasColumnType("decimal(10,2)");
        });

        // --------------------------
        // Jewelry Item
        // --------------------------
        modelBuilder.Entity<JewelryItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Sku).IsUnique();
            entity.Property(e => e.Sku).HasMaxLength(50).IsRequired();
            entity.Property(e => e.WeightInGrams).HasColumnType("decimal(10,3)");
            entity.Property(e => e.StoneWeight).HasColumnType("decimal(10,3)");
            entity.Property(e => e.StonePrice).HasColumnType("decimal(10,2)");
            entity.Property(e => e.PurityInPercentage).HasColumnType("decimal(5,2)");
            entity.Property(e => e.MakingChargePercentage).HasColumnType("decimal(10,2)");
            entity.Property(e => e.MakingChargeWeight).HasColumnType("decimal(10,2)");
            entity.Property(e => e.HallMarkCharge).HasColumnType("decimal(10,2)");
            entity.Property(e => e.IsSold).HasColumnType("boolean").HasDefaultValue(false);
            entity.Property(e => e.WorkerName).HasColumnType("text").IsRequired(false);
            entity.HasOne(e => e.Category).WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
            entity.Property(e => e.BarcodeFilePath).HasMaxLength(500).IsRequired(false);
        });

        // --------------------------
        // Gold Price
        // --------------------------
        modelBuilder.Entity<GoldPrice>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.PriceDate).IsUnique();
            entity.Property(x => x.SellPrice24KImp).HasPrecision(18, 2);
            entity.Property(x => x.BuyPrice24KImp).HasPrecision(18, 2);
            entity.Property(x => x.SellPrice22K).HasPrecision(18, 2);
            entity.Property(x => x.SellPrice20K).HasPrecision(18, 2);
            entity.Property(x => x.SellPrice18K).HasPrecision(18, 2);
        });

        // --------------------------
        // Silver Price
        // --------------------------
        modelBuilder.Entity<SilverPrice>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.PriceDate).IsUnique();
            entity.Property(x => x.SellPriceSilly).HasPrecision(18, 2);
            entity.Property(x => x.BuyPriceSilly).HasPrecision(18, 2);
        });

        // --------------------------
        // Print Job
        // --------------------------
        modelBuilder.Entity<PrintJob>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Sku).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(30).IsRequired();
            entity.Property(x => x.ErrorMessage);
            entity.HasIndex(x => x.Status);
            entity.HasIndex(x => x.CreatedAt);
            entity.HasIndex(x => x.NextAttemptAt);
            entity.HasOne<JewelryItem>().WithMany().HasForeignKey(x => x.JewelryItemId).OnDelete(DeleteBehavior.Restrict);
        });

        // --------------------------
        // Outbox Message
        // --------------------------
        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Type).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Payload).IsRequired();
            entity.Property(x => x.ErrorMessage);
            entity.HasIndex(x => x.ProcessedAt);
            entity.HasIndex(x => x.CreatedAt);
            entity.HasIndex(x => x.NextAttemptAt);
        });

        // --------------------------
        // Printer Settings
        // --------------------------
        modelBuilder.Entity<PrinterSettings>(entity =>
        {
            entity.HasKey(x => x.Id);

            entity.Property(x => x.IsEnabled).HasDefaultValue(true);

            entity.Property(x => x.UpdatedAt).IsRequired();

            entity.HasData(new PrinterSettings
            {
                Id = 1,
                IsEnabled = true,
                UpdatedAt = new DateTime(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc)
            });
        });
    }
}
