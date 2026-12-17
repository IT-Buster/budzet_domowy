# Importer wyciągów – budowany z katalogu głównego repozytorium (potrzebuje BudzetDomowy.Core).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY BudzetDomowy.Core/BudzetDomowy.Core.csproj BudzetDomowy.Core/
COPY BudzetDomowy.Importer/BudzetDomowy.Importer.csproj BudzetDomowy.Importer/
RUN dotnet restore BudzetDomowy.Importer/BudzetDomowy.Importer.csproj
COPY BudzetDomowy.Core/ BudzetDomowy.Core/
COPY BudzetDomowy.Importer/ BudzetDomowy.Importer/
RUN dotnet publish BudzetDomowy.Importer/BudzetDomowy.Importer.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0
ENV TZ=Europe/Warsaw
WORKDIR /app
COPY --from=build /app .
# pdftotext (poppler) – odczyt wyciągów PDF z VeloBanku
RUN apt-get update && apt-get install -y --no-install-recommends poppler-utils \
    && rm -rf /var/lib/apt/lists/*
RUN mkdir /data && chown app /data
# zwykły użytkownik zamiast roota; /data to wolumen z bazą importera
USER app
ENTRYPOINT ["dotnet", "BudzetDomowy.Importer.dll"]
