FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS builder
WORKDIR /app
COPY *.csproj ./
RUN dotnet restore
COPY . .
RUN dotnet publish -c Release -o /out --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine
WORKDIR /app
COPY --from=builder /out .
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "CanvasApi.dll"]
