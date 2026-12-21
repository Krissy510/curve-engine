# One image: the built React page and the C# API, served by the same ASP.NET Core app.

# 1. Build the page (web/dist).
FROM node:22-slim AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

# 2. Publish the API.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /repo
COPY src/ src/
RUN dotnet publish src/CurveEngine.Api -c Release -o /app

# 3. Run. The aspnet image defines a non-root user (APP_UID, 1654).
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /app ./
COPY --from=web /web/dist ./wwwroot
# Cloud Run sets PORT itself. The default makes a plain `docker run -p 8080:8080` work.
ENV PORT=8080
USER $APP_UID
ENTRYPOINT ["dotnet", "CurveEngine.Api.dll"]
