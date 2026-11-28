using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using UrlShortener.Api.Domain;

namespace UrlShortener.Api.Data;

public sealed class UrlShortenerDbContext(DbContextOptions<UrlShortenerDbContext> options) : DbContext(options)
{
    public DbSet<ShortenedUrl> ShortenedUrls => Set<ShortenedUrl>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        var entity = modelBuilder.Entity<ShortenedUrl>();

        entity.ToTable("ShortenedUrls");
        entity.HasKey(x => x.Id);

        entity.Property(x => x.OriginalUrl)
            .IsRequired()
            .HasMaxLength(2048);

        entity.Property(x => x.ShortCode)
            .IsRequired()
            .HasMaxLength(32);

        entity.Property(x => x.ClickCount)
            .HasDefaultValue(0L);

        entity.HasIndex(x => x.ShortCode)
            .IsUnique();

        entity.HasIndex(x => x.OriginalUrl);

        if (Database.IsSqlite())
        {
            var utcTicksConverter = new ValueConverter<DateTimeOffset, long>(
                v => v.UtcTicks,
                v => new DateTimeOffset(v, TimeSpan.Zero));

            entity.Property(x => x.CreatedAtUtc).HasConversion(utcTicksConverter);
            entity.Property(x => x.ExpiresAtUtc).HasConversion(utcTicksConverter);
            entity.Property(x => x.LastAccessedAtUtc).HasConversion(utcTicksConverter);
        }
    }
}
