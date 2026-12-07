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

RUN mkdir -p /app/local_uploads && chown -R $APP_UID:$APP_UID /app
COPY --from=build --chown=$APP_UID:$APP_UID /app/publish .

USER $APP_UID

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

ENTRYPOINT ["dotnet", "FarmaDeyMuo.Api.dll"]
