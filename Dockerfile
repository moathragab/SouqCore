# Stage 1: Build Angular 22 production SPA bundle
FROM node:22-alpine AS web-build
WORKDIR /src/souqcore.client
COPY souqcore.client/package*.json ./
RUN npm ci
COPY souqcore.client/ ./
RUN npm run build

# Stage 2: Publish .NET 10 Clean Architecture Backend (skipping SpaClient MSBuild target)
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS server-build
WORKDIR /src
COPY SouqCore.Domain/SouqCore.Domain.csproj ./SouqCore.Domain/
COPY SouqCore.Application/SouqCore.Application.csproj ./SouqCore.Application/
COPY SouqCore.Infrastructure/SouqCore.Infrastructure.csproj ./SouqCore.Infrastructure/
COPY SouqCore.Server/SouqCore.Server.csproj ./SouqCore.Server/
RUN dotnet restore ./SouqCore.Server/SouqCore.Server.csproj -p:SkipSpaClient=true
COPY SouqCore.Domain/ ./SouqCore.Domain/
COPY SouqCore.Application/ ./SouqCore.Application/
COPY SouqCore.Infrastructure/ ./SouqCore.Infrastructure/
COPY SouqCore.Server/ ./SouqCore.Server/
RUN dotnet publish ./SouqCore.Server/SouqCore.Server.csproj \
    -c Release \
    -o /app/publish \
    -p:SkipSpaClient=true \
    -p:UseAppHost=false \
    --no-restore

# Stage 3: Minimal Non-Root ASP.NET Core Runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS final
RUN apk add --no-cache icu-libs tzdata

WORKDIR /app
ENV PORT=8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false

COPY --from=server-build /app/publish ./
COPY --from=web-build /src/souqcore.client/dist/souqcore.client/browser ./wwwroot

RUN mkdir -p /app/wwwroot/uploads/products \
    && chown -R app:app /app/wwwroot/uploads

USER app
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=25s --retries=3 \
    CMD sh -c 'wget -qO- "http://127.0.0.1:${PORT:-8080}/health/live" || exit 1'

ENTRYPOINT ["dotnet", "SouqCore.Server.dll"]
