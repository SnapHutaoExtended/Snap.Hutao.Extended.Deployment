FROM mcr.microsoft.com/dotnet/aspnet:10.0.16
WORKDIR /app
COPY publish/ ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Snap.Hutao.Extended.API.dll"]
