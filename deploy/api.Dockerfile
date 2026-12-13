# API + data importer (build context: repo root)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY backend/ ./
RUN dotnet publish ShopFinder.Api -c Release -o /out/api \
 && dotnet publish ShopFinder.Import -c Release -o /out/import

FROM mcr.microsoft.com/dotnet/aspnet:10.0
COPY --from=build /out/api /app/api
COPY --from=build /out/import /app/import
COPY data/jeddah /data/jeddah
ENV ASPNETCORE_URLS=http://0.0.0.0:8080
WORKDIR /app/api
ENTRYPOINT ["dotnet", "ShopFinder.Api.dll"]
