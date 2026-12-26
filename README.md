# VarlikTakip

Kişisel varlık, gelir ve gider takibi için Windows masaüstü uygulaması. Sunucu, veritabanı kurulumu ya da internet hesabı gerektirmez: tüm veri programın yanındaki tek bir SQLite dosyasında durur.

## Neler yapar?

- **Varlıklar:** Nakit, banka hesabı, PPF/fon gibi yatırımlar, gram/çeyrek/yarım/tam/cumhuriyet altın, gümüş, dolar, euro, sterlin. Ana ekranda toplam varlık ve türlere göre dağılım görünür.
- **Gider / gelir:** "Berbere 400 TL, nakitten" gibi girişler seçilen varlıktan düşer ya da ona eklenir.
- **Transfer:** Bankadan PPF'e para eklemek, döviz/altın almak ya da bozdurmak. Gelir, gider ya da getiri sayılmaz. Döviz/altın alırken "kaçtan aldın" kuru yazılır; kâr/zarar buna göre hesaplanır. EFT/havale masrafı gibi işlem ücreti ayrıca yazılır: kaynaktan düşer ve yalnızca ücret gider sayılır (istenirse bir kategoriye bağlanır).
- **Değer güncelleme:** PPF, fon gibi varlıkların güncel toplamı girilir. Aradaki fark **getiri** olarak raporlanır. Araya eklenen para getiri sayılmaz.
- **Bakiye eşitleme:** Nakit ve banka hesaplarında gerçek bakiye yazılır; kayıtlı bakiyeyle fark getiri değil **gider ya da gelir** olarak kaydedilir.
- **Parçalama:** Tek bir gider ya da gelir (veya bakiye farkı) kategorilere bölünebilir: 500 TL → 200 TL market + 300 TL eczane. Girerken ya da sonradan "Düzenle" ile yapılır.
- **Aylık rapor:** Gelir, gider (kategori ve bütçeye göre), net tasarruf, varlık bazında getiri, ay başı/ay sonu varlık ve son 12 ayın eğilimi.
- **Kategoriler ve bütçe:** Kategorileri sen oluşturursun; gider kategorilerine aylık bütçe konabilir.
- **Tekrarlayan gider şablonları:** Abonelik, fatura, kira. Otomatik düşmez. Bu ay bekleyen ödeme olarak listelenir ve gider girerken tek tıkla doldurulur.
- **Kurlar:** Açılışta internetten (finans.truncgil.com, yedek olarak TCMB) güncellenir. İstenirse elle girilir.
- **Hisse takibi:** "Takip" sayfasına BIST kodu ya da şirket adı eklenir (örneğin FENER). Program açıkken KAP bildirimleri ve haber başlıkları tarih, kaynak ve bağlantısıyla listelenir; tıklayınca tarayıcıda açılır. Yorum ya da yatırım tavsiyesi içermez, varlık toplamını etkilemez. İnternete yalnızca hisse kodu ve adı gider.
- **Arşiv ve silme:** Hareketi olan varlık/kategori önce arşive alınır. Arşivdeyken tekrar silinirse kalıcı silinir: varlık hareketleriyle birlikte (öncesinde otomatik yedek alınır), kategori ise hareketleri "Kategorisiz" bırakarak.
- **Yedekleme:** Her gün ilk açılışta otomatik yedek (son 14 gün saklanır), elle yedek alma/geri yükleme ve hareketleri CSV (Excel) olarak dışa aktarma.

### Getiri nasıl hesaplanıyor?

```
getiri = dönem sonu değer − dönem başı değer − dönem içinde eklenen/çekilen para
```

Örnek: PPF'te 10.000 TL var. Ay içinde 1.000 TL ekliyorsun, ay sonunda değer 11.400 TL oluyor. Getiri 400 TL çıkar, 1.400 TL değil.

Tüm portföy için şu eşitlik her zaman sağlanır:

```
ay sonu varlık = ay başı varlık + gelir − gider + açılış girişleri + getiri
```

## Kurulum (kullanıcılar için)

1. [Releases](../../releases) sayfasından `VarlikTakip-win-x64.zip` dosyasını indir.
2. İstediğin bir klasöre çıkar (örneğin `Belgeler\VarlikTakip`).
3. `VarlikTakip.exe`'yi çalıştır. .NET kurulumu gerekmez.

Veriler exe'nin yanındaki `Data` klasöründe tutulur (`Data\varliktakip.db`, yedekler `Data\Yedekler`). Program o klasöre yazamıyorsa (örneğin `Program Files` altına kurulduysa) `%LocalAppData%\VarlikTakip` kullanılır. Başka bir bilgisayara geçerken `Data` klasörünü kopyalaman yeterli.

## Ayarlar

`appsettings.json`:

| Ayar | Açıklama |
|---|---|
| `Storage:DataDirectory` | Veri klasörü. Boşsa exe'nin yanındaki `Data` klasörü kullanılır. |
| `Storage:KeepDailyBackups` | Kaç günlük otomatik yedek saklanacağı. |
| `Storage:RefreshRatesOnStartup` | Açılışta kurların internetten güncellenip güncellenmeyeceği. |
| `Storage:WatchRefreshMinutes` | Program açıkken takip edilen hisselere kaç dakikada bir bakılacağı (en az 5). `0` kendiliğinden bakmayı kapatır; sayfadaki yenile düğmesi yine çalışır. |

### Takip sayfasının kaynakları

- **KAP** (kap.org.tr): Sitenin kendi kullandığı adresler okunur. Belgelenmiş açık bir arayüz değildir; site değişirse `VarlikTakip.Service/Watch/KapClient.cs` uyarlanmalıdır.
- **Google Haberler RSS:** Google bu akışa yalnızca kişisel, ticari olmayan kullanım için izin verir.

Yalnızca başlık ve bağlantı saklanır, 90 günden eskiler silinir.

## Kısayollar

| Tuş | İşlem |
|---|---|
| Ctrl+G | Gider gir |
| Ctrl+E | Gelir gir |
| Ctrl+T | Transfer |
| F5 | Yenile (Takip sayfasında KAP ve haberlere yeniden bakar) |

## Geliştirme

Gereksinimler: .NET 10 SDK, Visual Studio 2026 (ya da `dotnet` CLI).

```
dotnet build VarlikTakip.slnx
dotnet run --project VarlikTakip.App
```

Tek dosyalık, .NET gerektirmeyen sürüm:

```
dotnet publish VarlikTakip.App/VarlikTakip.App.csproj -p:PublishProfile=Portable
```

Çıktı `artifacts/VarlikTakip` klasörüne yazılır. `v1.0.0` gibi bir etiket gönderildiğinde GitHub Actions aynı derlemeyi yapar ve zip dosyasını Releases'a ekler.

### Proje yapısı

| Proje | İçerik |
|---|---|
| `VarlikTakip.Data` | Tablolar (EF Core + SQLite), şema betikleri (`Schema/Scripts`, `PRAGMA user_version` ile sürümlenir) |
| `VarlikTakip.Service` | İş kuralları: hareketler, kurlar, hesaplama motoru (`Portfolio/Ledger`), raporlar, yedekleme |
| `VarlikTakip.App` | WPF arayüz (MVVM), koyu tema |

Şemaya yeni bir değişiklik eklemek için `VarlikTakip.Data/Schema/Scripts` altına bir sonraki numarayla (örneğin `002_...sql`) betik eklemek yeterlidir. Program açılışta eksik betikleri sırayla uygular.
