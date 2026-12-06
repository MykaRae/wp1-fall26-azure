FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

COPY ["src/EegTelemetryHub.Api/EegTelemetryHub.Api.csproj", "src/EegTelemetryHub.Api/"]
COPY ["src/EegTelemetryHub.Core/EegTelemetryHub.Core.csproj", "src/EegTelemetryHub.Core/"]
RUN dotnet restore "src/EegTelemetryHub.Api/EegTelemetryHub.Api.csproj"

COPY . .
WORKDIR /source/src/EegTelemetryHub.Api
RUN dotnet publish EegTelemetryHub.Api.csproj --configuration Release --output /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "EegTelemetryHub.Api.dll"]
