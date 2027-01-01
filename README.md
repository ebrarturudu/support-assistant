# Support Assistant

İşletme belgelerinden kaynak göstererek cevap veren, web sitelerine tek satır kodla eklenebilen RAG tabanlı müşteri destek botu.

> Geliştirme aşamasında. Hesap açma, belge yükleme, hibrit arama ve kaynaklı cevap hazır (şimdilik yalnızca API). Widget ve yönetim ekranları henüz yok. Hedeflenen kapsam: [docs/SPEC.md](docs/SPEC.md)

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

## Arama nasıl çalışır?

Her soru iki yöntemle aranır ve sonuçlar Reciprocal Rank Fusion ile birleştirilir:

- **Vektör arama** (pgvector): anlamca yakın parçaları bulur.
- **Tam metin arama** (PostgreSQL, Türkçe): ortak kelimeleri bulur. `IŞIK`/`ışık` ve `IBAN`/`iban` gibi yazımlar eşleşir.

Giriş yaptıktan sonra `/api/search?q=...&mode=Hybrid|Vector|Text` ile her yöntem ayrı denenebilir.

Varsayılan `Fake` embedding sağlayıcısı anahtarsız çalışır ama anlamı bilmez, yalnızca ortak kelimelere bakar. Gerçek bir model için `.env` içindeki `EMBEDDING_*` değerleri doldurulur. Model değişince belgeler kendiliğinden yeniden işlenir.

## Cevap nasıl üretilir?

1. Soruya en uygun parçalar aranır. Takip sorularında önceki soru da aramaya eklenir.
2. Yeterince yakın parça yoksa model hiç çağrılmaz, "Bu bilgiyi belgelerde bulamadım." cevabı verilir.
3. Model yalnızca verilen parçalara dayanarak cevap yazar ve kullandığı parçaların kimliklerini döndürür.
4. Sunucu bu kimlikleri denetler. Gerçek bir kaynağı olmayan cevap gösterilmez.

Varsayılan `Fake` sohbet sağlayıcısı cevap yazmaz, en iyi parçayı alıntılar. Gerçek bir model için `.env` içindeki `CHAT_*` değerleri doldurulur. Gerçek servislere giden çağrılar `DAILY_LLM_CALL_LIMIT` ile günlük olarak sınırlanır; bir soru genellikle iki çağrı kullanır.

## Klasörler

| Klasör | İçerik |
|---|---|
| `src/SupportAssistant` | Web uygulaması |
| `tests/SupportAssistant.Tests` | Testler |
| `demo-veri/mavi-raf` | Örnek belgeler |
| `degerlendirme` | Değerlendirme soruları |

Demo verisindeki "Mavi Raf" mağazası hayalidir.
