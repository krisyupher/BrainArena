using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BrainArena.Infrastructure.Data.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.HasKey(p => p.Key);
        builder.Property(p => p.Key).HasMaxLength(30);
        builder.Property(p => p.Name).IsRequired().HasMaxLength(60);
        builder.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
    }
}

public class PurchaseConfiguration : IEntityTypeConfiguration<Purchase>
{
    public void Configure(EntityTypeBuilder<Purchase> builder)
    {
        builder.HasKey(p => p.Id);
        builder.Property(p => p.ProductKey).IsRequired().HasMaxLength(30);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);

        // One purchase per user and product — the entitlement check and idempotent re-purchase rely on it.
        builder.HasIndex(p => new { p.UserId, p.ProductKey }).IsUnique();

        builder.HasOne(p => p.User)
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(p => p.Product)
            .WithMany()
            .HasForeignKey(p => p.ProductKey)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class QuestionAudioConfiguration : IEntityTypeConfiguration<QuestionAudio>
{
    public void Configure(EntityTypeBuilder<QuestionAudio> builder)
    {
        builder.HasKey(a => a.QuestionId);
        builder.Property(a => a.ContentType).IsRequired().HasMaxLength(50);

        builder.HasOne(a => a.Question)
            .WithOne()
            .HasForeignKey<QuestionAudio>(a => a.QuestionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
