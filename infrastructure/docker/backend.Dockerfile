# Builds a backend host without the web app (the API; the BFF with the Business app uses bff.Dockerfile). Usage:
#   docker build -f infrastructure/docker/backend.Dockerfile --build-arg PROJECT=DentaClinicHub.Api .
ARG PROJECT=DentaClinicHub.Api

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG PROJECT
WORKDIR /src
COPY global.json ./
COPY backend/Directory.Build.props backend/Directory.Packages.props backend/DentaClinicHub.sln backend/
COPY backend/src/ backend/src/
RUN dotnet publish backend/src/${PROJECT}/${PROJECT}.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
ARG PROJECT
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    APP_DLL=${PROJECT}.dll
WORKDIR /app
COPY --from=build /app/publish .
# Writable folder for BFF Data Protection keys (mounted as a volume in docker-compose).
RUN mkdir -p /home/app/keys && chown "$APP_UID" /home/app/keys
USER $APP_UID
EXPOSE 8080
# Extra arguments are passed to the app, e.g. `docker compose run --rm api migrate`.
ENTRYPOINT ["sh", "-c", "exec dotnet \"$APP_DLL\" \"$@\"", "--"]
