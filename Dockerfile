# Ein Image: Vue-Frontend wird gebaut und von der API (wwwroot) ausgeliefert. Build-Kontext ist das Repo-Root.

# ---- Frontend ----
FROM node:22-alpine AS web
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
# Basispfad, z. B. /verein/ für https://quescall.csbg.de/verein – zur Laufzeit App__BasisPfad gleich setzen.
ARG VEREIN_BASIS=/
ENV VEREIN_BASIS=${VEREIN_BASIS}
# vite.config.ts schreibt nach ../backend/Verein.Api/wwwroot
RUN npx vite build

# ---- Backend ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props VERSION ./
COPY backend/ backend/
COPY --from=web /src/backend/Verein.Api/wwwroot backend/Verein.Api/wwwroot
RUN dotnet publish backend/Verein.Api/Verein.Api.csproj -c Release -o /app

# ---- Laufzeit ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --chown=1000:1000 --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
ENV DataProtection__KeysPath=/keys
# Neu erzeugbare Daten (Seekarte aus OpenStreetMap): Volume verein_data. Das Verzeichnis gehört schon im Image dem App-Benutzer,
# damit ein neues benanntes Volume diese Rechte übernimmt.
ENV App__DatenVerzeichnis=/data
RUN mkdir -p /keys /data && chown 1000:1000 /keys /data
EXPOSE 8080
USER 1000:1000
ENTRYPOINT ["dotnet", "Verein.Api.dll"]
