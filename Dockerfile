# 予約管理ツール デモ
#   docker build -t booking-manager .
#   docker run --rm -p 8080:8080 -v booking-data:/app/App_Data booking-manager
#   → http://localhost:8080
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/BookingManager/BookingManager.csproj src/BookingManager/
RUN dotnet restore src/BookingManager/BookingManager.csproj
COPY src/ src/
RUN dotnet publish src/BookingManager/BookingManager.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
# 予約はお店の時間（日本時間）で扱う
ENV TZ=Asia/Tokyo \
    ASPNETCORE_HTTP_PORTS=8080 \
    ConnectionStrings__Default="Data Source=/app/App_Data/booking.db"
COPY --from=build /app .
RUN mkdir -p /app/App_Data && chown -R app:app /app/App_Data
USER app
VOLUME /app/App_Data
EXPOSE 8080
ENTRYPOINT ["dotnet", "BookingManager.dll"]
