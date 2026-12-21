# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, so this layer is cached until a .csproj changes.
COPY global.json ./
COPY src/TooGoodToGo.Api/TooGoodToGo.Api.csproj src/TooGoodToGo.Api/
COPY src/Modules/TooGoodToGo.Identity/TooGoodToGo.Identity.csproj src/Modules/TooGoodToGo.Identity/
COPY src/Modules/TooGoodToGo.Partners/TooGoodToGo.Partners.csproj src/Modules/TooGoodToGo.Partners/
RUN dotnet restore src/TooGoodToGo.Api/TooGoodToGo.Api.csproj

COPY src/ src/
RUN dotnet publish src/TooGoodToGo.Api/TooGoodToGo.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# curl is only for the container health check
RUN apt-get update && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app .

# the image already runs as non-root "app" user on port 8080
USER $APP_UID
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
ENTRYPOINT ["dotnet", "TooGoodToGo.Api.dll"]
