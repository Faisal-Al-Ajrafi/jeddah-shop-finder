# Front end built once, served by Caddy (automatic HTTPS) which also forwards /api (build context: repo root)
FROM node:22 AS build
WORKDIR /src
COPY frontend/package.json frontend/package-lock.json ./
RUN npm install --no-audit --no-fund
COPY frontend/ ./
ARG VITE_ARCGIS_API_KEY
ENV VITE_ARCGIS_API_KEY=$VITE_ARCGIS_API_KEY
RUN npx vite build

FROM caddy:2
COPY deploy/Caddyfile /etc/caddy/Caddyfile
COPY --from=build /src/dist /srv
