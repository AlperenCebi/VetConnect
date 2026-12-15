# VetConnect — Veteriner Kliniği Randevu ve Hasta Takip Sistemi

VetConnect, Sakarya Üniversitesi **Web Programlama** dersi (2026–2027 Güz Dönemi) kapsamında geliştirilen; web arayüzü (ASP.NET Core MVC), REST API ve MCP (Model Context Protocol) sunucusunu tek bir modüler monolit mimari üzerinde birleştiren **Veteriner Kliniği Randevu ve Hasta Takip Sistemi**dir.

## Proje Bilgileri

| Alan | Bilgi |
|---|---|
| **Üniversite / Ders** | Sakarya Üniversitesi — Web Programlama |
| **Dönem** | 2026–2027 Güz |
| **Ders Grubu** | `[Ders Grubu / Şube — eklenecek]` |
| **Geliştirici A (Backend & Altyapı)** | `[Öğrenci 1 Ad Soyad — eklenecek]` — `[Öğrenci 1 Numara — eklenecek]` (GitHub: `AlperenCebi`) |
| **Geliştirici B (Klinik & Arayüz Modülleri)** | `[Öğrenci 2 Ad Soyad — eklenecek]` — `[Öğrenci 2 Numara — eklenecek]` (GitHub: `[GitHub Kullanıcı Adı — eklenecek]`) |
| **GitHub Deposu** | https://github.com/AlperenCebi/VetConnect |
| **Proje İçi Hedef Tamamlanma / Resmî Teslim** | 16 Aralık 2026 / 18 Aralık 2026 |

## Projenin Amacı

VetConnect; veteriner kliniklerinin çalışma saatlerini, sundukları hizmetleri, veteriner hekimlerin uzmanlık ve müsaitlik takvimlerini, evcil hayvanların aşı geçmişlerini, randevu süreçlerini ve muayene kayıtlarını güvenli ve tutarlı bir biçimde yönetmeyi amaçlar.

Aynı iş kuralları (özellikle randevu çakışma kontrolü ve veri sahipliği doğrulaması) ortak uygulama servisleri üzerinden hem web arayüzüne, hem REST API uç noktalarına hem de MCP araçlarına sunulacaktır.

## Teknoloji Seti

- **Framework & Dil:** ASP.NET Core MVC (.NET 10 LTS), C#
- **Veri Erişimi & Veritabanı:** Entity Framework Core (`10.0.16`, Code First, Migrations, LINQ), SQLite
- **Kimlik Doğrulama & Yetkilendirme:** ASP.NET Core Identity (`10.0.16`, rol bazlı yetkilendirme: `Admin`, `Veterinarian`, `Member`)
- **MCP Entegrasyonu:** `ModelContextProtocol.AspNetCore` (`2.4.0`, Streamable HTTP `/mcp`), `@modelcontextprotocol/inspector`
- **Ön Yüz:** Bootstrap 5, HTML5, CSS3, JavaScript, jQuery
- **Test & Sürüm Kontrolü:** xUnit, `Microsoft.AspNetCore.Mvc.Testing`, Git, GitHub

## Veritabanı ER Diyagramı

Aşağıdaki ER diyagramı, `src/VetConnect.Web/Models/Entities` ve ilk EF Core migration (`InitialSchema`) ile birebir uyumludur:

```mermaid
erDiagram
    ApplicationUser ||--o| Veterinarian : "has optional profile"
    ApplicationUser ||--o{ Pet : "owns"
    Clinic ||--o{ ClinicWorkingHour : "has schedule"
    Clinic ||--o{ Service : "offers"
    Clinic ||--o{ Veterinarian : "employs"
    Veterinarian ||--o{ VeterinarianSpecialty : "has"
    Specialty ||--o{ VeterinarianSpecialty : "assigned to"
    Veterinarian ||--o{ VeterinarianService : "provides"
    Service ||--o{ VeterinarianService : "provided by"
    Veterinarian ||--o{ VeterinarianAvailability : "has shift"
    Pet ||--o{ VaccinationRecord : "has history"
    Veterinarian |o--o{ VaccinationRecord : "administers"
    Pet ||--o{ Appointment : "booked for"
    Veterinarian ||--o{ Appointment : "assigned to"
    Service ||--o{ Appointment : "scheduled for"

    ApplicationUser {
        string Id PK
        string UserName
        string Email UK
        string FullName
        datetime CreatedAtUtc
        bool IsActive
    }

    Clinic {
        int Id PK
        string Name
        string Address
        string Phone
        string Email
        string TimeZoneId
        bool IsActive
    }

    ClinicWorkingHour {
        int Id PK
        int ClinicId FK
        int DayOfWeek
        time OpenTime
        time CloseTime
        bool IsClosed
    }

    Service {
        int Id PK
        int ClinicId FK
        string Name
        int DurationMinutes
        decimal Price
        bool IsActive
    }

    Veterinarian {
        int Id PK
        string UserId FK
        int ClinicId FK
        string LicenseNumber UK
        string Title
        bool IsActive
    }

    Specialty {
        int Id PK
        string Name UK
        string Description
    }

    VeterinarianSpecialty {
        int VeterinarianId PK
        int SpecialtyId PK
    }

    VeterinarianService {
        int VeterinarianId PK
        int ServiceId PK
    }

    VeterinarianAvailability {
        int Id PK
        int VeterinarianId FK
        int DayOfWeek
        time StartTime
        time EndTime
        bool IsAvailable
    }

    Pet {
        int Id PK
        string OwnerId FK
        string Name
        string Species
        string Breed
        string Gender
        date BirthDate
        decimal WeightKg
        string MicrochipNumber UK
        bool IsActive
        datetime CreatedAtUtc
    }

    VaccinationRecord {
        int Id PK
        int PetId FK
        int VeterinarianId FK
        string VaccineName
        date AdministeredDate
        date NextDueDate
        string BatchNumber
        datetime CreatedAtUtc
    }

    Appointment {
        int Id PK
        int PetId FK
        int VeterinarianId FK
        int ServiceId FK
        datetime StartTimeUtc
        datetime EndTimeUtc
        int ServiceDurationMinutesSnapshot
        decimal ServicePriceSnapshot
        string Status
        string OwnerNotes
        string ExaminationNotes
        string Diagnosis
        string TreatmentPlan
        string CancellationReason
        datetime CreatedAtUtc
        datetime UpdatedAtUtc
        guid ConcurrencyStamp
    }
```

## Planlanan Modüller

1. **Ortak Altyapı & Veri Modeli:** Modüler monolit mimari, EF Core + SQLite veritabanı şeması ve migration yönetimi.
2. **Kimlik ve Yetkilendirme:** ASP.NET Core Identity, rol bazlı erişim kontrolü ve veri sahipliği (IDOR önleme) koruması.
3. **Klinik, Hizmet ve Veteriner Yönetimi:** Klinik bilgileri, çalışma saatleri, hizmet/süre/ücret tanımları, uzmanlık alanları ve hekim müsaitlik takvimi.
4. **Evcil Hayvan ve Sağlık Kayıtları:** Hayvan profili, aşı kayıtları ve yetkili veteriner muayene notları.
5. **Randevu Sistemi:** Süre bazlı randevu çakışma algoritması, çalışma saati/müsaitlik doğrulaması ve durum yaşam döngüsü (`Pending`, `Approved`, `Rejected`, `Completed`, `Cancelled`).
6. **REST API ve DTO Katmanı:** Dış istemciler için standartlaştırılmış JSON uç noktaları.
7. **MCP Sunucusu:** Yapay zekâ istemcilerinin aynı iş kuralları ve kullanıcı yetki sınırları içinde güvenli araç çağrıları yapabilmesi.
8. **Yönetim Paneli ve Arayüz:** Klinik yönetimi, kullanıcı/rol ekranları ve Bootstrap 5 tabanlı kullanıcı arayüzü.

## Ekip Görev Dağılımı

### Geliştirici A — Altyapı, Backend, API & MCP (`backend` dalı)
- Ana sistem mimarisi, GitHub ve ortak proje altyapısı
- Veritabanı modelleri ve EF Core migration yönetimi
- ASP.NET Core Identity ve rol bazlı yetkilendirme
- Randevu sistemi ve randevu çakışma algoritması
- REST API ve DTO katmanı
- MCP sunucusu entegrasyonu
- Güvenlik ve entegrasyon testleri

### Geliştirici B — Klinik Modülleri, Hasta Takip & Arayüz (`clinic` dalı)
- Klinik ve çalışma saati yönetimi
- Hizmet ve ücret yönetimi
- Veteriner, uzmanlık ve müsaitlik yönetimi
- Evcil hayvan yönetimi, aşı kayıtları ve muayene notları
- Admin paneli ve genel arayüz tasarımı
- Kendi modüllerinin fonksiyonel testleri

## REST API Dokümantasyonu

Tüm REST API uç noktaları `/api/` öneki altında konumlanır, doğrudan Entity yerine DTO döndürür, ortak servis katmanını (`IAppointmentService`, `IVeterinarianQueryService`, `IVaccinationQueryService`, `IReportService`) kullanır ve hata durumlarında RFC 7807 `ProblemDetails` üretir.

> **OpenAPI (Yalnızca Development):** .NET 10 resmî `Microsoft.AspNetCore.OpenApi` (`10.0.16`) paketi ile geliştirme ortamında `/openapi/v1.json` şeması yayınlanır; `Production` ortamında güvenlik gereği kapalıdır.

### Uç Nokta Özeti

| HTTP | Uç Nokta | Parametreler | Yetki | Açıklama |
|---|---|---|---|---|
| `GET` | `/api/veterinarians` | `serviceId`, `specialtyId`, `clinicId`, `page`, `pageSize` | Herkese Açık | Aktif veterinerleri uzmanlık ve hizmetleriyle LINQ üzerinden filtreler |
| `GET` | `/api/appointments/availability` | `serviceId` (zorunlu), `date` (`YYYY-MM-DD`, zorunlu), `veterinarianId` | Herkese Açık | Ortak `IAppointmentService` ile 15 dk adımlı uygun randevu saatlerini döndürür |
| `GET` | `/api/pets/{petId}/vaccinations` | `page`, `pageSize` | Oturum + Sahiplik / Klinik Personeli | Evcil hayvanın tarihe göre sıralı aşı geçmişi |
| `GET` | `/api/pets/{petId}/vaccinations/upcoming` | `days` (`1–365`, varsayılan `30`) | Oturum + Sahiplik / Klinik Personeli | Belirtilen gün aralığında yaklaşan aşıları LINQ ile filtreler |
| `GET` | `/api/appointments` | `status`, `fromDate`, `toDate`, `petId`, `veterinarianId`, `page`, `pageSize` | Oturum (Rol Kapsamlı) | Admin tümünü, Veteriner kendi randevularını, Üye kendi hayvanlarının randevularını listeler |
| `GET` | `/api/appointments/{id}` | — | Oturum + Sahiplik / Yetki | Tekil randevunun güvenli DTO detayı |
| `POST` | `/api/appointments` | JSON Gövde + `X-CSRF-TOKEN` | Üye (kendi hayvanı) / Admin | Yeni randevu oluşturur (`201 Created` + `Location` başlığı) |
| `GET` | `/api/reports/services` | `fromDate`, `toDate` | **Yalnızca Admin** | Hizmet bazlı randevu sayısı ve tamamlanan hizmet ücret snapshot toplamı |
| `GET` | `/api/antiforgery/token` | — | Oturum | Cookie tabanlı `POST` istekleri için `X-CSRF-TOKEN` üretir |

### Örnek JSON İstek ve Cevapları

**1) Randevu Oluşturma (`POST /api/appointments`) — İstek:**

```json
{
  "petId": 1,
  "veterinarianId": 2,
  "serviceId": 1,
  "startTimeUtc": "2026-12-07T07:00:00Z",
  "ownerNotes": "Yıllık genel kontrol"
}
```

**Başarılı Yanıt (`201 Created`, `Location: /api/appointments/12`):**

```json
{
  "id": 12,
  "petId": 1,
  "petName": "Boncuk",
  "petSpecies": "Kedi",
  "ownerName": "Ayşe Yılmaz",
  "veterinarianId": 2,
  "veterinarianName": "Dr. Mehmet Kaya",
  "veterinarianTitle": "Uzm. Vet. Hek.",
  "clinicId": 1,
  "clinicName": "Sakarya Merkez Veteriner Kliniği",
  "timeZoneId": "Europe/Istanbul",
  "serviceId": 1,
  "serviceName": "Genel Muayene",
  "startTimeUtc": "2026-12-07T07:00:00Z",
  "endTimeUtc": "2026-12-07T07:30:00Z",
  "startTimeLocal": "2026-12-07T10:00:00",
  "endTimeLocal": "2026-12-07T10:30:00",
  "serviceDurationMinutesSnapshot": 30,
  "servicePriceSnapshot": 650.00,
  "status": "Pending",
  "ownerNotes": "Yıllık genel kontrol"
}
```

**2) Hizmet Raporu (`GET /api/reports/services`, Admin) — Örnek Yanıt (`200 OK`):**

```json
{
  "fromDate": "2026-12-01",
  "toDate": "2026-12-31",
  "valuationNote": "Sistemde ödeme tahsilat modülü bulunmadığından tutarlar tahsil edilmiş gelir değil, tamamlanan randevuların kayıt anındaki hizmet ücreti (ServicePriceSnapshot) toplamıdır.",
  "totalAppointmentsCount": 14,
  "totalCompletedAppointmentsCount": 9,
  "totalCompletedServicesFee": 6850.50,
  "services": [
    {
      "serviceId": 1,
      "serviceName": "Genel Muayene",
      "clinicName": "Sakarya Merkez Veteriner Kliniği",
      "totalAppointmentsCount": 10,
      "completedAppointmentsCount": 7,
      "completedServicesFeeTotal": 4550.50
    }
  ]
}
```

### HTTP Durum Kodları (`ProblemDetails`)

| Kod | Anlamı |
|---|---|
| `200 OK` | Başarılı sorgu |
| `201 Created` | Yeni randevu oluşturuldu (`Location` başlığı ile) |
| `400 Bad Request` | Geçersiz parametre, doğrulama hatası veya eksik `X-CSRF-TOKEN` |
| `401 Unauthorized` | Oturum yok veya hesap pasifleştirilmiş (HTML yönlendirmesi yapılmaz) |
| `403 Forbidden` | Rol yetkisi yetersiz veya başka kullanıcıya ait kaynak (IDOR engeli) |
| `404 Not Found` | Kaynak bulunamadı |
| `409 Conflict` | Veteriner/hayvan zaman çakışması veya geçersiz durum geçişi |
| `500 Internal Server Error` | Beklenmeyen sunucu hatası (stack trace veya SQL detayı döndürülmez) |

### Yerel API Testi ve Ödev Ekran Görüntüsü Alma

1. Uygulamayı yerel geliştirme ortamında başlatın: `dotnet run --project src/VetConnect.Web`
2. OpenAPI şemasını tarayıcıdan veya istemciden doğrulayın: `GET https://localhost:<port>/openapi/v1.json`
3. Cookie tabanlı korumalı uç noktaları `curl`, PowerShell `Invoke-WebRequest -WebSession`, Postman veya Bruno ile test edin:
   - Önce `/Account/Login` üzerinden oturum çerezi alın (tarayıcı veya cookie jar ile).
   - Yazma işlemi (`POST /api/appointments`) öncesinde `GET /api/antiforgery/token` çağrısından dönen `token` değerini `X-CSRF-TOKEN` başlığına ekleyerek istek gönderin.
4. Teslim raporu için ekran görüntüsü alınacak önerilen kanıtlar: `GET /openapi/v1.json`, `GET /api/veterinarians?serviceId=...`, `GET /api/appointments/availability`, `POST /api/appointments` (`201 Created` ve çakışmada `409 Conflict`), `GET /api/pets/{petId}/vaccinations/upcoming`, anonim `401` / yetkisiz `403` `ProblemDetails` ve Admin `GET /api/reports/services`.

## MCP Sunucusu Dokümantasyonu

VetConnect, yapay zekâ istemcilerinin (ör. MCP Inspector ve MCP uyumlu asistanlar) aynı iş kuralları ve aynı yetkilendirme sınırları içinde güvenli biçimde çalışabilmesi için resmî **Model Context Protocol (MCP)** C# SDK (`ModelContextProtocol.AspNetCore 2.4.0`, `.NET 10 LTS`) ile bütünleşik bir MCP sunucusu sunar.

### Mimari ve Ortak Servis Katmanı

MVC ekranları, REST API controller'ları ve MCP araçları kendi iş kuralını tekrar yazmaz; tamamı aynı ortak servisleri ve aynı SQLite veritabanını kullanır (MCP araçları dahili HTTP isteği yapmaz, doğrudan DI üzerinden ortak servisleri çağırır):

```mermaid
flowchart LR
    MVC["ASP.NET Core MVC\n(/Appointments/*)"] --> APP["Ortak Servis Katmanı\nIAppointmentService\nIVaccinationQueryService\nIResourceOwnershipService"]
    API["REST API\n(/api/*)"] --> APP
    MCP["MCP Sunucusu\n(POST /mcp — Streamable HTTP)"] --> APP
    APP --> DB[("SQLite + EF Core\nBEGIN IMMEDIATE Kilidi")]
```

### Uç Nokta, Transport ve Kimlik Doğrulama

| Özellik | Değer |
|---|---|
| **SDK Paketi** | `ModelContextProtocol.AspNetCore` (`2.4.0`) |
| **Transport & Uç Nokta** | Streamable HTTP — `POST /mcp` (`HttpServerSessionMode.Stateless`) |
| **Protokol Uyumluluğu** | `GET /mcp` ve `DELETE /mcp` için kimlik doğrulamalı `405 Method Not Allowed` (`Allow: POST`) |
| **Kimlik Doğrulama** | ASP.NET Core Identity oturum çerezi (`RequireAuthorization()`), anonim istekte `401 application/problem+json` (HTML Login yönlendirmesi yapılmaz) |
| **Aktif Hesap Kontrolü** | `OnValidatePrincipal` her MCP çağrısında `SecurityStamp` ve `IsActive` alanını doğrular; pasifleştirilen hesap bir sonraki çağrıda anında `401` alır |
| **Host & Origin Koruması** | `McpOriginValidationMiddleware` önce `Host` başlığını (loopback veya `Mcp:AllowedHosts` — wildcard `*` kabul edilmez) doğrulayarak DNS rebinding saldırılarını, ardından `Origin` başlığını (`same-origin` veya `Mcp:AllowedOrigins`) doğrulayarak CSRF isteklerini `403 application/problem+json` ile reddeder |

> **Üretim (Production) ve Yetkilendirme Sınırı Notu:** Ders ve yerel geliştirme ortamında mevcut ASP.NET Core Identity oturum çerezi + Stateless HTTP + Host/Origin doğrulaması ek bir kimlik mimarisi karmaşıklığı olmadan kullanıcı bazlı izolasyon sağlar; ancak bu yöntem **tam standart uzak MCP yetkilendirmesi değildir**. Çok kiracılı veya herkese açık uzak üretim (remote MCP) kurulumlarında, MCP Authorization spesifikasyonu doğrultusunda **OAuth 2.1 + Protected Resource Metadata (RFC 9728)** akışına geçilmesi gereklidir. Ayrıca `randevu_olustur` açıklamasındaki kullanıcı onayı uyarısı ve `readOnlyHint: false` işareti MCP istemcisine yönelik danışman (advisory) bir bilgidir; tek başına zorunlu sunucu onay mekanizması yerine geçmez (sunucu güvenliği kimlik doğrulama, sahiplik ve iş kurallarıyla sağlanır).

### Tanımlı MCP Araçları

| Araç Adı | Tür & Annotations | Giriş Parametreleri | Davranış ve Güvenlik Kuralları |
|---|---|---|---|
| `uygun_saatler` | Salt okunur (`readOnlyHint: true`, `idempotentHint: true`) | `hizmetId` (zorunlu), `tarih` (`YYYY-MM-DD`, zorunlu), `veterinerId` (isteğe bağlı) | Ortak `IAppointmentService.GetAvailableSlotsAsync` ile boş slotları ve hizmet süresini döner. Geçmiş tarih/geçersiz hizmette hata verir; başka müşterilerin randevularını sızdırmaz. |
| `asi_takvimi` | Salt okunur (`readOnlyHint: true`, `idempotentHint: true`) | `hayvanAdi` (veya `hayvanId`), `yaklasanGunSayisi` (`1–365`, varsayılan `30`) | Yalnızca oturum açmış kullanıcının erişmeye yetkili olduğu hayvanlarda arama yapar. Aynı isimde birden fazla yetkili hayvan varsa otomatik seçim yapmaz, `MultipleMatches` listesi döner. Başka kullanıcının hayvan adı veya ID'si tahmin edildiğinde veri sızdırmaz. |
| `randevu_olustur` | **Veri değiştiren** (`readOnlyHint: false`, `idempotentHint: false`, kullanıcı onayı gerektirir) | `hayvanId`, `hizmetId`, `veterinerId`, `baslangicZamani` (ISO-8601 UTC veya `YYYY-MM-DDTHH:mm`), `notlar` (isteğe bağlı) | Kimliği yalnızca `HttpContext.User`'dan alır; istemciden gelen `userId`/fiyat/süre/durum alanlarını kabul etmez. Ortak `IAppointmentService.CreateAppointmentAsync` ile her zaman `Pending` durumunda randevu oluşturur; çakışma ve mükerrer kayıtları reddeder. |

### Örnek MCP Araç Çıktıları (Gerçek `@modelcontextprotocol/inspector` CLI Yanıtları)

**1) `asi_takvimi` (Yetkili Hayvan — `Boncuk`):**

```json
{
  "basarili": true,
  "hayvanId": 1,
  "evcilHayvanAdi": "Boncuk",
  "yaklasanGunAraligi": 30,
  "asiGecmisi": [
    {
      "asiAdi": "Kuduz Asisi",
      "uygulamaTarihi": "2026-06-05",
      "sonrakiDozTarihi": "2026-12-14",
      "durum": "Yaklaşıyor",
      "uygulayanVeteriner": "Dr. Selin Kaya"
    }
  ],
  "yaklasanAsilar": [
    {
      "asiAdi": "Kuduz Asisi",
      "uygulamaTarihi": "2026-06-05",
      "sonrakiDozTarihi": "2026-12-14",
      "kalanGun": 11,
      "durum": "Yaklaşıyor"
    }
  ]
}
```

**2) `randevu_olustur` (Başarılı Oluşturma):**

```json
{
  "basarili": true,
  "randevuId": 1,
  "tarihSaatYerel": "2026-12-05 10:00",
  "bitisSaatYerel": "10:30",
  "baslangicUtc": "2026-12-05T07:00:00Z",
  "bitisUtc": "2026-12-05T07:30:00Z",
  "saatDilimi": "Europe/Istanbul",
  "evcilHayvan": "Boncuk",
  "veteriner": "Uzm. Vet. Hek. Dr. Selin Kaya",
  "klinik": "Sakarya Merkez Veteriner Klinigi",
  "hizmet": "Genel Muayene",
  "sureDakika": 30,
  "ucret": 500.0,
  "durum": "Pending"
}
```

**3) `randevu_olustur` (Aynı Saate Mükerrer Deneme — `isError: true`):**

```json
{
  "basarili": false,
  "hataKodu": "Conflict",
  "mesaj": "Seçilen veteriner hekimin bu zaman aralığında başka bir aktif randevusu bulunmaktadır."
}
```

### MCP Inspector ile Yerel Test Adımları

1. VetConnect uygulamasını geliştirme ortamında başlatın:
   ```bash
   dotnet run --project src/VetConnect.Web
   ```
2. Tarayıcıdan `/Account/Login` veya `/Account/Register` üzerinden giriş yapıp oturum çerezini (`.AspNetCore.Identity.Application=<değer>`) alın.
3. **Etkileşimli MCP Inspector Arayüzü** ile bağlanmak için (`appsettings.Development.json` içinde `http://localhost:6274` ve `http://127.0.0.1:6274` varsayılan olarak izinli tanımlanmıştır):
   ```bash
   npx @modelcontextprotocol/inspector
   ```
   - Transport: **Streamable HTTP**
   - URL: `http://127.0.0.1:<port>/mcp`
   - Custom Headers: `Cookie: .AspNetCore.Identity.Application=<oturum-cerezi>`
4. **Komut Satırı (CLI) Doğrulama Örnekleri:**
   ```bash
   npx @modelcontextprotocol/inspector --cli http://127.0.0.1:<port>/mcp --transport http --method tools/list --header "Cookie: .AspNetCore.Identity.Application=<oturum-cerezi>"
   npx @modelcontextprotocol/inspector --cli http://127.0.0.1:<port>/mcp --transport http --method tools/call --tool-name uygun_saatler --tool-arg hizmetId=1 --tool-arg tarih=2026-12-07 --header "Cookie: .AspNetCore.Identity.Application=<oturum-cerezi>"
   npx @modelcontextprotocol/inspector --cli http://127.0.0.1:<port>/mcp --transport http --method tools/call --tool-name asi_takvimi --tool-arg hayvanAdi=Boncuk --header "Cookie: .AspNetCore.Identity.Application=<oturum-cerezi>"
   npx @modelcontextprotocol/inspector --cli http://127.0.0.1:<port>/mcp --transport http --method tools/call --tool-name randevu_olustur --tool-arg hayvanId=1 --tool-arg hizmetId=1 --tool-arg veterinerId=1 --tool-arg baslangicZamani=2026-12-07T10:00 --tool-arg "notlar=MCP test randevusu" --header "Cookie: .AspNetCore.Identity.Application=<oturum-cerezi>"
   ```
5. **Teslim Raporu Ekran Görüntüsü Yer Tutucusu / Kontrol Listesi:**
   - `[Ekran Görüntüsü 1 — eklenecek]:` MCP Inspector `Tools` sekmesinde `uygun_saatler`, `asi_takvimi` ve `randevu_olustur` araçlarının keşfi
   - `[Ekran Görüntüsü 2 — eklenecek]:` `uygun_saatler` ve `asi_takvimi` başarılı çağrı çıktıları
   - `[Ekran Görüntüsü 3 — eklenecek]:` `randevu_olustur` çağrısının ardından aynı randevunun MVC `/Appointments/Details/{id}` ekranında `Onay Bekliyor` durumunda görünmesi
   - **Güvenlik Hatırlatması:** Ekran görüntüsü almadan önce özel başlık (Header) alanındaki `.AspNetCore.Identity.Application` oturum çerezini ve varsa parolaları mutlaka gizleyin/maskeleyin.

## Teknik Dokümantasyon ve Kurallar

- **Ortak Geliştirme Sözleşmesi:** [`docs/DEVELOPMENT_CONTRACT.md`](docs/DEVELOPMENT_CONTRACT.md)
- **AI Ajan ve Mühendislik Standartları:** [`AGENTS.md`](AGENTS.md)

## Hızlı Başlangıç ve Yerel Kurulum

### 1. Kurulum, Migration ve Test

```bash
git clone https://github.com/AlperenCebi/VetConnect.git
cd VetConnect
dotnet tool restore
dotnet restore VetConnect.slnx
dotnet tool run dotnet-ef database update --project src/VetConnect.Web --startup-project src/VetConnect.Web
dotnet build VetConnect.slnx
dotnet test VetConnect.slnx
```

### 2. Yerel Demo Yönetici Hesabı (Yalnızca Development — Git'e Yazılmaz)

Demo yönetici hesabı `Production` ortamında kesin olarak kapalıdır. Yerel geliştirme ve sunum sırasında etkinleştirmek için:

```bash
dotnet user-secrets init --project src/VetConnect.Web
dotnet user-secrets set "DemoAdmin:Enabled" "true" --project src/VetConnect.Web
dotnet user-secrets set "DemoAdmin:Email" "<ogrenci-numarasi>@sakarya.edu.tr" --project src/VetConnect.Web
dotnet user-secrets set "DemoAdmin:Password" "<yerel-demo-parolasi>" --project src/VetConnect.Web
```

### 3. Uygulamayı Çalıştırma

```bash
dotnet run --project src/VetConnect.Web
```

İlk açılışta `IdentitySeedService` sistem rollerini (`Admin`, `Veterinarian`, `Member`) ve `ClinicSeedService` başlangıç klinik profili ile haftalık çalışma saatlerini idempotent olarak oluşturur.

## Ekran Görüntüsü Alma ve SABİS Teslim Rehberi

Nihai arayüz tüm modüller birleştirildikten sonra son hâlini alacağı için, teslim ekran görüntülerini izole bir yerel demo veritabanı (`dotnet run --project src/VetConnect.Web`) üzerinden aşağıdaki sırayla almanız önerilir (**parola, token, oturum çerezi ve gerçek kişisel bilgileri maskeleyerek**):

1. **Ana Sayfa (`GET /`)** — Genel yerleşim, responsive tasarım ve rol bazlı menü yapısı.
2. **Kayıt ve Giriş (`GET /Account/Register`, `GET /Account/Login`)** — İstemci/sunucu doğrulama mesajları ve yetkisiz erişim (`/Account/AccessDenied`).
3. **Klinik Bilgileri ve Çalışma Saatleri (`GET /Clinic`, Admin `GET /Clinic/Edit`, `GET /Clinic/WorkingHours`)**.
4. **Hizmet ve Uzmanlık Yönetimi (`GET /Service`, `GET /Specialty`)** — Admin CRUD ve pasifleştirme görünümü.
5. **Veteriner Yönetimi, Eşleştirmeler ve Müsaitlik (`GET /Veterinarian`, `GET /Veterinarian/Services/{id}`, `GET /VeterinarianAvailability`)** — Profil, uzmanlık/hizmet ataması ve haftalık vardiya yönetimi.
6. **Evcil Hayvan ve Aşı Kayıtları (`GET /Pet`, `GET /Pet/Details/{id}`, `GET /Vaccination`, `GET /Vaccination/Upcoming`)** — Sahiplik izolasyonu, aşı geçmişi ve 30 günlük yaklaşan aşı filtresi.
7. **Randevu Oluşturma ve Onaylama (`GET /Appointments/Create`, `GET /Appointments/Details/{id}`)** — Uygun saatler, çakışma engeli ve veteriner/Admin onayı.
8. **Muayene Notları ve Merkezi Admin Paneli** — Geliştirici B modülleri `main` dalına entegre edildikten sonra eklenecek.
9. **REST API ve LINQ Kanıtları** — `GET /openapi/v1.json`, `GET /api/veterinarians`, `GET /api/appointments/availability`, `POST /api/appointments` (`201`/`409`), `GET /api/pets/{id}/vaccinations/upcoming` ve Admin `GET /api/reports/services`.
10. **MCP Inspector (`npx @modelcontextprotocol/inspector`)** — `Tools` sekmesinde 3 aracın keşfi (`uygun_saatler`, `asi_takvimi`, `randevu_olustur`) ve her üç aracın gerçek çağrı çıktısı (oturum çerezi maskelenmiş).

### SABİS Teslim Kontrol Listesi

- [ ] `README.md` içindeki `[Ders Grubu / Şube]`, `[Öğrenci 1/2 Ad Soyad & Numara]` ve `[GitHub Kullanıcı Adı]` alanları gerçek bilgilerle dolduruldu.
- [ ] Kalan Muayene Notları ve Merkezi Admin Paneli modülleri `main` dalında birleştirildi ve tüm otomatik testler (`0` hata, `0` uyarı) geçti.
- [x] En az 20 commit ve en az 10 farklı günde geliştirme şartı gerçek Git geçmişiyle sağlandı.
- [ ] Gizli bilgi/çerez/parola içermeyen gerçek ekran görüntüleri ve proje raporu SABİS teslim paketine (`bin/`, `obj/`, geçici `.db` ve yerel sırlar hariç tutularak) eklendi.

## Otomatik Test Sonuçları

- **Mevcut Durum (`dotnet test VetConnect.slnx`):** **114 / 114 geçti** (`0` hata, `0` uyarı, `0` bilinen NuGet güvenlik açığı).
- **Kapsam:** Veritabanı şema/kısıt/migration testleri, Identity üyelik/lockout/aktif oturum/CSRF testleri, rol ve IDOR kaynak sahipliği matrisi, randevu/hayvan/aşı çakışma + deterministik/10 turlu SQLite `BEGIN IMMEDIATE` eş zamanlılık ve TOCTOU testleri, REST API + LINQ raporlama + OpenAPI testleri, gerçek `McpClient` + DNS rebinding Host/Origin testleri, 10 adımlı katmanlar arası bütünleşik test, Klinik/Çalışma Saatleri/Hizmet/Uzmanlık/Veteriner/Eşleştirme/Müsaitlik/Evcil Hayvan/Aşı fonksiyonel ve yetkilendirme testleri.

## Geliştirme Durumu

- [x] Proje deposu oluşturuldu ve başlangıç dokümantasyonu hazırlandı.
- [x] Ortak ASP.NET Core MVC (.NET 10), Identity temel altyapısı, 12 Entity, EF Core + SQLite şeması, ilk migration ve otomatik testler doğrulandı.
- [x] ASP.NET Core Identity üyelik (kayıt/giriş/POST çıkış/AccessDenied), idempotent rol/demo-admin tohumlama, Admin-özel veteriner hesabı servisi ve merkezi kaynak sahipliği (IDOR önleme) altyapısı tamamlandı.
- [x] Ortak randevu yönetim motoru (`IAppointmentService`), çakışma algoritması, 15 dk adımlı uygun saat hesaplama, SQLite `BEGIN IMMEDIATE` eş zamanlılık kilidi, durum geçişleri ve MVC randevu ekranları tamamlandı.
- [x] REST API uç noktaları (`/api/veterinarians`, `/api/appointments/*`, `/api/pets/{petId}/vaccinations/*`, `/api/reports/services`), DTO sözleşmeleri, LINQ raporlama, CSRF + ProblemDetails ve Development-only OpenAPI desteği tamamlandı.
- [x] MCP sunucusu entegrasyonu (`ModelContextProtocol.AspNetCore 2.4.0`, Streamable HTTP `/mcp`, kimlik doğrulama + Host/Origin koruması, `uygun_saatler`, `asi_takvimi`, `randevu_olustur` araçları ve `@modelcontextprotocol/inspector` doğrulaması) tamamlandı.
- [x] Klinik bilgileri, haftalık çalışma saatleri, başlangıç klinik tohumlama, hizmet CRUD/pasifleştirme ve uzmanlık alanı CRUD modülleri `main` dalına entegre edildi (PR #1).
- [x] Veteriner profil yönetimi, hizmet/uzmanlık eşleştirmeleri ve veteriner müsaitlik yönetimi `main` dalına entegre edildi (PR #3).
- [x] `.NET 10.0.16` güvenlik güncellemeleri (`CVE-2026-136581` / `CVE-2026-133289`), `SqliteWriteTransactionHelper` kilit dayanıklılığı ve `ClinicService.UpdateWorkingHours` kilit koruması tamamlandı (PR #4, PR #5).
- [x] Evcil hayvan yönetimi ve aşı kayıtları CRUD modülleri (doğum tarihi çapraz doğrulaması, 30 günlük yaklaşan aşı filtresi ve rol/sahiplik kontrolleri) `main` dalına entegre edildi (PR #6).
- [x] Hayvan pasifleştirme–randevu oluşturma TOCTOU düzeltmesi, Pet/Vaccination `BEGIN IMMEDIATE` hizalaması, `Scenario7`/`Scenario8` (10/10 tekrar) testleri ve istemci doğrulama betikleri `main` dalına entegre edildi (PR #7).
- [ ] Muayene notları ve merkezi admin paneli (Geliştirici B — devam ediyor).
- [ ] Nihai tam sistem entegrasyon testi, ekran görüntüleri ve SABİS teslim paketi.
