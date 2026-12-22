using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Viw.Domain.Competition;

namespace Viw.Infrastructure.Persistence;

public sealed class SelectionPhoto
{
    public Guid EditionId { get; set; }
    public Guid PhotoId { get; set; }
    public byte[] Jpeg { get; set; } = [];
}

public sealed class SelectionPhotoConfiguration : IEntityTypeConfiguration<SelectionPhoto>
{
    public void Configure(EntityTypeBuilder<SelectionPhoto> builder)
    {
        builder.HasKey(x => x.EditionId);
        builder.HasOne<ChampionshipEdition>().WithOne().HasForeignKey<SelectionPhoto>(x => x.EditionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.PhotoId).IsUnique();
    }
}
