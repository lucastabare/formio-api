FROM mcr.microsoft.com/dotnet/sdk:10.0.402 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props NuGet.config ./
COPY src/Formio.Domain/Formio.Domain.csproj src/Formio.Domain/
COPY src/Formio.Application/Formio.Application.csproj src/Formio.Application/
COPY src/Formio.Infrastructure/Formio.Infrastructure.csproj src/Formio.Infrastructure/
COPY src/Formio.Api/Formio.Api.csproj src/Formio.Api/
COPY src/Formio.Db/Formio.Db.csproj src/Formio.Db/

RUN dotnet restore src/Formio.Api/Formio.Api.csproj \
    && dotnet restore src/Formio.Db/Formio.Db.csproj

COPY src/ src/
RUN dotnet publish src/Formio.Api/Formio.Api.csproj -c Release -o /app/publish --no-restore \
    && dotnet publish src/Formio.Db/Formio.Db.csproj -c Release -o /app/db --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0.13 AS final
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends tzdata curl \
    && rm -rf /var/lib/apt/lists/* \
    && groupadd --system --gid 1001 formio \
    && useradd --system --uid 1001 --gid formio formio \
    && mkdir -p /app/keys \
    && chown formio:formio /app/keys \
    && chmod 700 /app/keys

ARG FORMIO_COMMIT=desconocido

ENV TZ=America/Argentina/Cordoba \
    ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_RUNNING_IN_CONTAINER=true \
    FORMIO_COMMIT=$FORMIO_COMMIT

COPY --from=build --chown=formio:formio /app/publish .
COPY --from=build --chown=formio:formio /app/db ./db

USER formio
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 CMD curl --fail --silent http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "Formio.Api.dll"]
