FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble AS build
WORKDIR /src

# Копіюємо файл проєкту і відновлюємо залежності
COPY ["SpotGet.csproj", "./"]
RUN dotnet restore "SpotGet.csproj"

# Копіюємо весь інший код і компілюємо
COPY . .
RUN dotnet publish "SpotGet.csproj" -c Release -o /app/publish

# Створюємо фінальний образ
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-noble
WORKDIR /app

ARG TARGETARCH
ARG DENO_VERSION=v2.9.10
ARG DENO_SHA256=
ARG YTDLP_VERSION=2026.12.22.232701
ARG YTDLP_SHA256=

# Встановлюємо FFmpeg, Python3, curl, ca-certificates, unzip
RUN apt-get update && \
    apt-get install -y --no-install-recommends ffmpeg python3 curl ca-certificates unzip && \
    rm -rf /var/lib/apt/lists/*

# Встановлюємо deno та yt-dlp з перевіркою SHA-256 (якщо передані pinned ARG — звіряємо з ними; інакше з офіційним checksum-файлом релізу)
RUN set -eux; \
    arch="${TARGETARCH:-amd64}"; \
    case "$arch" in \
      amd64) deno_target="x86_64-unknown-linux-gnu" ;; \
      arm64) deno_target="aarch64-unknown-linux-gnu" ;; \
      *) echo "Unsupported architecture: $arch" >&2; exit 1 ;; \
    esac; \
    deno_ver="$DENO_VERSION"; \
    if [ -z "$deno_ver" ]; then \
      deno_ver="$(curl -fsSL https://dl.deno.land/release-latest.txt)"; \
    fi; \
    deno_zip="deno-${deno_target}.zip"; \
    deno_url="https://github.com/denoland/deno/releases/download/${deno_ver}/${deno_zip}"; \
    curl -fsSL "$deno_url" -o "/tmp/${deno_zip}"; \
    if [ -n "$DENO_SHA256" ]; then \
      echo "${DENO_SHA256}  /tmp/${deno_zip}" | sha256sum -c -; \
    else \
      curl -fsSL "${deno_url}.sha256sum" -o "/tmp/${deno_zip}.sha256sum"; \
      deno_hash="$(awk '{print $1}' "/tmp/${deno_zip}.sha256sum" | head -n1)"; \
      test -n "$deno_hash"; \
      echo "${deno_hash}  /tmp/${deno_zip}" | sha256sum -c -; \
      rm -f "/tmp/${deno_zip}.sha256sum"; \
    fi; \
    unzip -q "/tmp/${deno_zip}" deno -d /usr/local/bin; \
    chmod 0755 /usr/local/bin/deno; \
    rm -f "/tmp/${deno_zip}"; \
    ytdlp_ver="$YTDLP_VERSION"; \
    if [ -z "$ytdlp_ver" ]; then \
      ytdlp_url="https://github.com/yt-dlp/yt-dlp-nightly-builds/releases/latest/download"; \
    else \
      ytdlp_url="https://github.com/yt-dlp/yt-dlp-nightly-builds/releases/download/${ytdlp_ver}"; \
    fi; \
    curl -fsSL "${ytdlp_url}/yt-dlp" -o /tmp/yt-dlp; \
    if [ -n "$YTDLP_SHA256" ]; then \
      echo "${YTDLP_SHA256}  /tmp/yt-dlp" | sha256sum -c -; \
    else \
      curl -fsSL "${ytdlp_url}/SHA2-256SUMS" -o /tmp/SHA2-256SUMS; \
      ytdlp_hash="$(awk '$2 == "yt-dlp" || $2 == "*yt-dlp" {print $1}' /tmp/SHA2-256SUMS | head -n1)"; \
      test -n "$ytdlp_hash"; \
      echo "${ytdlp_hash}  /tmp/yt-dlp" | sha256sum -c -; \
      rm -f /tmp/SHA2-256SUMS; \
    fi; \
    install -m 0755 /tmp/yt-dlp /usr/local/bin/yt-dlp; \
    rm -f /tmp/yt-dlp

# Копіюємо зібраний проєкт (лише для читання користувачу застосунку)
COPY --from=build --chown=root:10001 /app/publish .

# Створюємо системного користувача та каталоги з правами запису лише там, де потрібно
RUN groupadd --system --gid 10001 spotget && \
    useradd --system --uid 10001 --gid spotget --home-dir /tmp --no-create-home --shell /usr/sbin/nologin spotget && \
    mkdir -p /app/data /tmp/deno-cache /tmp/cache && \
    chmod -R a-w,a+rX /app && \
    chown -R 10001:10001 /app/data /tmp/deno-cache /tmp/cache && \
    chmod 750 /app/data /tmp/deno-cache /tmp/cache

USER 10001:10001

EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENV HOME=/tmp
ENV PYTHONUTF8=1
ENV LANG=C.UTF-8
ENV LC_ALL=C.UTF-8
ENV DENO_DIR=/tmp/deno-cache
ENV XDG_CACHE_HOME=/tmp/cache

# Health Check перевіряє стан сервісу кожні 30 секунд
HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
  CMD curl -f http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "SpotGet.dll"]
