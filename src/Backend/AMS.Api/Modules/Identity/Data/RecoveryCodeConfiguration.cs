using AMS.Api.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.Identity.Data;

internal sealed class UserRecoveryCodeConfiguration : IEntityTypeConfiguration<UserRecoveryCode>
{
    public void Configure(EntityTypeBuilder<UserRecoveryCode> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("UserRecoveryCode", "Identity");
        builder.HasKey(code => code.Id);

        builder.Property(code => code.CodeHash).HasMaxLength(500).IsRequired();

        builder.HasOne(code => code.User)
               .WithMany(user => user.RecoveryCodes)
               .HasForeignKey(code => code.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        // The verification path looks up a user's unused codes; leading with
        // UserId keeps that a seek rather than a scan of every code ever issued.
        builder.HasIndex(code => new { code.UserId, code.UsedOnUtc })
               .HasDatabaseName("IX_UserRecoveryCode_UserUnused");
    }
}
