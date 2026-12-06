# ============================================================
# Multi-stage Dockerfile for FarmaDeyMuo ASP.NET Core 10 API
# Optimized for Render Free/Starter Docker deployments
# ============================================================
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/FarmaDeyMuo.Api/FarmaDeyMuo.Api.csproj", "src/FarmaDeyMuo.Api/"]
RUN dotnet restore "src/FarmaDeyMuo.Api/FarmaDeyMuo.Api.csproj"

COPY ["src/FarmaDeyMuo.Api/", "src/FarmaDeyMuo.Api/"]
WORKDIR /src/src/FarmaDeyMuo.Api
RUN dotnet publish "FarmaDeyMuo.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Install curl for container HEALTHCHECK and create non-root user
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/* \
    && adduser --disabled-password --gecos "" appuser \
    && mkdir -p /app/local_uploads \
    && chown -R appuser:appuser /app
USER appuser

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
  CMD curl -fsS http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "FarmaDeyMuo.Api.dll"]
