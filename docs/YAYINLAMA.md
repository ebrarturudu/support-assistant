# Yayına alma

Uygulama tek bir sunucuda Docker Compose ile çalışacak şekilde hazırlandı: Caddy (HTTPS), uygulama ve PostgreSQL.

## Barındırma seçenekleri

Fiyatlar 1 Ocak 2027'de sağlayıcıların resmi sayfalarından okundu ve değişebilir. Sipariş vermeden önce sayfayı yeniden kontrol edin.

| | Hetzner Cloud | DigitalOcean | Railway |
|---|---|---|---|
| 2 GB RAM | CPX12: 1 vCPU, 40 GB disk, **9,99 €/ay** (Helsinki) | Basic: 1 vCPU, 50 GB disk, **12 $/ay** | Kullanım başına ödeme |
| 4 GB RAM | CPX22: 2 vCPU, 80 GB disk, **16,99 €/ay** (Helsinki) | Basic: 2 vCPU, 80 GB disk, **24 $/ay** | Kullanım başına ödeme |
| Trafik | 20 TB dahil | 2 TB / 4 TB dahil | 0,05 $/GB |
| Yedek | Ek ücretli | Haftalık +%20, günlük +%30 | – |
| Fiyat yapısı | KDV hariç | Vergi durumu sayfada belirtilmemiş | Hobby 5 $/ay (5 $ kullanım dahil); RAM 10 $/GB/ay, işlemci 20 $/vCPU/ay, disk 0,15 $/GB/ay |
| Bu projeye uygunluk | Compose dosyası olduğu gibi çalışır | Compose dosyası olduğu gibi çalışır | Compose yerine ayrı servisler kurmak gerekir |

Kaynaklar: [Hetzner](https://www.hetzner.com/cloud/regular-performance), [DigitalOcean](https://www.digitalocean.com/pricing/droplets) ve [yedek ücretleri](https://docs.digitalocean.com/products/backups/details/pricing/), [Railway](https://docs.railway.com/reference/pricing/plans)

Sipariş öncesi netleştirilmesi gerekenler:
- Hetzner: IPv4 adresinin fiyata dahil olup olmadığı konusunda resmi sayfalar çelişiyor. Daha ucuz "Cost-Optimized" planlar okunduğu anda satışta değildi.
- DigitalOcean: Seçilen planın Avrupa bölgesinde sunulduğu fiyat sayfasından doğrulanamadı.

**Öneri:** Hetzner CPX12 veya DigitalOcean 2 GB. Yerel denemede üç konteyner, yük yokken toplam yaklaşık 170 MB bellek kullandı. İmajı sunucuda derlemek daha fazla bellek ister; 2 GB'lık bir sunucuda derleme denenmedi.

Model servisinin ücreti bunlara dahil değildir.

## Kurulum

1. Sunucuya Docker kurun, güvenlik duvarında yalnızca 22, 80 ve 443 numaralı portları açın.
2. Alan adının A (ve varsa AAAA) kaydını sunucuya yönlendirin. Caddy sertifikayı ancak bundan sonra alabilir.
3. Depoyu indirin ve ayar dosyasını oluşturun:
   ```
   git clone https://github.com/ebrarturudu/support-assistant.git
   cd support-assistant
   cp .env.example .env
   chmod 600 .env
   ```
4. `.env` içinde şunları doldurun:
   - `DOMAIN`: alan adı, örneğin `destek.ornek.com`
   - `POSTGRES_PASSWORD`: `openssl rand -hex 24` çıktısı. Örnek şifreyi kullanmayın.
   - `REGISTRATION_ENABLED`: ilk hesabı açarken `true`, sonra `false`
   - `CHAT_*`, `EMBEDDING_*`, `DAILY_LLM_CALL_LIMIT`: gerçek model kullanılacaksa
5. Başlatın ve kontrol edin:
   ```
   docker compose -f docker-compose.prod.yml up --build --detach
   curl https://ALAN-ADI/health
   ```
6. Hesabınızı açtıktan sonra `REGISTRATION_ENABLED=false` yapıp 5. adımı tekrarlayın.

## Yedek

```
docker compose -f docker-compose.prod.yml exec -T db pg_dump -U support -Fc support_assistant > yedek.dump
```

Belgeler de veritabanında olduğu için tek dosya yeterlidir. Dosyayı sunucunun dışında saklayın; içinde belgeler, sorular ve şifre özetleri bulunur.

Yeni ve boş bir kurulumda geri yükleme:

```
docker compose -f docker-compose.prod.yml stop app
docker compose -f docker-compose.prod.yml exec -T db pg_restore -U support --clean --if-exists -d support_assistant < yedek.dump
docker compose -f docker-compose.prod.yml start app
```

## Güncelleme

Önce yedek alın. Veritabanı değişiklikleri açılışta kendiliğinden uygulanır ve eski sürüme otomatik dönüş yoktur.

```
git pull
docker compose -f docker-compose.prod.yml up --build --detach
```

Uygulama yeniden başlarken birkaç saniye 502 hatası görülebilir.

## Yayından önce

- Model servisinin panelinden harcama sınırı koyun.
- Gerçek modelle `docker compose run --rm --build evaluation` raporu alıp cevapları elle okuyun.
- Gerçek model kullanılınca belge parçaları ve ziyaretçi soruları o servise gönderilir. Gerçek müşterilerle kullanmadan önce aydınlatma metni ve KVKK yükümlülüklerini bir uzmanla değerlendirin.
