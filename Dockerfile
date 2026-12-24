# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# No .git in the image — pass the MinVer version from CI / local build.
ARG APP_VERSION=0.0.0

COPY TrainArena.sln global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/TrainArena/TrainArena.csproj src/TrainArena/
RUN dotnet restore src/TrainArena/TrainArena.csproj

COPY src/TrainArena/ src/TrainArena/
RUN dotnet publish src/TrainArena/TrainArena.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    -p:MinVerVersionOverride=${APP_VERSION}

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app

ENV ASPNETCORE_URLS=http://0.0.0.0:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    TRAINARENA_DB=/data/trainarena.db \
    TRAINARENA_KEYS=/data/keys

RUN mkdir -p /data /app/wwwroot/uploads \
    && chown -R app:app /data /app/wwwroot

USER app

COPY --from=build --chown=app:app /app/publish .

EXPOSE 8080

# The image has no curl; bash can open the connection itself.
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --start-interval=1s \
    CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health HTTP/1.0\\r\\nHost: localhost\\r\\n\\r\\n' >&3 && head -n 1 <&3 | grep -q ' 200 '"]

ENTRYPOINT ["dotnet", "TrainArena.dll"]
