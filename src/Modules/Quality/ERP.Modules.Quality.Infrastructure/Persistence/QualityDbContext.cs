using ERP.BuildingBlocks.Persistence;
using ERP.Modules.Quality.Application.Abstractions;
using ERP.Modules.Quality.Domain.Inspections;
using ERP.SharedKernel.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Quality.Infrastructure.Persistence;

public sealed class QualityDbContext(
    DbContextOptions<QualityDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock), IQualityDbContext
{
    protected override string Schema => "quality";

    public DbSet<QualityInspection> Inspections => Set<QualityInspection>();
    public DbSet<NonConformanceReport> Ncrs => Set<NonConformanceReport>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<QualityInspection>(b =>
        {
            b.ToTable("inspections");
            b.HasKey(x => x.Id);
            b.Property(x => x.InspectionNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.ItemLabel).HasMaxLength(200).IsRequired();
            b.Property(x => x.ReferenceNumber).HasMaxLength(100).IsRequired();
            b.Property(x => x.Notes).HasMaxLength(500);
            b.HasIndex(x => new { x.TenantId, x.InspectionNumber }).IsUnique();
        });

        modelBuilder.Entity<NonConformanceReport>(b =>
        {
            b.ToTable("ncrs");
            b.HasKey(x => x.Id);
            b.Property(x => x.NcrNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.DefectCode).HasMaxLength(40).IsRequired();
            b.Property(x => x.Severity).HasMaxLength(32).IsRequired();
            b.Property(x => x.RootCause).HasMaxLength(500);
            b.Property(x => x.CorrectiveAction).HasMaxLength(500);
            b.HasIndex(x => new { x.TenantId, x.NcrNumber }).IsUnique();
        });
    }
}
