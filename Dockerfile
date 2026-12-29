# ---------- App Flutter (bản web, phục vụ tại /app) ----------
FROM debian:bookworm-slim AS flutter
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates curl git jq unzip xz-utils && rm -rf /var/lib/apt/lists/*
# Bản stable mới nhất, hoặc chỉ định: docker compose build --build-arg FLUTTER_VERSION=3.xx.y
ARG FLUTTER_VERSION=
RUN set -e; \
    curl -fsSL https://storage.googleapis.com/flutter_infra_release/releases/releases_linux.json -o /tmp/r.json; \
    path=$(jq -r --arg v "$FLUTTER_VERSION" 'if $v == "" then (.current_release.stable as $h | [.releases[] | select(.hash == $h and .channel == "stable")][0].archive) else ([.releases[] | select(.version == $v and .channel == "stable")][0].archive) end' /tmp/r.json); \
    echo "Flutter: $path"; \
    curl -fsSL "https://storage.googleapis.com/flutter_infra_release/releases/$path" | tar -xJ -C /opt; \
    git config --global --add safe.directory /opt/flutter
ENV PATH="/opt/flutter/bin:${PATH}" CI=true
RUN flutter --disable-analytics >/dev/null 2>&1 || true; flutter config --no-cli-animations >/dev/null 2>&1 || true; flutter precache --web && flutter --version

FROM flutter AS app
WORKDIR /work
RUN flutter create --platforms web --project-name transport_app --org vn.vanchuyen . >/dev/null && rm -rf test lib
COPY mobile/transport_app/pubspec.yaml mobile/transport_app/analysis_options.yaml ./
COPY mobile/transport_app/assets assets/
RUN flutter pub get
COPY mobile/transport_app/lib lib/
RUN sed -i 's/<title>[^<]*<\/title>/<title>Vận chuyển<\/title>/; s/content="A new Flutter project."/content="App vận chuyển cho tài xế, khách hàng, quản lý"/; s/"transport_app"/"Vận chuyển"/g' web/index.html web/manifest.json \
    && flutter analyze --no-fatal-infos --no-fatal-warnings \
    && flutter build web --release --base-href /app/ --no-web-resources-cdn

# ---------- Build web + API ----------
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ src/
RUN dotnet restore src/TransportManager.Web/TransportManager.Web.csproj
RUN dotnet publish src/TransportManager.Web/TransportManager.Web.csproj -c Release -o /app/publish --no-restore

# ---------- Runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    TZ=Asia/Ho_Chi_Minh \
    Storage__RootPath=/app/data/files
COPY --from=build /app/publish .
COPY --from=app /work/build/web ./wwwroot/app
RUN mkdir -p /app/data/files && chown -R $APP_UID /app/data
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "TransportManager.Web.dll"]
