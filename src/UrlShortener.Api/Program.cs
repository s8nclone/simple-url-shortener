using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using UrlShortener.Api.Contracts;
using UrlShortener.Api.Data;
using UrlShortener.Api.Endpoints;
using UrlShortener.Api.Infrastructure;
using UrlShortener.Api.Options;
using UrlShortener.Api.Services;

var builder = WebApplication.CreateBuilder(args);

if (Environment.GetEnvironmentVariable("PORT") is { Length: > 0 } port)
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

builder.Services.AddDbContext<UrlShortenerDbContext>((serviceProvider, options) =>
{
    var configuration = serviceProvider.GetRequiredService<IConfiguration>();
    var provider = configuration["Database:Provider"] ?? "Sqlite";
    var connectionString = configuration.GetConnectionString("DefaultConnection")
        ?? "Data Source=urlshortener.db";

    if (string.Equals(provider, "SqlServer", StringComparison.OrdinalIgnoreCase))
    {
        options.UseSqlServer(connectionString);
    }
    else
    {
        options.UseSqlite(connectionString);
    }
});

builder.Services.Configure<UrlShortenerOptions>(
    builder.Configuration.GetSection(UrlShortenerOptions.SectionName));
builder.Services.Configure<CleanupOptions>(
    builder.Configuration.GetSection(CleanupOptions.SectionName));

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options =>
{
    options.AddSchemaTransformer((schema, context, _) =>
    {
        if (context.JsonTypeInfo.Type == typeof(ShortenUrlRequest))
        {
            schema.Required = new HashSet<string>(StringComparer.Ordinal) { "originalUrl" };
            schema.Examples =
            [
                new JsonObject
                {
                    ["originalUrl"] = "https://example.com"
                }
            ];
        }

        return Task.CompletedTask;
    });
});
builder.Services.AddUrlShortenerRateLimiting(builder.Configuration);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IShortCodeGenerator, Base62ShortCodeGenerator>();
builder.Services.AddSingleton<IUrlValidator, UrlValidator>();
builder.Services.AddScoped<IUrlShortenerService, UrlShortenerService>();
builder.Services.AddSingleton<ExpiredUrlCleanupService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ExpiredUrlCleanupService>());

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<UrlShortenerDbContext>();

    if (db.Database.IsSqlite())
    {
        var sqliteBuilder = new SqliteConnectionStringBuilder(db.Database.GetConnectionString());
        if (!string.IsNullOrWhiteSpace(sqliteBuilder.DataSource)
            && !string.Equals(sqliteBuilder.DataSource, ":memory:", StringComparison.OrdinalIgnoreCase))
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(sqliteBuilder.DataSource));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }

        await db.Database.MigrateAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;");
    }
    else
    {
        await db.Database.EnsureCreatedAsync();
    }
}

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment()
    || builder.Configuration.GetValue<bool>("OpenApi:EnableInProduction"))
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "URL Shortener API v1");
    });
}

if (Environment.GetEnvironmentVariable("PORT") is null)
{
    app.UseHttpsRedirection();
}

app.UseRateLimiter();

app.MapUrlShortenerEndpoints();

app.Run();

public partial class Program;
