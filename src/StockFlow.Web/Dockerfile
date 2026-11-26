# Contexte de build : racine du dépôt (docker compose s'en charge)
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY Directory.Build.props global.json ./
COPY src/StockFlow.ServiceDefaults/StockFlow.ServiceDefaults.csproj src/StockFlow.ServiceDefaults/
COPY src/StockFlow.Web/StockFlow.Web.csproj src/StockFlow.Web/
RUN dotnet restore src/StockFlow.Web/StockFlow.Web.csproj
COPY src/StockFlow.ServiceDefaults/ src/StockFlow.ServiceDefaults/
COPY src/StockFlow.Web/ src/StockFlow.Web/
RUN dotnet publish src/StockFlow.Web/StockFlow.Web.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "StockFlow.Web.dll"]
