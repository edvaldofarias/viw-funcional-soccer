using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Viw.Domain.Competition;

namespace Viw.Infrastructure.Persistence.Configurations;

internal sealed class HomeConfiguration : IEntityTypeConfiguration<HomePublication>,
    IEntityTypeConfiguration<HomeInstructor>, IEntityTypeConfiguration<HomePhoto>
{
    public void Configure(EntityTypeBuilder<HomePublication> builder)
    {
        EntityConfiguration.ConfigureBase(builder);
        builder.ToTable(table => table.HasCheckConstraint("CK_HomePublication_Content",
            "[Slot] = 1 AND ISJSON([ContentJson]) = 1"));
        builder.HasIndex(x => x.Slot).IsUnique();
        builder.Property(x => x.ContentJson).HasColumnType("nvarchar(max)").Metadata.SetMaxLength(null);
        builder.HasMany(x => x.Teachers).WithOne().HasForeignKey(x => x.PublicationId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<HomeInstructor> builder)
    {
        builder.HasKey(x => x.CoachId);
        builder.HasOne(x => x.Coach).WithMany().HasForeignKey(x => x.CoachId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<HomePhoto>().WithMany().HasForeignKey(x => x.PhotoId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.Role).HasMaxLength(200);
        builder.Property(x => x.Bio).HasMaxLength(1000);
    }

    public void Configure(EntityTypeBuilder<HomePhoto> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
    }
}
