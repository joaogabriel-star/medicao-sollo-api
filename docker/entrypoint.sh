#!/bin/sh
# Entrypoint da API (D31). Se começou como root (Railway monta o volume como root), entrega a pasta dos arquivos ao
# usuário "app" e roda a API como ele. Se já começou como "app", só roda a API.
set -eu

pasta="${Armazenamento__Pasta:-/data/arquivos}"

# A Railway avisa em PORT a porta que ela usa (healthcheck e domínio). Sem PORT (VM da TI, docker run), fica a 8080.
export ASPNETCORE_HTTP_PORTS="${PORT:-8080}"

if [ "$(id -u)" = "0" ]; then
    mkdir -p "$pasta"
    chown -R app:app "$pasta"
    exec setpriv --reuid=app --regid=app --init-groups dotnet /app/MedicaoSollo.Api.dll "$@"
fi

exec dotnet /app/MedicaoSollo.Api.dll "$@"
