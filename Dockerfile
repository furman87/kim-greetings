FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Kim.csproj ./
RUN dotnet restore
COPY . .
RUN dotnet publish --no-restore -c Release -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_TEMP=/data/tmp
EXPOSE 8080
COPY --from=build /publish ./
USER $APP_UID
ENTRYPOINT ["dotnet", "Kim.dll"]
