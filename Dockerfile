# API Medição Sollo (D31): Railway hoje; a VM Linux da TI depois (o docker-compose fica para essa etapa).
# Debian, usuário não-root, porta 8080, ICU (globalização completa, pt-BR) e fuso de São Paulo.

# ---- Build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Só o necessário para restaurar primeiro (camada reaproveitada enquanto os .csproj não mudam).
COPY global.json Directory.Build.props ./
COPY src/MedicaoSollo.Domain/MedicaoSollo.Domain.csproj src/MedicaoSollo.Domain/
COPY src/MedicaoSollo.Infrastructure/MedicaoSollo.Infrastructure.csproj src/MedicaoSollo.Infrastructure/
COPY src/MedicaoSollo.Api/MedicaoSollo.Api.csproj src/MedicaoSollo.Api/
RUN dotnet restore src/MedicaoSollo.Api/MedicaoSollo.Api.csproj

COPY src/ src/
RUN dotnet publish src/MedicaoSollo.Api/MedicaoSollo.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# ---- Runtime: Debian 13 (trixie) slim ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0-trixie-slim AS runtime

# tzdata: fuso de São Paulo. ICU: a imagem Debian do .NET já traz a libicu; garantimos que não está em modo invariante.
# setpriv (util-linux, já na imagem): o entrypoint ajusta o dono do volume e baixa para o usuário "app" (não-root).
RUN apt-get update \
    && apt-get install -y --no-install-recommends tzdata \
    && rm -rf /var/lib/apt/lists/*

ENV TZ=America/Sao_Paulo \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false \
    ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Producao \
    Armazenamento__Pasta=/data/arquivos

WORKDIR /app
COPY --from=build /app ./
COPY docker/entrypoint.sh /usr/local/bin/entrypoint.sh
# sed: tira um eventual CRLF do Windows (o .gitattributes já pede LF; isto é só para garantir).
RUN sed -i 's/\r$//' /usr/local/bin/entrypoint.sh \
    && chmod 755 /usr/local/bin/entrypoint.sh \
    && mkdir -p /data/arquivos \
    && chown -R app:app /data

EXPOSE 8080

# O contêiner começa como root só para o entrypoint acertar o dono do volume (a Railway monta volumes como root);
# a API roda como "app" (UID 1654). Sem volume montado, nada muda: /data/arquivos já é do app.
ENTRYPOINT ["/usr/local/bin/entrypoint.sh"]
