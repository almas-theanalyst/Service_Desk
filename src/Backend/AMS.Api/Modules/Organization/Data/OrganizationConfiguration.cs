using AMS.Api.Modules.Organization.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.Organization.Data;

internal sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Location", "Organization");
        builder.HasKey(location => location.Id);

        builder.Property(location => location.LocationCode).HasMaxLength(20).IsRequired();
        builder.Property(location => location.LocationName).HasMaxLength(100).IsRequired();
        builder.Property(location => location.CreatedBy).HasMaxLength(100);
        builder.Property(location => location.ModifiedBy).HasMaxLength(100);

        builder.HasIndex(location => location.LocationCode)
               .IsUnique()
               .HasDatabaseName("UX_Location_Code");

        // At most one head office. Two makes "hand over to HO" ambiguous, and
        // the ambiguity surfaces as assets shipped to the wrong site.
        builder.HasIndex(location => location.IsHeadOffice)
               .IsUnique()
               .HasFilter("[IsHeadOffice] = 1")
               .HasDatabaseName("UX_Location_OneHeadOffice");
    }
}

internal sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Department", "Organization");
        builder.HasKey(department => department.Id);

        builder.Property(department => department.DepartmentName).HasMaxLength(100).IsRequired();
        builder.Property(department => department.CreatedBy).HasMaxLength(100);
        builder.Property(department => department.ModifiedBy).HasMaxLength(100);

        builder.HasIndex(department => department.DepartmentName)
               .IsUnique()
               .HasDatabaseName("UX_Department_Name");
    }
}

internal sealed class VendorConfiguration : IEntityTypeConfiguration<Vendor>
{
    public void Configure(EntityTypeBuilder<Vendor> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Vendor", "Organization");
        builder.HasKey(vendor => vendor.Id);

        builder.Property(vendor => vendor.VendorName).HasMaxLength(150).IsRequired();
        builder.Property(vendor => vendor.ContactPerson).HasMaxLength(120);
        builder.Property(vendor => vendor.Phone).HasMaxLength(40);
        builder.Property(vendor => vendor.Email).HasMaxLength(256);
        builder.Property(vendor => vendor.CreatedBy).HasMaxLength(100);
        builder.Property(vendor => vendor.ModifiedBy).HasMaxLength(100);

        builder.HasIndex(vendor => vendor.VendorName)
               .IsUnique()
               .HasDatabaseName("UX_Vendor_Name");
    }
}

internal sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Employee", "Organization");
        builder.HasKey(employee => employee.Id);

        builder.Property(employee => employee.EmployeeCode).HasMaxLength(30).IsRequired();
        builder.Property(employee => employee.FullName).HasMaxLength(150).IsRequired();
        builder.Property(employee => employee.Email).HasMaxLength(256);
        builder.Property(employee => employee.Phone).HasMaxLength(40);
        builder.Property(employee => employee.CreatedBy).HasMaxLength(100);
        builder.Property(employee => employee.ModifiedBy).HasMaxLength(100);
        builder.Property(employee => employee.RowVersion).IsRowVersion();

        builder.HasIndex(employee => employee.EmployeeCode)
               .IsUnique()
               .HasDatabaseName("UX_Employee_Code");

        // Branch leads the covering index because every scoped read filters on
        // it first.
        builder.HasIndex(employee => new { employee.LocationId, employee.FullName })
               .HasDatabaseName("IX_Employee_Location");

        builder.HasOne(employee => employee.Department)
               .WithMany()
               .HasForeignKey(employee => employee.DepartmentId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(employee => employee.Location)
               .WithMany()
               .HasForeignKey(employee => employee.LocationId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(employee => employee.ReportingManager)
               .WithMany()
               .HasForeignKey(employee => employee.ReportingManagerId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ApplicationConfiguration : IEntityTypeConfiguration<Application>
{
    public void Configure(EntityTypeBuilder<Application> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Application", "Organization");
        builder.HasKey(application => application.Id);

        builder.Property(application => application.ApplicationName).HasMaxLength(100).IsRequired();
        builder.Property(application => application.CreatedBy).HasMaxLength(100);
        builder.Property(application => application.ModifiedBy).HasMaxLength(100);

        builder.HasIndex(application => application.ApplicationName)
               .IsUnique()
               .HasDatabaseName("UX_Application_Name");
    }
}

internal sealed class EmployeeApplicationConfiguration : IEntityTypeConfiguration<EmployeeApplication>
{
    public void Configure(EntityTypeBuilder<EmployeeApplication> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("EmployeeApplication", "Organization");
        builder.HasKey(grant => grant.Id);

        builder.Property(grant => grant.ApplicationLoginId).HasMaxLength(100);
        builder.Property(grant => grant.CreatedBy).HasMaxLength(100);
        builder.Property(grant => grant.ModifiedBy).HasMaxLength(100);

        builder.HasOne(grant => grant.Employee)
               .WithMany()
               .HasForeignKey(grant => grant.EmployeeId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(grant => grant.Application)
               .WithMany()
               .HasForeignKey(grant => grant.ApplicationId)
               .OnDelete(DeleteBehavior.Restrict);

        // One *active* grant per application per employee. Filtered, so the
        // revoked history can hold as many rows as it needs.
        builder.HasIndex(grant => new { grant.EmployeeId, grant.ApplicationId })
               .IsUnique()
               .HasFilter("[RevokedOnUtc] IS NULL")
               .HasDatabaseName("UX_EmployeeApplication_OneActive");
    }
}
