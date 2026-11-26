FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY Directory.Build.props global.json ./
COPY src/StockFlow.Contracts/StockFlow.Contracts.csproj src/StockFlow.Contracts/
COPY src/StockFlow.ServiceDefaults/StockFlow.ServiceDefaults.csproj src/StockFlow.ServiceDefaults/
COPY src/NotifyHub/NotifyHub.csproj src/NotifyHub/
RUN dotnet restore src/NotifyHub/NotifyHub.csproj
COPY src/StockFlow.Contracts/ src/StockFlow.Contracts/
COPY src/StockFlow.ServiceDefaults/ src/StockFlow.ServiceDefaults/
COPY src/NotifyHub/ src/NotifyHub/
RUN dotnet publish src/NotifyHub/NotifyHub.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "NotifyHub.dll"]
