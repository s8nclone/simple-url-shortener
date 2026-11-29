using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using UrlShortener.Api.Domain;

namespace UrlShortener.Api.Data;

public sealed class UrlShortenerDbContext(DbContextOptions<UrlShortenerDbContext> options) : DbContext(options)
{
    public DbSet<ShortenedUrl> ShortenedUrls => Set<ShortenedUrl>();

    public DbSet<UrlClick> UrlClicks => Set<UrlClick>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        var urlEntity = modelBuilder.Entity<ShortenedUrl>();

        urlEntity.ToTable("ShortenedUrls");
        urlEntity.HasKey(x => x.Id);

        urlEntity.Property(x => x.OriginalUrl)
            .IsRequired()
            .HasMaxLength(2048);

        urlEntity.Property(x => x.ShortCode)
            .IsRequired()
            .HasMaxLength(32);

        urlEntity.Property(x => x.ClickCount)
            .HasDefaultValue(0L);

        urlEntity.HasIndex(x => x.ShortCode)
            .IsUnique();

        urlEntity.HasIndex(x => x.OriginalUrl);

        var clickEntity = modelBuilder.Entity<UrlClick>();

        clickEntity.ToTable("UrlClicks");
        clickEntity.HasKey(x => x.Id);

        clickEntity.Property(x => x.UserAgent)
            .HasMaxLength(512);

        clickEntity.Property(x => x.Referer)
            .HasMaxLength(2048);

        clickEntity.HasIndex(x => new { x.ShortenedUrlId, x.ClickedAtUtc });

        clickEntity.HasOne(x => x.ShortenedUrl)
            .WithMany(x => x.Clicks)
            .HasForeignKey(x => x.ShortenedUrlId)
            .OnDelete(DeleteBehavior.Cascade);

        if (Database.IsSqlite())
        {
            var utcTicksConverter = new ValueConverter<DateTimeOffset, long>(
                v => v.UtcTicks,
                v => new DateTimeOffset(v, TimeSpan.Zero));

            urlEntity.Property(x => x.CreatedAtUtc).HasConversion(utcTicksConverter);
            urlEntity.Property(x => x.ExpiresAtUtc).HasConversion(utcTicksConverter);
            urlEntity.Property(x => x.LastAccessedAtUtc).HasConversion(utcTicksConverter);
            clickEntity.Property(x => x.ClickedAtUtc).HasConversion(utcTicksConverter);
        }
    }
}
