FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["MDMS_PRoject_Backend.csproj", "./"]
COPY ["MDMS.Worker/MDMS.Worker.csproj", "MDMS.Worker/"]
RUN dotnet restore "./MDMS.Worker/MDMS.Worker.csproj"

COPY . .
RUN dotnet publish "./MDMS.Worker/MDMS.Worker.csproj" \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "MDMS.Worker.dll"]
