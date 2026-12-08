#!/bin/sh
# Entrypoint da API (D31). Se começou como root (Railway monta o volume como root), entrega a pasta dos arquivos ao
# usuário "app" e roda a API como ele. Se já começou como "app", só roda a API.
set -eu

pasta="${Armazenamento__Pasta:-/data/arquivos}"

if [ "$(id -u)" = "0" ]; then
    mkdir -p "$pasta"
    chown -R app:app "$pasta"
    exec setpriv --reuid=app --regid=app --init-groups dotnet /app/MedicaoSollo.Api.dll "$@"
fi

exec dotnet /app/MedicaoSollo.Api.dll "$@"
