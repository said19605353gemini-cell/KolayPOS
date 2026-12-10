<img width="1782" height="866" alt="image" src="https://github.com/user-attachments/assets/a347b44c-4a25-4a0f-8a25-8f0838017542" />


<img width="1907" height="890" alt="image" src="https://github.com/user-attachments/assets/1d2dbb8a-9673-4a1f-a148-2a23611b26dd" />


# KolayPOS — Sade, Mobil Uyumlu Restoran & Kafe POS Sistemi

Küçük ve orta ölçekli restoran, kafe, büfe ve pastaneler için karmaşık kurulum gerektirmeyen; **taşınabilir MariaDB 11.8 LTS**, **Windows Masaüstü & Web Sunucu Kontrol Paneli** ile gelen, telefon, tablet ve bilgisayardan anında kullanılabilen adisyon, mutfak takip ve kasa yönetim sistemi.

---

## ✨ Neden KolayPOS?

- **Sıfır Kurulum (Tak-Çalıştır Portable):** GitHub Releases üzerinden indirilen pakette `.NET 11` çalışma zamanı ve **MariaDB 11.8 Portable** gömülü gelir. Windows Servisi kurmaz; tek tıkla açılır ve kapanırken veritabanını güvenle kapatır.
- **Son Kullanıcı Dostu & Karmaşasız:** Zorunlu giriş PIN labirentleri, karmaşık menüler ve teknik terimler yok. Uygulamayı açtığınız anda 4 sade sekme hazırdır: **Masalar**, **Sipariş**, **Mutfak**, **Özet & Ayarlar**.
- **Tam Mobil & Masaüstü Uyumlu:**
  - **Telefonlarda:** Başparmak dostu alt navigasyon çubuğu, 2 sütunlu dokunmatik ürün kartları, yukarı kayan sepet/ödeme çekmecesi ve **"Ana Ekrana Ekle" (PWA)** tam ekran desteği.
  - **Tablet & Bilgisayarda:** Solda kategorili menü, sağda adisyon ve ödeme paneli yan yana; mutfak kartları çoklu sütun düzeninde.
- **İnternetsiz Yerel Ağda Anında Çalışır:** Harici CDN veya bulut sunucu gerektirmez. Kendi yerel Wi-Fi ağınızdaki tüm cihazları anlık olarak bağlar.

---

## 🚀 Başlıca Özellikler

### 🖥️ Masaüstü & Web Sunucu Kontrol Paneli
- **Windows Masaüstü Kontrol Paneli & Sistem Tepsisi (Tray):** `KolayPOS.exe` açıldığında Başlat / Durdur / Yeniden Başlat, Tarayıcıda Aç, Tek Tık SQL Yedeği Al (`Veri\Yedekler\`), Veri Klasörünü Aç ve canlı sunucu/MariaDB günlüğü tek pencerede sunulur. Pencere kapatıldığında sistem tepsisine küçülebilir.
- **Web Sunucu Paneli (Özet & Ayarlar içinde):** İşletmedeki yönetici tarayıcı üzerinden de sunucu durumunu görebilir, SQL yedeği (`.sql`) indirebilir, canlı günlükleri izleyebilir ve sunucu ayarlarını güncelleyebilir *(yönetici `admin_pin` tanımlıysa PIN ile korunur)*.
- **Değiştirilebilir Sunucu & MariaDB Ayarları (`Veri\server-config.json`):**
  - Web / POS HTTP Portu (varsayılan `5080`)
  - MariaDB Portu (varsayılan `3307`)
  - MariaDB `root` şifresi belirleme / değiştirme / kaldırma
  - Dış ağ erişimi açma/kapatma (`127.0.0.1` yerel veya `0.0.0.0` ile ağdaki HeidiSQL / DBeaver / Navicat vb. araçlardan erişim)
  - Başlangıçta otomatik başlatma, tarayıcıyı açma ve tepsiye küçültme seçenekleri

### 💾 Kurumsal POS İçin Yapılandırılmış MariaDB 11.8 Portable
- Tüm veriler `Veri\mariadb` dizininde, otomatik üretilen taşınabilir `my.ini` yapılandırmasıyla çalışır:
  - **`default-storage-engine=InnoDB`:** Çökme ve elektrik kesintilerine dayanıklı işlemsel depolama motoru.
  - **`innodb_flush_log_at_trx_commit=1`:** Her tamamlanan satış/sipariş işlemini anında diske yazar; ani güç kesintisinde veri kaybını önler.
  - **`innodb_buffer_pool_size` (`128M` / `256M` / `512M`):** Eski ve düşük RAM'li kasa bilgisayarları yormamak için varsayılan `128M` ile başlar ve panelden değiştirilebilir.

### 🪑 Masalar & Hızlı Satış (Gel-Al)
- Dolu/boş/hazır/çağrı masa takibi, masa bazlı güncel tutar ve ürün adedi görünümü (`Tümü / Dolu / Boş` filtresi).
- **Hızlı Satış (Gel-Al / Paket):** Masa açmadan tek dokunuşla sipariş oluşturup mutfağa iletme ve anında ödeme alma.
- **Masa Taşıma (`🔄 Taşı`):** Açık bir adisyonu tek dokunuşla başka bir boş masaya aktarma.

### 🧾 Sipariş, Self Servis İndirimi & Vergi
- Ürünlere tek dokunuşla ekleme, adet artırıp azaltma ve hazır hızlı notlarla (`Acısız`, `Soğansız`, `Az Pişmiş` vb.) ürün notu ekleme.
- **Self Servis İndirimi:** Sipariş ve ödeme ekranında tek tıkla açılıp kapanabilen, **Yüzde (`%`)** veya **Sabit Tutar (`TL`)** bazlı indirim.
- **Esnek Vergi Seçenekleri:** Ayarlardan yüzde (`%`) veya sabit tutar (`TL`), fiyatlara dahil veya hariç seçenekleri.
- **Otomatik & Manuel Fiş Yazdırma (`58mm`/`80mm`):** Sipariş mutfağa gönderildiğinde yalnızca yeni eklenen kalemler için **Mutfak Fişi**, ödeme alındığında ise **Müşteri Satış Fişi** otomatik yazdırılır. Doğrudan Windows yazıcısına diyalogsuz sessiz baskı (`ReceiptPrinter`), ayrı Kasa/Mutfak yazıcısı seçimi ve tarayıcı yazdırma (`window.print`) seçenekleri sunulur (`Microsoft Print to PDF` seçiliyse `Veri\Fisler\` klasörüne otomatik PDF kaydeder).

### 👨‍🍳 Gerçek Zamanlı Mutfak Ekranı
- Bilgisayar, telefon ve tabletler **Server-Sent Events (SSE)** üzerinden anlık senkronize olur; sipariş gönderildiği anda sayfa yenilemeden mutfağa düşer.
- Her sipariş kartında: **Masa Adı**, **Sipariş Saati**, **Canlı Bekleme Süresi (`⏱`)**, **Çeşit / Toplam Adet** ve **Toplam Tutar** gösterilir.
- **Yeni Eklenenler Vurgusu:** Açık bir masaya sonradan eklenen ürünler mutfak kartında sarı **`YENİ EKLENDİ`** etiketiyle net biçimde ayrılır.
- **İstasyon Filtresi & Sesli Uyarı:** `Tümü / Mutfak / Bar` filtreleme (istasyon bazlı hazır işaretleme), yeni sipariş / hazır uyarı sesleri (`🔔 Ses Açık / Sessiz`).

### 📱 QR ile Telefondan Bağlanma & Müşteri Masa Modu
- Sağ üstteki **`📱 Telefondan Aç`** butonuna basarak yerel ağ adresinizi (`http://192.168.x.x:5080`) çevrimdışı oluşan **QR kod** ile okutup telefonunuzdan hemen bağlanabilirsiniz.
- **Opsiyonel Müşteri Masa Modu (`/?masa=Masa%201&musteri=1`):** Müşteriler sadece kendi masalarının menüsünü ve sepetini görür, sipariş verebilir ve **`🔔 Garson Çağır`** butonuna basabilir (kasa ve yönetim ekranlarına erişemez).
- **Özel Ekran Kısayolları:** `/?ekran=mutfak` ile doğrudan Mutfak ekranında, `/?masa=Masa%201` ile doğrudan ilgili masada açılış yapılabilir.

---

## 🛠️ Kurulum ve Çalıştırma

### 1. Hazır Sürüm (Önerilen — Kurulum Gerektirmez)
1. [Releases](https://github.com/said19605353gemini-cell/KolayPOS/releases) sayfasından son **`KolayPOS-v*-win-x64.zip`** dosyasını indirin ve bir klasöre çıkarın.
2. **`KolayPOS.exe`** dosyasına çift tıklayın.
3. Masaüstü Sunucu Kontrol Paneli açılacak, ilk kurulumda `Veri\mariadb` otomatik hazırlanacak ve tarayıcınızda POS arayüzü (`http://localhost:5080`) açılacaktır.

### 2. Kaynak Koddan Derleme & Çalıştırma
**Gereksinimler:** Windows 10/11 (x64) ve [.NET 11 SDK](https://dotnet.microsoft.com/)
```powershell
git clone https://github.com/said19605353gemini-cell/KolayPOS.git
cd KolayPOS
# Resmi MariaDB 11.8.10 Portable dosyalarını indirip MariaDB\ klasörüne hazırlar:
powershell -ExecutionPolicy Bypass -File .\scripts\setup-mariadb.ps1
dotnet run -c Release
```
*(Hazır çıktı almak için: `dotnet publish -c Release -r win-x64 --self-contained true -o App` ardından `BASLAT.bat` dosyasını kullanabilirsiniz.)*

> **Not:** Telefonların yerel ağdan bağlanabilmesi için ilk çalıştırmada Windows Güvenlik Duvarı uyarısı çıkarsa **"İzin Ver (Özel Ağlar)"** seçeneğini onaylayın.

---

## 📂 Proje Yapısı

```text
KolayPOS/
├── BASLAT.bat                   # Windows tek tık başlatıcı
├── KolayPOS.csproj              # .NET 11 (WinExe + Web API) + MySqlConnector 3.0.0
├── Program.cs                   # Masaüstü/Headless başlatıcı ve tek örnek koruması
├── scripts/
│   └── setup-mariadb.ps1        # Resmi MariaDB 11.8 Portable indirici (SHA-256 doğrulamalı)
├── MariaDB/                     # Taşınabilir MariaDB 11.8 (Windows x64) ikili dosyaları (gitignore)
├── Server/
│   ├── PosServerHost.cs         # HTTP + MariaDB yaşam döngüsü, API uçları ve sunucu ayarları
│   └── ReceiptPrinter.cs        # 58mm/80mm sessiz Windows termal & PDF fiş yazıcı motoru
├── UI/
│   └── ServerPanelForm.cs       # Windows masaüstü sunucu kontrol paneli ve sistem tepsisi
├── Data/
│   ├── ServerConfig.cs          # Veri/server-config.json kalıcı sunucu yapılandırması
│   ├── MariaDbManager.cs        # Portable MariaDB başlatma, my.ini, parola/yetki ve yedekleme
│   └── Database.cs              # MariaDB (InnoDB) veritabanı yönetimi ve hesaplama mantığı
└── wwwroot/
    ├── index.html               # Mobil öncelikli tek sayfa (SPA) arayüzü
    ├── style.css                # Açık/koyu tema, mobil çekmece ve yazdırma stilleri
    ├── app.js                   # Uygulama durumu, anlık SSE senkronizasyonu ve işlemler
    ├── qr.js                    # Harici bağımlılıksız çevrimdışı QR kod SVG üreticisi
    └── manifest.json            # Mobil "Ana Ekrana Ekle" (PWA) yapılandırması
```
