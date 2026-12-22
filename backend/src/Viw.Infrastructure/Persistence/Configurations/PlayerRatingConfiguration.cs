using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Viw.Domain.Competition;

namespace Viw.Infrastructure.Persistence.Configurations;

public sealed class PlayerRatingConfiguration : IEntityTypeConfiguration<PlayerRating>
{
    public void Configure(EntityTypeBuilder<PlayerRating> builder)
    {
        EntityConfiguration.ConfigureBase(builder);
        builder.Property(x => x.Voter).IsUnicode(false).HasMaxLength(64);
        builder.HasOne<Player>().WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.PlayerId, x.Voter }).IsUnique();
        builder.ToTable(table => table.HasCheckConstraint("CK_PlayerRating_Scores",
            "[Group] BETWEEN 0 AND 5 AND [Skill] BETWEEN 0 AND 5 AND [Pressure] BETWEEN 0 AND 5 " +
            "AND [Effort] BETWEEN 0 AND 5 AND [FairPlay] BETWEEN 0 AND 5 AND [Vision] BETWEEN 0 AND 5"));
    }
}
