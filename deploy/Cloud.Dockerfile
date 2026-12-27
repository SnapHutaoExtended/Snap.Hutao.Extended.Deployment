FROM mcr.microsoft.com/dotnet/aspnet:11.0.1
WORKDIR /app
COPY publish/ ./
EXPOSE 8080
ENTRYPOINT ["dotnet", "Snap.Hutao.Extended.Server.dll"]
