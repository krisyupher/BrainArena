using BrainArena.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BrainArena.Infrastructure.Data.Configurations;

public class PlayerRatingConfiguration : IEntityTypeConfiguration<PlayerRating>
{
    public void Configure(EntityTypeBuilder<PlayerRating> builder)
    {
        builder.HasKey(r => new { r.UserId, r.GameMode });
        builder.Property(r => r.GameMode).HasMaxLength(50);

        builder.HasOne(r => r.User)
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // Per-mode leaderboards read (GameMode, Rating desc).
        builder.HasIndex(r => new { r.GameMode, r.Rating });
    }
}
