# Production image for the SSO host (ASP.NET Core BFF + IdentityServer + Blazor WASM client).
# Built by `wrangler deploy` for Cloudflare Containers, which run linux/amd64.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1
WORKDIR /src

# Restore first so the package layer is cached until a project file changes.
COPY FundAdmin.slnx ./
COPY Client/Client.csproj Client/
COPY Server/Server.csproj Server/
COPY Shared/Shared.csproj Shared/
COPY SSO.Application/SSO.Application.csproj SSO.Application/
COPY SSO.Domain/SSO.Domain.csproj SSO.Domain/
COPY SSO.Infrastructure/SSO.Infrastructure.csproj SSO.Infrastructure/
RUN dotnet restore Server/Server.csproj

COPY . .
RUN dotnet publish Server/Server.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Npgsql probes for GSSAPI on connect; without the library it logs a misleading error.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .

# TLS ends at Cloudflare; the Worker forwards plain HTTP and sets X-Forwarded-*.
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    ForwardedHeaders__Enabled=true
EXPOSE 8080

USER $APP_UID
ENTRYPOINT ["dotnet", "Server.dll"]
