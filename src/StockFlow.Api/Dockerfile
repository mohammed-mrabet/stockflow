# Contexte de build : racine du dépôt (docker compose s'en charge)
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY Directory.Build.props global.json ./
COPY src/StockFlow.Domain/StockFlow.Domain.csproj src/StockFlow.Domain/
COPY src/StockFlow.Contracts/StockFlow.Contracts.csproj src/StockFlow.Contracts/
COPY src/StockFlow.Application/StockFlow.Application.csproj src/StockFlow.Application/
COPY src/StockFlow.Infrastructure/StockFlow.Infrastructure.csproj src/StockFlow.Infrastructure/
COPY src/StockFlow.ServiceDefaults/StockFlow.ServiceDefaults.csproj src/StockFlow.ServiceDefaults/
COPY src/StockFlow.Api/StockFlow.Api.csproj src/StockFlow.Api/
RUN dotnet restore src/StockFlow.Api/StockFlow.Api.csproj
COPY src/ src/
RUN dotnet publish src/StockFlow.Api/StockFlow.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "StockFlow.Api.dll"]
