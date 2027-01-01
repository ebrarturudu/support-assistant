# Support Assistant

İşletme belgelerinden kaynak göstererek cevap veren, web sitelerine tek satır kodla eklenebilen RAG tabanlı müşteri destek botu.

**Teknolojiler:** ASP.NET Core (.NET 10), EF Core, PostgreSQL + pgvector, Docker, xUnit, GitHub Actions

![Demo sayfasında kaynaklı cevap](docs/ekran/demo.png)

Ekran görüntüsündeki cevap sahte (`Fake`) sağlayıcıyla üretildi: belgedeki en uygun parçanın alıntısıdır.

## Mimari

```mermaid
flowchart LR
    Z[Ziyaretçi<br>widget.js] -->|soru| S[Sınırlar ve<br>izinli site denetimi]
    S --> C[Sohbet]
    C --> A[Hibrit arama]
    A --> DB[(PostgreSQL<br>pgvector + tam metin)]
    C -->|soru + bulunan parçalar| L[Dil modeli<br>Fake veya OpenAI uyumlu]
    L -->|cevap + kaynak kimlikleri| C
    I[İşletme paneli] -->|belge| DB
    DB --> B[Arka plan işleyici<br>metin, parçalama, embedding]
    B --> DB
```

Tek bir ASP.NET Core uygulaması ve tek bir veritabanı vardır. Belge kuyruğu da veritabanındadır, ayrı bir mesaj kuyruğu yoktur. Her sorgu, `AppDbContext` içindeki filtreyle işletme kimliğine göre süzülür.

## Çalıştırma

Docker yeterlidir:

```
docker compose up --build
```

- http://localhost:8080 : hayali Mavi Raf mağazasının demo sayfası, üyeliksiz denenebilir
- http://localhost:8080/panel/ : işletme paneli; hesap açma, belge yükleme, widget kodu
- http://localhost:8080/health : `Healthy`, veritabanına ulaşılamazsa 503

Yerel geliştirme için varsayılan değerler yeterlidir. Değiştirmek için `.env.example` dosyasını `.env` adıyla kopyalayın.

## Siteye ekleme

Panelde sitenin adresi "İzinli siteler" alanına eklenir, ardından verilen satır sayfaya yapıştırılır:

```html
<script src="https://ALAN-ADI/widget.js" data-bot="PUBLIC_BOT_ID" defer></script>
```

![İşletme paneli](docs/ekran/panel.png)

Widget, Shadow DOM sayesinde sitenin stillerinden etkilenmez. Cevaplar sayfaya yalnızca düz metin olarak yazılır, HTML olarak çalıştırılmaz.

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

Testler geçici bir PostgreSQL konteyneri başlatır. Tarayıcı testleri için bilgisayarda Google Chrome kurulu olmalıdır.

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

## Değerlendirme

```
docker compose run --rm --build evaluation
```

Komut, `degerlendirme/sorular.json` içindeki 30 soruyu geçici bir veritabanında sorar ve `degerlendirme/raporlar` klasörüne tarihli bir rapor yazar. Rapor üç arama yöntemini (vektör, metin, hibrit) Hit@1, Hit@5 ve MRR ile karşılaştırır, ayrıca doğru "bulamadım" ve beklenen bilgi oranını verir.

Sahte sağlayıcıyla üretilen raporların adı `-fake` ile biter ve içinde uyarı bulunur; bu sayılar gerçek bir modelin başarısını göstermez. Gerçek bir model ayarlıysa komut önce yaklaşık çağrı sayısını yazar ve açık onay olmadan başlamaz.

## Güvenlik

- İşletme verisi tek noktadaki sorgu filtresiyle ayrılır; testler filtre kaldırılınca başarısız olur.
- Panelde CSRF koruması, tüm sayfalarda içerik güvenlik politikası (CSP) vardır.
- IP ve bot başına istek sınırı ile günlük LLM çağrı kotası uygulanır.
- Sorular IP adresi olmadan saklanır ve 30 gün sonra silinir.

## Bilinen sınırlar

- Gerçek bir dil modeliyle henüz ölçüm yapılmadı.
- Taranmış (resim) PDF'ler okunmaz. Karmaşık tablolu PDF'ler denenmedi.
- Uygulama tek kopya çalışacak şekilde tasarlandı.
- E-posta doğrulama ve şifre sıfırlama yoktur.

## Yayına alma

Üretim ayarları, barındırma karşılaştırması ve yedekleme: [docs/YAYINLAMA.md](docs/YAYINLAMA.md)

## Klasörler

| Klasör | İçerik |
|---|---|
| `src/SupportAssistant` | Web uygulaması |
| `tests/SupportAssistant.Tests` | Testler |
| `demo-veri/mavi-raf` | Örnek belgeler |
| `degerlendirme` | Değerlendirme soruları ve raporları |

Demo verisindeki "Mavi Raf" mağazası hayalidir.
