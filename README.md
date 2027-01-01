# Support Assistant

İşletme belgelerinden kaynak göstererek cevap veren, web sitelerine tek satır kodla eklenebilen RAG tabanlı müşteri destek botu.

> Geliştirme aşamasında. Hesap açma, belge yükleme ve belgelerin arka planda parçalanması hazır (şimdilik yalnızca API). Arama, sohbet ve arayüz henüz yok. Hedeflenen kapsam: [docs/SPEC.md](docs/SPEC.md)

**Teknolojiler:** ASP.NET Core (.NET 10), EF Core, PostgreSQL + pgvector, Docker, xUnit, GitHub Actions

## Çalıştırma

Docker yeterlidir:

```
docker compose up --build
```

Ardından http://localhost:8080/health adresi `Healthy` döner. Veritabanına ulaşılamazsa aynı adres 503 döner.

Yerel geliştirme için varsayılan değerler yeterlidir. Değiştirmek için `.env.example` dosyasını `.env` adıyla kopyalayın.

## Geliştirme

.NET 10 SDK ve çalışan bir Docker gerekir.

```
docker compose up -d db
dotnet run --project src/SupportAssistant
```

Uygulama http://localhost:5080 adresinde açılır.

```
dotnet test
```

Testler geçici bir PostgreSQL konteyneri başlatır, ayrıca kurulum istemez.

Yeni migration eklemek için:

```
dotnet tool restore
dotnet ef migrations add MigrationAdi --project src/SupportAssistant -o Data/Migrations
```

## Klasörler

| Klasör | İçerik |
|---|---|
| `src/SupportAssistant` | Web uygulaması |
| `tests/SupportAssistant.Tests` | Testler |
| `demo-veri/mavi-raf` | Örnek belgeler |
| `degerlendirme` | Değerlendirme soruları |

Demo verisindeki "Mavi Raf" mağazası hayalidir.
