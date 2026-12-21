FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY src/common src/common
COPY src/server src/server
RUN dotnet publish src/server/TeamBonk.Server.csproj -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:8.0
WORKDIR /app
COPY --from=build /app .
USER app
EXPOSE 27100/udp
ENTRYPOINT ["dotnet", "TeamBonk.Server.dll"]
