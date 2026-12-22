# 构建上下文 = 仓库根目录
# 因为 FamilyGuard.Api.csproj 通过 Content Include 引用 ../../../../contracts/openapi.yaml，
# 该文件必须存在于构建上下文中，否则 publish 阶段会因找不到文件而失败。
#
# 国内网络注意：NuGet 官方源在国内很慢，这里默认走华为云镜像，官方源作为兜底；
# 并用 cache mount 缓存 ~/.nuget/packages，重复构建不必重新下载。

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo

ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1

# 分层复制：先只拷 csproj 做还原，再拷源码做编译（改代码不会失效 NuGet 缓存层）
COPY src/backend/Directory.Build.props ./src/backend/
COPY src/backend/src/FamilyGuard.Domain/FamilyGuard.Domain.csproj                src/backend/src/FamilyGuard.Domain/
COPY src/backend/src/FamilyGuard.Security/FamilyGuard.Security.csproj            src/backend/src/FamilyGuard.Security/
COPY src/backend/src/FamilyGuard.Application/FamilyGuard.Application.csproj      src/backend/src/FamilyGuard.Application/
COPY src/backend/src/FamilyGuard.Infrastructure/FamilyGuard.Infrastructure.csproj src/backend/src/FamilyGuard.Infrastructure/
COPY src/backend/src/FamilyGuard.Api/FamilyGuard.Api.csproj                      src/backend/src/FamilyGuard.Api/

# 注意：Api 依赖 Domain/Security/Application/Infrastructure，缺一个还原就会失败
#
# 缓存挂载只放在 http-cache（下载的 .nupkg）上，**不要**挂载 /root/.nuget/packages：
# 包解压后的实际内容必须留在镜像层里，否则下一步 publish（未挂载 cache）会报
# NETSDK1064 "Package ... was not found"。http-cache 挂载则让改 csproj 触发重新
# 还原时不必重新下载，只做解包。
ARG NUGET_HTTP_CACHE_PATH=/root/.nuget/http-cache
ARG NUGET_SOURCES="https://mirrors.huaweicloud.com/repository/nuget/v3/index.json https://api.nuget.org/v3/index.json"
ENV NUGET_HTTP_CACHE_PATH=${NUGET_HTTP_CACHE_PATH}
RUN --mount=type=cache,target=/root/.nuget/http-cache \
    dotnet restore src/backend/src/FamilyGuard.Api/FamilyGuard.Api.csproj \
      $(for s in $NUGET_SOURCES; do echo --source "$s"; done)

COPY src/backend/src/ src/backend/src/
COPY contracts/ contracts/
RUN dotnet publish src/backend/src/FamilyGuard.Api/FamilyGuard.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
COPY --from=build /app/publish .
# 非 root 运行。
# uid/gid 固定为 10001：deploy/secrets 下的 CA 私钥在宿主机上是 root:10001 + 0640，
# bind mount 会保留宿主属组，容器内 appuser（gid 10001）才能读到私钥去签发设备证书。
RUN groupadd -g 10001 appgroup \
    && useradd -u 10001 -g 10001 -m appuser \
    && chown -R appuser:appgroup /app
USER appuser
ENTRYPOINT ["dotnet", "FamilyGuard.Api.dll"]
