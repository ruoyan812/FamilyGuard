FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/FamilyGuard.Security/FamilyGuard.Security.csproj src/FamilyGuard.Security/
COPY src/FamilyGuard.Api/FamilyGuard.Api.csproj src/FamilyGuard.Api/
RUN dotnet restore src/FamilyGuard.Api/FamilyGuard.Api.csproj
COPY src/ src/
RUN dotnet publish src/FamilyGuard.Api/FamilyGuard.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_HTTP_PORTS=8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "FamilyGuard.Api.dll"]
