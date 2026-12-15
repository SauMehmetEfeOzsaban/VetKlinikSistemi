# Veteriner Kliniği Randevu ve Hasta Takip Sistemi (VetKlinikSistemi)

- Öğrenci Numarası: B241210058
- Adı Soyadı: Mehmet Efe Özsaban
- Ders Grubu: 1. Öğretim A Grubu
- GitHub Bağlantısı: https://github.com/SauMehmetEfeOzsaban/VetKlinikSistemi

## Proje Hakkında

Bu proje, ASP.NET Core MVC (.NET 10) kullanılarak geliştirilen bir Veteriner Kliniği Randevu ve Hasta Takip Sistemidir. Sistem; klinik ve hizmet tanımlamaları, veteriner hekim ve müsaitlik yönetimi, evcil hayvan ve aşı takibi, hizmet süresi dahil çakışma kontrollü randevu mekanizması, LINQ tabanlı REST API ve yapay zekâ asistanlarının erişebileceği bir MCP sunucusunu içermektedir.

Uygulamada MVC sayfaları, REST API uçları ve MCP araçları aynı servis katmanını kullanır. Böylece randevu çakışma hesabı, müsaitlik kontrolü ve yetkilendirme gibi iş kuralları tek yerden yönetilir.

Sistemde 3 farklı rol bulunur:
- **Admin:** `b241210058@sakarya.edu.tr` / Şifre: `sau` (Klinik, hizmet, veteriner, müsaitlik, randevu ve rapor yönetimi)
- **Veteriner:** Kendi randevularını onaylar veya reddeder, tamamlanan randevulara muayene notu girer.
- **Üye (Hayvan Sahibi):** Kendi evcil hayvanlarını, aşı kayıtlarını ve randevularını yönetir. Adres çubuğundan ID değiştirerek başka bir üyenin verisine erişemez (IDOR koruması).

## Kullanılan Teknolojiler

- ASP.NET Core MVC (.NET 10 LTS), C#
- Entity Framework Core (Code First, Migration), LINQ
- SQL Server (LocalDB)
- ASP.NET Core Identity
- ModelContextProtocol.AspNetCore (MCP C# SDK)
- Bootstrap 5, HTML5, CSS3, JavaScript, jQuery

## Veritabanı Modeli (ER Diyagramı)

Veritabanı EF Core Code First ile oluşturulmuştur. `Kullanici` sınıfı ASP.NET Core Identity'nin `IdentityUser` sınıfından türetilmiştir. SQL Server'da çoklu silme (cascade delete) çakışması yaşanmaması için ilişkilerde `DeleteBehavior.Restrict` kullanılmış, hizmet fiyatı sonradan güncellense bile eski kayıtların etkilenmemesi için `Randevu` tablosunda `Ucret` ve `SureDakika` alanları ayrıca tutulmuştur.

```mermaid
erDiagram
    KULLANICI ||--o{ EVCIL_HAYVAN : "sahip olur"
    KULLANICI ||--o| VETERINER : "hekim hesabi"
    KLINIK ||--o{ HIZMET : "sunar"
    KLINIK ||--o{ VETERINER : "calistirir"
    KLINIK ||--o{ RANDEVU : "gerceklesir"
    VETERINER ||--o{ VETERINER_UZMANLIK : "sahiptir"
    UZMANLIK_ALANI ||--o{ VETERINER_UZMANLIK : "atanir"
    VETERINER ||--o{ VETERINER_HIZMET : "verebilir"
    HIZMET ||--o{ VETERINER_HIZMET : "eslesir"
    VETERINER ||--o{ VETERINER_MUSAITLIK : "musaitlik"
    EVCIL_HAYVAN ||--o{ ASI_KAYDI : "asi gecmisi"
    EVCIL_HAYVAN ||--o{ RANDEVU : "randevu alir"
    VETERINER ||--o{ RANDEVU : "muayene eder"
    HIZMET ||--o{ RANDEVU : "uygulanir"

    KULLANICI {
        string Id PK
        string Ad
        string Soyad
        string Email
        string McpApiToken
    }
    KLINIK {
        int Id PK
        string Ad
        string Adres
        string Telefon
        string CalismaGunleri
        timespan AcilisSaati
        timespan KapanisSaati
    }
    HIZMET {
        int Id PK
        int KlinikId FK
        string Ad
        string Aciklama
        int SureDakika
        decimal Ucret
    }
    UZMANLIK_ALANI {
        int Id PK
        string Ad
    }
    VETERINER {
        int Id PK
        string KullaniciId FK
        int KlinikId FK
        string AdSoyad
        string Unvan
        string Biyografi
    }
    VETERINER_UZMANLIK {
        int VeterinerId PK,FK
        int UzmanlikAlaniId PK,FK
    }
    VETERINER_HIZMET {
        int VeterinerId PK,FK
        int HizmetId PK,FK
    }
    VETERINER_MUSAITLIK {
        int Id PK
        int VeterinerId FK
        int Gun
        timespan BaslangicSaati
        timespan BitisSaati
    }
    EVCIL_HAYVAN {
        int Id PK
        string SahipId FK
        string Ad
        string Tur
        string Irk
        date DogumTarihi
        decimal Kilo
        string FotografYolu
    }
    ASI_KAYDI {
        int Id PK
        int EvcilHayvanId FK
        string AsiAdi
        date YapildigiTarih
        date SonrakiDozTarihi
    }
    RANDEVU {
        int Id PK
        int KlinikId FK
        int EvcilHayvanId FK
        int VeterinerId FK
        int HizmetId FK
        datetime BaslangicTarihSaati
        datetime BitisTarihSaati
        int SureDakika
        decimal Ucret
        int Durum
        string MuayeneNotu
        datetime OlusturulmaTarihi
    }
```

## Ekran Görüntüleri

### Ana Sayfa
![Ana Sayfa](ekran-goruntuleri/ana-sayfa.png)

### Admin Yönetim Paneli
![Admin Paneli](ekran-goruntuleri/admin-paneli.png)

### Evcil Hayvan Detay, Aşı ve Muayene Geçmişi
![Evcil Hayvan Detay](ekran-goruntuleri/evcil-hayvan-detay.png)

### Veteriner Paneli (Randevu Onay/Red ve Muayene Notu)
![Veteriner Paneli](ekran-goruntuleri/veteriner-paneli.png)

### Hizmet ve Ciro Raporları (REST API + LINQ)
![Hizmet ve Ciro Raporları](ekran-goruntuleri/raporlar-api.png)

## REST API Uçları

REST API uçları entity yerine DTO sınıfları döndürür ve LINQ sorguları ile filtreleme/gruplama yapar.

| Metot | Uç Nokta | Yetki | Açıklama | Durum Kodları |
| :--- | :--- | :--- | :--- | :--- |
| GET | `/api/veterinerler` | Herkese Açık | Tüm veteriner hekimleri uzmanlık ve hizmetleriyle listeler | 200 |
| GET | `/api/veterinerler/uygun?hizmetId={id}&tarih={yyyy-MM-dd}` | Herkese Açık | Seçilen tarih ve hizmet için uygun hekim ve saatleri döner | 200, 400 |
| GET | `/api/evcil-hayvanlar/{hayvanId}/asilar` | Giriş Gerekli | Evcil hayvanın geçmiş ve yaklaşan aşılarını döner (IDOR korumalı) | 200, 401, 403, 404 |
| GET | `/api/raporlar/hizmet-ciro` | Admin | Hizmet türüne göre randevu sayısı ve ciro raporu (LINQ GroupBy) | 200, 400, 403 |
| POST | `/api/randevular` | Üye / Admin | Çakışma kontrollü yeni randevu oluşturur | 201, 400, 401, 404 |

### Örnek İstek
```http
GET /api/veterinerler HTTP/1.1
Host: localhost:7297
Accept: application/json
```

### Örnek Cevap (200 OK)
```json
[
  {
    "id": 3,
    "adSoyad": "Efe O",
    "unvan": null,
    "klinikId": 3,
    "klinikAdi": "Yeni Veteriner Klinik",
    "uzmanlikAlanlari": [
      "Cerrahi",
      "Dermatoloji"
    ],
    "hizmetler": [
      "Yeni Veteriner Klinik"
    ]
  }
]
```

### Hatalı Parametre Örneği (400 Bad Request)
```http
GET /api/veterinerler/uygun?hizmetId=0&tarih=gecersiz HTTP/1.1
```
```json
{
  "mesaj": "Geçerli bir hizmetId parametresi gereklidir."
}
```

## MCP (Model Context Protocol) Entegrasyonu

Uygulamada `/mcp` uç noktasında çalışan bir MCP sunucusu bulunmaktadır. İstekler `Authorization: Bearer <McpApiToken>` başlığı ile doğrulanır ve her kullanıcı yalnızca kendi verisine erişebilir. Araçlar doğrudan MVC ve REST API ile aynı servis katmanını kullanır.

### MCP Araçları
- `asi_takvimi(hayvanAdi)`: Giriş yapan kullanıcının evcil hayvanına ait geçmiş ve yaklaşan aşıları listeler.
- `uygun_saatler(hizmetId, tarih)`: Belirtilen hizmet ve tarih için uygun veteriner hekimleri ve boş saatleri döner.
- `randevu_olustur(hayvanAdi, hizmetId, veterinerId, tarihSaat)`: Veri yazan araçtır. `Bekliyor` durumunda randevu oluşturur, çakışma veya kural hatası varsa nedenini döner.

### MCP Inspector Test Görüntüleri

**1. `asi_takvimi` aracı:**
![MCP Aşı Takvimi](ekran-goruntuleri/mcp-asi-takvimi.png)

**2. `uygun_saatler` aracı:**
![MCP Uygun Saatler](ekran-goruntuleri/mcp-uygun-saatler.png)

**3. `randevu_olustur` aracı (çakışma kontrolü):**
![MCP Randevu Oluştur](ekran-goruntuleri/mcp-randevu-olustur.png)

## Kurulum

1. Depoyu klonlayın:
   ```bash
   git clone [https://github.com/SauMehmetEfeOzsaban/VetKlinikSistemi.git](https://github.com/SauMehmetEfeOzsaban/VetKlinikSistemi.git)
   cd VetKlinikSistemi
   ```
2. Veritabanı bağlantı dizesini User Secrets üzerinden tanımlayın:
   ```bash
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=(localdb)\\mssqllocaldb;Database=VetKlinikDb;Trusted_Connection=True;MultipleActiveResultSets=true"
   ```
3. Veritabanını oluşturup uygulamayı çalıştırın:
   ```bash
   dotnet ef database update
   dotnet run
   ```