using AMS.Api.Modules.Contracts.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.Contracts.Data;

internal sealed class ContractConfiguration : IEntityTypeConfiguration<Contract>
{
    public void Configure(EntityTypeBuilder<Contract> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Contract", "Contracts");
        builder.HasKey(contract => contract.Id);

        builder.Property(contract => contract.ContractNumber).HasMaxLength(40).IsRequired();
        builder.Property(contract => contract.ContractName).HasMaxLength(200).IsRequired();
        builder.Property(contract => contract.ContractType).HasConversion<string>().HasMaxLength(20);
        builder.Property(contract => contract.Remarks).HasMaxLength(1000);
        builder.Property(contract => contract.CreatedBy).HasMaxLength(100);
        builder.Property(contract => contract.ModifiedBy).HasMaxLength(100);
        builder.Property(contract => contract.RowVersion).IsRowVersion();

        builder.HasIndex(contract => contract.ContractNumber)
               .IsUnique()
               .HasDatabaseName("UX_Contract_Number");

        // The nightly expiry scan reads this range. Leading with EndDate keeps
        // it a seek over a narrow window rather than a scan of every contract.
        builder.HasIndex(contract => contract.EndDate)
               .HasDatabaseName("IX_Contract_EndDate");

        builder.ToTable(table => table.HasCheckConstraint(
            "CK_Contract_Window",
            "[EndDate] >= [StartDate]"));
    }
}

internal sealed class ContractAssetConfiguration : IEntityTypeConfiguration<ContractAsset>
{
    public void Configure(EntityTypeBuilder<ContractAsset> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ContractAsset", "Contracts");
        // Matching soft-delete filter. Contract is filtered on IsDeleted, and this
        // is the required end of that relationship — without the same filter
        // here, querying this table directly returns rows whose contract has been
        // deleted, which is the one thing the soft delete was supposed to stop.
        builder.HasQueryFilter(link => !link.Contract!.IsDeleted);

        builder.HasKey(link => link.Id);

        builder.HasOne(link => link.Contract)
               .WithMany()
               .HasForeignKey(link => link.ContractId)
               .OnDelete(DeleteBehavior.Cascade);

        // Linking the same asset twice is always a mistake, and a duplicate
        // makes the covered-asset count wrong in a way nobody notices.
        builder.HasIndex(link => new { link.ContractId, link.AssetId })
               .IsUnique()
               .HasDatabaseName("UX_ContractAsset_NoDuplicates");
    }
}

internal sealed class ContractDocumentConfiguration : IEntityTypeConfiguration<ContractDocument>
{
    public void Configure(EntityTypeBuilder<ContractDocument> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ContractDocument", "Contracts");
        // Matching soft-delete filter. Contract is filtered on IsDeleted, and this
        // is the required end of that relationship — without the same filter
        // here, querying this table directly returns rows whose contract has been
        // deleted, which is the one thing the soft delete was supposed to stop.
        builder.HasQueryFilter(document => !document.Contract!.IsDeleted);

        builder.HasKey(document => document.Id);

        builder.Property(document => document.FilePath).HasMaxLength(400).IsRequired();
        builder.Property(document => document.FileName).HasMaxLength(260);

        builder.HasOne(document => document.Contract)
               .WithMany()
               .HasForeignKey(document => document.ContractId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ContractReminderLogConfiguration : IEntityTypeConfiguration<ContractReminderLog>
{
    public void Configure(EntityTypeBuilder<ContractReminderLog> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ContractReminderLog", "Contracts");
        // Matching soft-delete filter. Contract is filtered on IsDeleted, and this
        // is the required end of that relationship — without the same filter
        // here, querying this table directly returns rows whose contract has been
        // deleted, which is the one thing the soft delete was supposed to stop.
        builder.HasQueryFilter(log => !log.Contract!.IsDeleted);

        builder.HasKey(log => log.Id);

        builder.Property(log => log.SentTo).HasMaxLength(400);

        builder.HasOne(log => log.Contract)
               .WithMany()
               .HasForeignKey(log => log.ContractId)
               .OnDelete(DeleteBehavior.Cascade);

        // What makes the daily scan idempotent: one reminder per contract per
        // threshold, whatever happens to the job.
        builder.HasIndex(log => new { log.ContractId, log.DaysBeforeExpiry })
               .IsUnique()
               .HasDatabaseName("UX_ContractReminderLog_OncePerThreshold");
    }
}
