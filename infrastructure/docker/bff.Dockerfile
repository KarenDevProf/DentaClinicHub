# BFF image with the built Business app in wwwroot (the BFF serves it on the same origin as /bff and /api).
#   docker build -f infrastructure/docker/bff.Dockerfile .

FROM node:22-bookworm-slim AS frontend
WORKDIR /frontend
ENV TURBO_TELEMETRY_DISABLED=1
RUN corepack enable
# Dependency layer first, so it is cached until a lockfile or package.json changes.
COPY frontend/package.json frontend/pnpm-lock.yaml frontend/pnpm-workspace.yaml frontend/.npmrc ./
COPY frontend/apps/business/package.json apps/business/
COPY frontend/packages/api-client/package.json packages/api-client/
RUN pnpm install --frozen-lockfile
COPY frontend/ ./
RUN pnpm --filter @dch/business build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json ./
COPY backend/Directory.Build.props backend/Directory.Packages.props backend/DentaClinicHub.sln backend/
COPY backend/src/ backend/src/
RUN dotnet publish backend/src/DentaClinicHub.Bff/DentaClinicHub.Bff.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1
WORKDIR /app
COPY --from=build /app/publish .
COPY --from=frontend /frontend/apps/business/dist ./wwwroot
# Writable folder for Data Protection keys (mounted as a volume in docker-compose).
RUN mkdir -p /home/app/keys && chown "$APP_UID" /home/app/keys
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "DentaClinicHub.Bff.dll"]
