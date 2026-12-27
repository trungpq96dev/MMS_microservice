# syntax=docker/dockerfile:1
#
# Build context là thư mục này:
#   docker build -f frontend/mms-web/Dockerfile frontend/mms-web

# ---------------------------------------------------------------- build ----
FROM node:22-alpine AS build
WORKDIR /src

# Copy manifest trước để tầng cài gói được cache lại khi chỉ code đổi.
COPY package.json package-lock.json ./
RUN npm ci

COPY . .

RUN npx ng build --configuration production

# ----------------------------------------------------------------- chạy ----
FROM nginx:1.27-alpine AS runtime

COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /src/dist/mms-web/browser /usr/share/nginx/html

EXPOSE 80

HEALTHCHECK --interval=15s --timeout=5s --start-period=10s --retries=5 \
  CMD ["/bin/sh", "-c", "wget --quiet --tries=1 --spider http://localhost/ || exit 1"]
