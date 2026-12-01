FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/Izotope.Server/Izotope.Server.csproj -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_URLS=http://0.0.0.0:7777 \
    DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false
EXPOSE 7777
ENTRYPOINT ["dotnet", "Izotope.Server.dll"]
