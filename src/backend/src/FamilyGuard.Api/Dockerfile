# 构建上下文 = 仓库根目录
# 因为 FamilyGuard.Api.csproj 通过 Content Include 引用 ../../../../contracts/openapi.yaml，
# 该文件必须存在于构建上下文中，否则 publish 阶段会因找不到文件而失败。

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo

# 分层复制：先只拷 csproj 做还原，再拷源码做编译（改代码不会失效 NuGet 缓存层）
COPY src/backend/Directory.Build.props ./src/backend/
COPY src/backend/src/FamilyGuard.Domain/FamilyGuard.Domain.csproj                src/backend/src/FamilyGuard.Domain/
COPY src/backend/src/FamilyGuard.Security/FamilyGuard.Security.csproj            src/backend/src/FamilyGuard.Security/
COPY src/backend/src/FamilyGuard.Application/FamilyGuard.Application.csproj      src/backend/src/FamilyGuard.Application/
COPY src/backend/src/FamilyGuard.Infrastructure/FamilyGuard.Infrastructure.csproj src/backend/src/FamilyGuard.Infrastructure/
COPY src/backend/src/FamilyGuard.Api/FamilyGuard.Api.csproj                      src/backend/src/FamilyGuard.Api/

# 注意：Api 依赖 Domain/Security/Application/Infrastructure，缺一个还原就会失败
RUN dotnet restore src/backend/src/FamilyGuard.Api/FamilyGuard.Api.csproj

COPY src/backend/src/ src/backend/src/
COPY contracts/ contracts/
RUN dotnet publish src/backend/src/FamilyGuard.Api/FamilyGuard.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
COPY --from=build /app/publish .
# 非 root 运行
RUN useradd -u 10001 -m appuser && chown -R appuser:appuser /app
USER appuser
ENTRYPOINT ["dotnet", "FamilyGuard.Api.dll"]
