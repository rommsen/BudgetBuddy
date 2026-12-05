# Multi-stage Dockerfile for BudgetBuddy
# Stage 1: Build frontend
# Fable übersetzt den Client über vite-plugin-fable. Das Paket bringt den Compiler vorgebaut mit,
# braucht aber ein .NET-10-SDK im PATH, weil MSBuild die fsproj liest. Deshalb dasselbe SDK-Image
# wie die Backend-Stufe, Node kommt per apk dazu (infrastructure-v8f6m).
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine@sha256:0294f285d062afacc8b5f6d7febb0cd4ee879320e5585fa15f2f4ebf1feb9ba7 AS frontend-build

WORKDIR /app

RUN apk add --no-cache nodejs npm

COPY package.json package-lock.json ./

# Ohne Installationsskripte: der Client-Bau braucht keins. Ein Skript, das beim Installieren
# kompiliert, hat den Deploy vom 2026-12-05 gestoppt (FS0243 im postinstall von vite-plugin-fable 0.2.1).
RUN npm ci --ignore-scripts

# Bricht ab, wenn Node aus apk die Angabe `engines.node` von Vite nicht erfüllt
# (Vite 8: ^20.19.0 || >=22.12.0).
COPY scripts/check-node-engine.mjs ./scripts/
RUN node scripts/check-node-engine.mjs

COPY src/Client ./src/Client
COPY src/Shared ./src/Shared
COPY vite.config.js ./
# Von vite.config.js eingebunden: Ausnahme für Liste und Option in Fable.SimpleJson (infrastructure-v8f6m).
COPY scripts/simplejson-list-fix.mjs ./scripts/

RUN npm run build

# Stage 2: Build backend
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine@sha256:0294f285d062afacc8b5f6d7febb0cd4ee879320e5585fa15f2f4ebf1feb9ba7 AS backend-build

WORKDIR /app

# Copy project files
COPY src/Shared/Shared.fsproj ./src/Shared/
COPY src/Server/Server.fsproj ./src/Server/

# Restore dependencies
RUN dotnet restore src/Server/Server.fsproj

# Copy source code
COPY src/Shared ./src/Shared
COPY src/Server ./src/Server

# Build backend
RUN dotnet publish src/Server/Server.fsproj -c Release -o /app/publish

# Stage 3: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine@sha256:21c3f9798416cba4c0576a947c286231cb71ea2884896cb968253f5c9668f930 AS runtime

WORKDIR /app

# curl für die Healthchecks, tzdata für Europe/Berlin (Bob-Tagesgrenze, ADR 0068):
# das aspnet-alpine-Image bringt keine Zeitzonendatenbank mit
RUN apk add --no-cache curl tzdata

# Copy backend from build stage
COPY --from=backend-build /app/publish .

# Copy frontend from build stage
COPY --from=frontend-build /app/dist/public ./dist/public

# Create data directory for persistence
RUN mkdir -p /app/data

# Expose port
EXPOSE 5081

# Health check
HEALTHCHECK --interval=30s --timeout=3s --start-period=5s --retries=3 \
  CMD curl -f http://localhost:5081/ || exit 1

# Run the application
ENTRYPOINT ["dotnet", "Server.dll"]
