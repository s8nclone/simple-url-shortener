# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/UrlShortener.Api/UrlShortener.Api.csproj", "src/UrlShortener.Api/"]
RUN dotnet restore "src/UrlShortener.Api/UrlShortener.Api.csproj"

COPY ["src/UrlShortener.Api/", "src/UrlShortener.Api/"]
WORKDIR "/src/src/UrlShortener.Api"
RUN dotnet publish "UrlShortener.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Create data directory for SQLite persistence.
# Note: Runs as default container user (root) so Render persistent disks mounted at /data
# and relative SQLite paths in /app remain writable at runtime.
RUN mkdir -p /data

ENV ASPNETCORE_HTTP_PORTS=8080
ENV ASPNETCORE_ENVIRONMENT=Production
ENV OpenApi__EnableInProduction=true
ENV Database__Provider=Sqlite
ENV ConnectionStrings__DefaultConnection="Data Source=/data/urlshortener.db"

EXPOSE 8080

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "UrlShortener.Api.dll"]
