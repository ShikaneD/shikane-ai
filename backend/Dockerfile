FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ShikaneAI.Api/ShikaneAI.Api.csproj ShikaneAI.Api/
RUN dotnet restore ShikaneAI.Api/ShikaneAI.Api.csproj
COPY ShikaneAI.Api/ ShikaneAI.Api/
RUN dotnet publish ShikaneAI.Api/ShikaneAI.Api.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
RUN apt-get update \
    && apt-get install -y --no-install-recommends ffmpeg espeak-ng fonts-dejavu-core \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "ShikaneAI.Api.dll"]
