# API Medição Sollo (D31): Railway hoje; a VM Linux da TI depois (o docker-compose fica para essa etapa).
# Debian 12, usuário não-root, porta 8080, ICU (globalização completa, pt-BR) e fuso de São Paulo.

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

# ---- Runtime oficial do ASP.NET Core 10 (só para copiar os binários) ----
# A Microsoft não publica imagem Debian do .NET 10 (a padrão é Ubuntu). Copiamos o runtime oficial para um Debian.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS aspnet

# ---- Runtime: Debian 12 (bookworm) slim ----
FROM debian:bookworm-slim AS runtime

# Dependências do .NET no Debian 12, mais tzdata (fuso de São Paulo) e libicu72 (globalização completa, pt-BR).
# libgssapi-krb5-2: o Npgsql procura ao conectar; sem ela, o log mostra "Cannot load library libgssapi_krb5.so.2".
# setpriv (util-linux, essencial no Debian): o entrypoint ajusta o dono do volume e baixa para o usuário "app".
RUN apt-get update \
    && apt-get install -y --no-install-recommends \
        ca-certificates libc6 libgcc-s1 libgssapi-krb5-2 libicu72 libssl3 libstdc++6 tzdata zlib1g \
    && rm -rf /var/lib/apt/lists/* \
    && groupadd --gid 1654 app \
    && useradd --uid 1654 --gid app --no-create-home --shell /usr/sbin/nologin app

COPY --from=aspnet /usr/share/dotnet /usr/share/dotnet
RUN ln -s /usr/share/dotnet/dotnet /usr/bin/dotnet

ENV TZ=America/Sao_Paulo \
    DOTNET_RUNNING_IN_CONTAINER=true \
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
