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
COPY ABook.slnx ./
COPY src/ABook.Core/ABook.Core.csproj src/ABook.Core/
COPY src/ABook.Infrastructure/ABook.Infrastructure.csproj src/ABook.Infrastructure/
COPY src/ABook.Agents/ABook.Agents.csproj src/ABook.Agents/
COPY src/ABook.Api/ABook.Api.csproj src/ABook.Api/
# The amd64 and arm64 builds run in parallel and share these caches: `sharing=locked` makes them take turns, or
# NuGet's temp files collide ("Could not find file …/microsoft.extensions.ai.abstractions/…").
RUN --mount=type=cache,target=/root/.nuget/packages,sharing=locked \
    dotnet restore src/ABook.Api/ABook.Api.csproj -a $TARGETARCH

COPY src/ABook.Core/ src/ABook.Core/
COPY src/ABook.Infrastructure/ src/ABook.Infrastructure/
COPY src/ABook.Agents/ src/ABook.Agents/
COPY src/ABook.Api/ src/ABook.Api/
RUN --mount=type=cache,target=/root/.nuget/packages,sharing=locked \
    dotnet publish src/ABook.Api/ABook.Api.csproj -c Release -a $TARGETARCH --no-self-contained --no-restore \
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
