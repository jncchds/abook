# syntax=docker/dockerfile:1
# The build stages run on the build machine's own platform ($BUILDPLATFORM), never under emulation: the UI output is
# plain JS, and .NET cross-publishes for the target architecture. Only the runtime stage is per-platform.

# ── Stage 1: Build React UI ───────────────────────────────────────────────────
FROM --platform=$BUILDPLATFORM node:24-alpine AS ui-build
WORKDIR /ui
COPY src/abook-ui/package*.json ./
RUN --mount=type=cache,target=/root/.npm,sharing=locked npm ci
COPY src/abook-ui/ ./
COPY VERSION /VERSION
# Type-check first: `vite build` alone does not.
RUN npx tsc --noEmit -p tsconfig.app.json
# Build to ./dist (override the dev outDir pointing to ASP.NET wwwroot)
RUN npx vite build --outDir ./dist --emptyOutDir

# ── Stage 2: Build .NET API ───────────────────────────────────────────────────
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS api-build
ARG TARGETARCH
WORKDIR /src

# Project files first (layer caching), then only the projects the API is made of — a UI or test change
# does not invalidate the publish layer.
COPY ABook.slnx nuget.config ./
COPY src/ABook.Core/ABook.Core.csproj src/ABook.Core/
COPY src/ABook.Infrastructure/ABook.Infrastructure.csproj src/ABook.Infrastructure/
COPY src/ABook.Agents/ABook.Agents.csproj src/ABook.Agents/
COPY src/ABook.Api/ABook.Api.csproj src/ABook.Api/
# The packages stay in this layer, not in a cache mount: CI restores layers from the GitHub Actions cache but
# starts every cache mount empty, so a cached restore layer would leave `publish --no-restore` without packages
# (NETSDK1064).
# Allm comes from GitHub Packages, which needs a token with read:packages. It is mounted as a build secret for this
# command only and is never stored in a layer: docker build --secret id=github_token,env=GITHUB_TOKEN .
RUN --mount=type=secret,id=github_token,required=true \
    NuGetPackageSourceCredentials_allm="Username=token;Password=$(cat /run/secrets/github_token)" \
    dotnet restore src/ABook.Api/ABook.Api.csproj -a $TARGETARCH

COPY src/ABook.Core/ src/ABook.Core/
COPY src/ABook.Infrastructure/ src/ABook.Infrastructure/
COPY src/ABook.Agents/ src/ABook.Agents/
COPY src/ABook.Api/ src/ABook.Api/
RUN dotnet publish src/ABook.Api/ABook.Api.csproj -c Release -a $TARGETARCH --no-self-contained --no-restore \
        -p:UseAppHost=false -o /app/publish

# ── Stage 3: Runtime ──────────────────────────────────────────────────────────
# Chiseled: no shell or package manager, runs as the non-root `app` user. "-extra" keeps ICU and time zones
# (the app is localized). Npgsql's GSSAPI probing is turned off in Program.cs, so libgssapi is not needed.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS runtime
WORKDIR /app
COPY --from=api-build /app/publish ./

# Copy React build output into wwwroot
COPY --from=ui-build /ui/dist ./wwwroot

USER $APP_UID
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "ABook.Api.dll"]
