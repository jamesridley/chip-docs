# Build from the repository root:  docker build -f src/ChipDocs.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY global.json ./
COPY src/ChipDocs.Core/ChipDocs.Core.csproj src/ChipDocs.Core/
COPY src/ChipDocs.Contracts/ChipDocs.Contracts.csproj src/ChipDocs.Contracts/
COPY src/ChipDocs.Data/ChipDocs.Data.csproj src/ChipDocs.Data/
COPY src/ChipDocs.Api/ChipDocs.Api.csproj src/ChipDocs.Api/
RUN dotnet restore src/ChipDocs.Api/ChipDocs.Api.csproj
COPY src/ChipDocs.Core/ src/ChipDocs.Core/
COPY src/ChipDocs.Contracts/ src/ChipDocs.Contracts/
COPY src/ChipDocs.Data/ src/ChipDocs.Data/
COPY src/ChipDocs.Api/ src/ChipDocs.Api/
RUN dotnet publish src/ChipDocs.Api/ChipDocs.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
# Pre-create the file store so the named volume is writable by the non-root app user.
RUN mkdir -p /data/files && chown "$APP_UID" /data/files
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "ChipDocs.Api.dll"]
