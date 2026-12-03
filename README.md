# KolayPOS — Sade, Mobil Uyumlu Restoran & Kafe POS Sistemi

Küçük ve orta ölçekli restoran, kafe, büfe ve pastaneler için karmaşık kurulum gerektirmeyen, telefon, tablet ve bilgisayardan anında kullanılabilen sade adisyon, mutfak takip ve kasa yönetim sistemi.

---

## ✨ Neden KolayPOS?

- **Son Kullanıcı Dostu & Karmaşasız:** Zorunlu giriş PIN labirentleri, karmaşık menüler ve teknik terimler yok. Uygulamayı açtığınız anda 4 sade sekme hazırdır: **Masalar**, **Sipariş**, **Mutfak**, **Özet & Ayarlar**.
- **Tam Mobil & Masaüstü Uyumlu:**
  - **Telefonlarda:** Başparmak dostu alt navigasyon çubuğu, 2 sütunlu dokunmatik ürün kartları, dokunmatik arka planlı yukarı kayan sepet/ödeme çekmecesi ve **"Ana Ekrana Ekle" (PWA)** tam ekran desteği.
  - **Tablet & Bilgisayarda:** Solda kategorili menü, sağda adisyon ve ödeme paneli yan yana; mutfak kartları çoklu sütun düzeninde.
- **İnternetsiz Yerel Ağda Anında Çalışır:** Harici CDN veya bulut sunucu gerektirmez. Kendi yerel Wi-Fi ağınızda sıfır kurulumla tüm cihazları bağlar.

---

## 🚀 Başlıca Özellikler

### 🪑 Masalar & Hızlı Satış (Gel-Al)
- Dolu/boş masa takibi, masa bazlı güncel tutar ve ürün adedi görünümü (`Tümü / Dolu / Boş` filtresi).
- **Hızlı Satış (Gel-Al / Paket):** Masa açmadan tek dokunuşla sipariş oluşturup mutfağa iletme ve anında ödeme alma.
- **Masa Taşıma (`🔄 Taşı`):** Açık bir adisyonu tek dokunuşla başka bir boş masaya aktarma.

### 🧾 Sipariş, Self Servis İndirimi & Vergi
- Ürünlere tek dokunuşla ekleme, adet artırıp azaltma ve hazır hızlı notlarla (`Acısız`, `Soğansız`, `Az Pişmiş` vb.) ürün notu ekleme.
- **Self Servis İndirimi:** Sipariş ve ödeme ekranında tek tıkla açılıp kapanabilen, **Yüzde (`%`)** veya **Sabit Tutar (`TL`)** bazlı indirim.
- **Esnek Vergi Seçenekleri:** Ayarlardan yüzde (`%`) veya sabit tutar (`TL`), fiyatlara dahil veya hariç seçenekleri.
- **Yazdırılabilir Fiş / Adisyon (`🖨️ Fiş`):** `58mm/80mm` termal yazıcılar ve standart yazıcılar ile uyumlu sade fiş çıktısı.

### 👨‍🍳 Gerçek Zamanlı Mutfak Ekranı
- Bilgisayar, telefon ve tabletler **Server-Sent Events (SSE)** üzerinden anlık senkronize olur; sipariş gönderildiği anda sayfa yenilemeden mutfağa düşer.
- Her sipariş kartında: **Masa Adı**, **Sipariş Saati**, **Canlı Bekleme Süresi (`⏱`)**, **Çeşit / Toplam Adet** ve **Toplam Tutar** gösterilir.
- **Yeni Eklenenler Vurgusu:** Açık bir masaya sonradan eklenen ürünler mutfak kartında sarı **`YENİ EKLENDİ`** etiketiyle net biçimde ayrılır.
- **İstasyon Filtresi & Sesli Uyarı:** `Tümü / Mutfak / Bar` filtreleme, yeni sipariş / hazır uyarı sesleri (`🔔 Ses Açık / Sessiz`).

### 📱 QR ile Telefondan Bağlanma & Müşteri Masa Modu
- Sağ üstteki **`📱 Telefondan Aç`** butonuna basarak yerel ağ adresinizi (`http://192.168.x.x:5080`) çevrimdışı oluşan **QR kod** ile okutup telefonunuzdan hemen bağlanabilirsiniz.
- **Opsiyonel Müşteri Masa Modu (`/?masa=Masa%201&musteri=1`):** Müşteriler sadece kendi masalarının menüsünü, sepetini görür, sipariş verebilir ve **`🔔 Garson Çağır`** butonuna basabilir (kasa ve yönetim ekranlarına erişemez).

### 💾 Güvenli SQLite Veritabanı & Yönetim
- Tüm veriler tek bir SQLite dosyasında (`Veri/kolaypos.db`) **WAL (Write-Ahead Logging)** modunda tutulur; birden fazla telefon ve bilgisayar aynı anda işlem yaptığında veritabanı kilitlenmez veya bozulmaz.
- **Özet & Ayarlar:** Günlük toplam ciro, nakit/kart dağılımı, masa ekleme/silme, ürün ekleme/düzenleme, tükenen ürünü geçici gizleme (`Pasif Yap / Aktif Et`) ve isteğe bağlı Yönetici PIN kilidi.

---

## 🛠️ Kurulum ve Çalıştırma

### Gereksinimler
- Windows (veya .NET 11 destekleyen işletim sistemi)
- [.NET 11 SDK / Runtime](https://dotnet.microsoft.com/) *(veya `dotnet publish` ile oluşturulan `App/KolayPOS.exe`)*

### Hızlı Başlatma
1. Depoyu klonlayın veya indirin:
   ```bash
   git clone https://github.com/said19605353gemini-cell/KolayPOS.git
   cd KolayPOS
   ```
2. **`BASLAT.bat`** dosyasına çift tıklayın *(veya terminalde `dotnet run -c Release` çalıştırın)*.
3. Tarayıcınız otomatik olarak açılacaktır (`http://localhost:5080`).
4. Aynı Wi-Fi ağındaki telefon veya tabletlerden bağlanmak için terminalde çıkan `http://192.168.x.x:5080` adresine girin ya da uygulama içindeki **`📱 Telefondan Aç`** QR kodunu okutun.

> **Not:** Telefonların yerel ağdan bağlanabilmesi için ilk çalıştırmada Windows Güvenlik Duvarı uyarısı çıkarsa **"İzin Ver (Özel Ağlar)"** seçeneğini onaylayın.

---

## 📂 Proje Yapısı

```text
KolayPOS/
├── BASLAT.bat              # Windows tek tık başlatıcı
├── KolayPOS.csproj         # .NET 11 Web API + Microsoft.Data.Sqlite 11.0.0
├── Program.cs              # HTTP/SSE sunucusu, yerel ağ IP algılama ve API uçları
├── Data/
│   └── Database.cs         # SQLite WAL veritabanı yönetimi ve hesaplama mantığı
└── wwwroot/
    ├── index.html          # Mobil öncelikli tek sayfa (SPA) arayüzü
    ├── style.css           # Açık/koyu tema, mobil çekmece ve yazdırma stilleri
    ├── app.js              # Uygulama durumu, anlık SSE senkronizasyonu ve işlemler
    ├── qr.js               # Harici bağımlılıksız çevrimdışı QR kod SVG üreticisi
    └── manifest.json       # Mobil "Ana Ekrana Ekle" (PWA) yapılandırması
```
