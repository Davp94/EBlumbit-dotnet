FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["EBlumbit.csproj", "."]
RUN dotnet restore "EBlumbit.csproj"

COPY . .
RUN dotnet publish "EBlumbit.csproj" -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Hosting platforms such as Render inject PORT; fall back to 5071 locally.
ENV PORT=5071
ENV Storage__FileDirectory=/app/files
EXPOSE 5071

# libgssapi is probed by Npgsql during connection negotiation; without it the
# runtime logs a harmless "libgssapi_krb5.so.2: cannot open shared object" error.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /app/files /app/logs

COPY --from=build /app/publish .

ENTRYPOINT ["/bin/sh", "-c", "export ASPNETCORE_URLS=http://+:${PORT:-5071}; exec dotnet EBlumbit.dll"]
