using Microsoft.EntityFrameworkCore;

namespace Certificates.Web.Data;

public sealed class CertificatesDbContext(DbContextOptions<CertificatesDbContext> options) : DbContext(options)
{
    public const string CertificateCounter = "Certificate";

    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<CertificateType> CertificateTypes => Set<CertificateType>();
    public DbSet<Certificate> Certificates => Set<Certificate>();
    public DbSet<NumberCounter> NumberCounters => Set<NumberCounter>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<MailOut> MailOuts => Set<MailOut>();
    public DbSet<MailOutItem> MailOutItems => Set<MailOutItem>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<AppUser>(e =>
        {
            e.Property(x => x.UserName).HasMaxLength(100).IsRequired();
            e.Property(x => x.DisplayName).HasMaxLength(150).IsRequired();
            e.Property(x => x.PasswordHash).HasMaxLength(500).IsRequired();
            e.Property(x => x.CreatedUtc).HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasIndex(x => x.UserName).IsUnique();
        });

        b.Entity<CertificateType>(e =>
        {
            e.Property(x => x.NameEn).HasMaxLength(200).IsRequired();
            e.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
            e.Property(x => x.CreatedUtc).HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasIndex(x => x.NameEn).IsUnique();
        });

        b.Entity<Certificate>(e =>
        {
            e.Property(x => x.Number).HasMaxLength(30).IsRequired();
            e.Property(x => x.VerifyCode).HasMaxLength(32).IsUnicode(false).IsRequired();
            e.Property(x => x.CourseNameEn).HasMaxLength(200).IsRequired();
            e.Property(x => x.CourseNameAr).HasMaxLength(200).IsRequired();
            e.Property(x => x.PersonName).HasMaxLength(150).IsRequired();
            e.Property(x => x.QatarId).HasMaxLength(20).IsUnicode(false).IsRequired();
            e.Property(x => x.Nationality).HasMaxLength(100).IsRequired();
            e.Property(x => x.RevokeReason).HasMaxLength(500);
            e.Property(x => x.CreatedUtc).HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => x.Serial).IsUnique();
            e.HasIndex(x => x.VerifyCode).IsUnique();
            e.HasIndex(x => x.QatarId);
            e.HasOne(x => x.CertificateType).WithMany().HasForeignKey(x => x.CertificateTypeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RevokedByUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ImportBatch).WithMany().HasForeignKey(x => x.ImportBatchId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ImportBatch>(e =>
        {
            e.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            e.Property(x => x.FirstNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.LastNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.CreatedUtc).HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasOne(x => x.CertificateType).WithMany().HasForeignKey(x => x.CertificateTypeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<MailOut>(e =>
        {
            e.Property(x => x.Token).HasMaxLength(40).IsUnicode(false).IsRequired();
            e.Property(x => x.ToAddress).HasMaxLength(254).IsRequired();
            e.Property(x => x.LinkBaseUrl).HasMaxLength(300).IsRequired();
            e.Property(x => x.LastError).HasMaxLength(500);
            e.Property(x => x.CreatedUtc).HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasIndex(x => x.Token).IsUnique();
            e.HasIndex(x => new { x.Status, x.NextAttemptUtc });
            e.HasIndex(x => x.ImportBatchId);
            e.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ImportBatch>().WithMany().HasForeignKey(x => x.ImportBatchId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.MailOutId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<MailOutItem>(e =>
        {
            e.HasKey(x => new { x.MailOutId, x.CertificateId });
            e.HasIndex(x => x.CertificateId);
            e.HasOne(x => x.Certificate).WithMany().HasForeignKey(x => x.CertificateId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<NumberCounter>(e =>
        {
            e.HasKey(x => x.Name);
            e.Property(x => x.Name).HasMaxLength(50).IsUnicode(false);
            e.HasData(new NumberCounter { Name = CertificateCounter, NextValue = 1 });
        });
    }
}
