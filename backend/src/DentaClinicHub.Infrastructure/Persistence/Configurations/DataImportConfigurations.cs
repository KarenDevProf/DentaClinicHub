using DentaClinicHub.Domain.DataImport;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DentaClinicHub.Infrastructure.Persistence.Configurations;

internal sealed class ImportBatchConfiguration : IEntityTypeConfiguration<ImportBatch>
{
    public void Configure(EntityTypeBuilder<ImportBatch> builder)
    {
        builder.ToTable("ImportBatches");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.HasAlternateKey(b => new { b.TenantId, b.Id });
        builder.Property(b => b.Kind).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(b => b.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(b => b.FileName).HasMaxLength(ImportBatch.FileNameMaxLength);
        builder.Property(b => b.FileHash).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(b => b.HeadersJson).HasMaxLength(-1);
        builder.Property(b => b.MappingJson).HasMaxLength(4000);
        builder.HasIndex(b => new { b.TenantId, b.Kind, b.CreatedAtUtc });
        builder.HasIndex(b => new { b.TenantId, b.FileHash });
        builder.HasIndex(b => new { b.Status, b.CreatedAtUtc });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(b => b.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class ImportRowConfiguration : IEntityTypeConfiguration<ImportRow>
{
    public void Configure(EntityTypeBuilder<ImportRow> builder)
    {
        builder.ToTable("ImportRows");
        builder.HasKey(r => new { r.BatchId, r.RowNumber });
        builder.Property(r => r.CellsJson).HasMaxLength(-1);
        builder.Property(r => r.Outcome).HasConversion<string>().HasMaxLength(30).IsUnicode(false);
        builder.Property(r => r.Fingerprint).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(r => r.Reason).HasMaxLength(100).IsUnicode(false);
        builder.HasOne<ImportBatch>().WithMany()
            .HasForeignKey(r => new { r.TenantId, r.BatchId })
            .HasPrincipalKey(b => new { b.TenantId, b.Id })
            .OnDelete(DeleteBehavior.Cascade);

        // "Already imported": the same row of an earlier committed file.
        builder.HasIndex(r => new { r.TenantId, r.Fingerprint });
    }
}
