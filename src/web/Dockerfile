# 家长控制台（Web）。构建期注入 API 地址，运行时由 nginx 提供静态文件。
#
# 国内网络注意：显式指定 npm 镜像源 + 放宽重试，避免个别 tarball 下载超时导致整个构建失败；
# 并用 cache mount 缓存 ~/.npm，重复构建时不必重新下载。
FROM node:24-alpine AS build
WORKDIR /app

ARG NPM_REGISTRY=https://registry.npmmirror.com
ENV NPM_CONFIG_REGISTRY=${NPM_REGISTRY} \
    NPM_CONFIG_FETCH_RETRIES=5 \
    NPM_CONFIG_FETCH_RETRY_FACTOR=2 \
    NPM_CONFIG_FETCH_RETRY_MINTIMEOUT=20000 \
    NPM_CONFIG_FETCH_RETRY_MAXTIMEOUT=120000 \
    NPM_CONFIG_FETCH_TIMEOUT=600000

COPY package.json package-lock.json ./
RUN --mount=type=cache,target=/root/.npm \
    npm ci --no-audit --no-fund --prefer-offline

COPY . .
ARG VITE_API_BASE_URL
ARG VITE_AUTHSYNC_URL=https://2fa.roooooyan.work
ENV VITE_API_BASE_URL=${VITE_API_BASE_URL} \
    VITE_AUTHSYNC_URL=${VITE_AUTHSYNC_URL}
RUN npm run build

FROM nginx:1.27-alpine
COPY --from=build /app/dist /usr/share/nginx/html
COPY nginx.conf /etc/nginx/conf.d/default.conf
EXPOSE 80
