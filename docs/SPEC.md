# Ürün tanımı

## Amaç
İşletme belgelerini yükler, bot bu belgelerden kaynak göstererek cevap verir. İşletme botu sitesine tek satırla ekler:

```html
<script src="https://ALAN-ADI/widget.js" data-bot="PUBLIC_BOT_ID" defer></script>
```

Ziyaretçi, üye olmadan hayali "Mavi Raf" mağazasının demo sayfasında botu deneyebilir.

## Teknolojiler
- ASP.NET Core (.NET 10 LTS) Web API, EF Core
- PostgreSQL + pgvector
- Yönetim paneli, demo ve widget: sade HTML/CSS/JavaScript, ayrı frontend derlemesi yok
- xUnit; veritabanı testleri gerçek PostgreSQL ile (Testcontainers)
- Docker Compose, GitHub Actions

## Özellikler
**İşletme hesabı:** Kayıt, giriş, çıkış (ASP.NET Core Identity, cookie). Canlıda açık kayıt ayarla kapatılabilir. Her hesap yalnızca kendi verisini görür.

**Belgeler:** PDF (metin içeren), TXT ve MD yükleme, listeleme, silme. En çok 5 MB. İşlenme durumu: bekliyor, işleniyor, hazır, hata. İşleme, veritabanı tabanlı basit bir arka plan servisinde yapılır ve yeniden başlatmada kaybolmaz. Taranmış PDF için OCR yok; anlaşılır hata verilir.

**Arama:** Başlık/paragraf sınırına duyarlı, örtüşmeli parçalama. Vektör arama + PostgreSQL Türkçe tam metin araması, Reciprocal Rank Fusion ile birleştirilir. Parçada belge adı, başlık ve varsa sayfa no tutulur.

**Cevap:** Yalnızca bulunan parçalara dayanır, kaynakları gösterir. Yeterli kaynak yoksa "Bu bilgiyi belgelerde bulamadım" der. Modelin döndürdüğü kaynak kimlikleri, gerçekten getirilen parçalarla sunucuda doğrulanır. Takip soruları için kısa sohbet geçmişi kullanılır.

**Widget:** Shadow DOM ile siteden yalıtılmış, mobil uyumlu, klavye ile kullanılabilir. İçerik `textContent` ile basılır; model çıktısı HTML olarak çalıştırılmaz.

**Panel:** Belgeler, bot adı ve karşılama mesajı, izinli alan adları, kopyalanabilir widget kodu, son sorular ve cevaplanamayan sorular.

## LLM sağlayıcıları
`IChatProvider` ve `IEmbeddingProvider` arayüzleri:
- `Fake`: anahtarsız, deterministik; geliştirme ve testler için varsayılan. Cevabı en iyi parçadan alıntılar.
- `OpenAiCompatible`: adres, model ve anahtar ortam değişkenlerinden gelir. Sohbet ve embedding için ayrı ayrı ayarlanabilir.

Embedding modeli ve boyutu kaydedilir. Model değişirse belgeler yeniden işlenir; farklı modellerin vektörleri karıştırılmaz.

## Kötüye kullanım ve maliyet sınırları
- IP ve bot başına istek sınırı, soru uzunluğu sınırı, cevap token sınırı
- Uygulama genelinde günlük LLM çağrı üst sınırı, veritabanında sayılır
- Widget API'sinde izinli alan adı (Origin) kontrolü. Origin tarayıcı dışında taklit edilebilir; asıl koruma sınırlar ve kotadır
- Vekil sunucu arkasında gerçek IP yalnızca güvenilen vekilden alınır
- Panel formlarında CSRF koruması
- Sohbet kayıtlarında IP saklanmaz, kayıtlar 30 gün sonra silinir, widget'ta kısa bilgilendirme bulunur

## Kapsam dışı
Ödeme, OCR, WhatsApp entegrasyonu, canlı temsilci, mobil uygulama, model eğitimi.
