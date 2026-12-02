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
| **Hedef Tamamlanma / Resmî Teslim** | 10 Aralık 2026 / 18 Aralık 2026 |

## Projenin Amacı

VetConnect; veteriner kliniklerinin çalışma saatlerini, sundukları hizmetleri, veteriner hekimlerin uzmanlık ve müsaitlik takvimlerini, evcil hayvanların aşı geçmişlerini, randevu süreçlerini ve muayene kayıtlarını güvenli ve tutarlı bir biçimde yönetmeyi amaçlar.

Aynı iş kuralları (özellikle randevu çakışma kontrolü ve veri sahipliği doğrulaması) ortak uygulama servisleri üzerinden hem web arayüzüne, hem REST API uç noktalarına hem de MCP araçlarına sunulacaktır.

## Teknoloji Seti

- **Framework & Dil:** ASP.NET Core MVC (.NET 10 LTS), C#
- **Veri Erişimi & Veritabanı:** Entity Framework Core (`10.0.15`, Code First, Migrations, LINQ), SQLite
- **Kimlik Doğrulama & Yetkilendirme:** ASP.NET Core Identity (`10.0.15`, rol bazlı yetkilendirme: `Admin`, `Veterinarian`, `Member`)
- **MCP Entegrasyonu (Planlanan):** `ModelContextProtocol.AspNetCore`, MCP Inspector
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

> **OpenAPI (Yalnızca Development):** .NET 10 resmî `Microsoft.AspNetCore.OpenApi` (`10.0.15`) paketi ile geliştirme ortamında `/openapi/v1.json` şeması yayınlanır; `Production` ortamında güvenlik gereği kapalıdır.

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

## Teknik Dokümantasyon ve Kurallar

- **Ortak Geliştirme Sözleşmesi:** [`docs/DEVELOPMENT_CONTRACT.md`](docs/DEVELOPMENT_CONTRACT.md)
- **AI Ajan ve Mühendislik Standartları:** [`AGENTS.md`](AGENTS.md)

## Hızlı Başlangıç

```bash
git clone https://github.com/AlperenCebi/VetConnect.git
cd VetConnect
dotnet tool restore
dotnet restore VetConnect.slnx
dotnet build VetConnect.slnx
dotnet test VetConnect.slnx
```

## Geliştirme Durumu

- [x] Proje deposu oluşturuldu ve başlangıç dokümantasyonu hazırlandı.
- [x] Ortak ASP.NET Core MVC (.NET 10), Identity temel altyapısı, 12 Entity, EF Core + SQLite şeması, ilk migration ve otomatik testler doğrulandı.
- [x] ASP.NET Core Identity üyelik (kayıt/giriş/POST çıkış/AccessDenied), idempotent rol/demo-admin tohumlama, Admin-özel veteriner hesabı servisi ve merkezi kaynak sahipliği (IDOR önleme) altyapısı tamamlandı.
- [x] Ortak randevu yönetim motoru (`IAppointmentService`), çakışma algoritması, 15 dk adımlı uygun saat hesaplama, SQLite `BEGIN IMMEDIATE` eş zamanlılık kilidi, durum geçişleri ve MVC randevu ekranları tamamlandı.
- [x] REST API uç noktaları (`/api/veterinarians`, `/api/appointments/*`, `/api/pets/{petId}/vaccinations/*`, `/api/reports/services`), DTO sözleşmeleri, LINQ raporlama, CSRF + ProblemDetails ve Development-only OpenAPI desteği tamamlandı.
- [ ] Klinik, hizmet, veteriner, evcil hayvan, aşı ve muayene modülleri.
- [ ] MCP sunucusu entegrasyonu.
- [ ] Kapsamlı güvenlik, fonksiyonel ve entegrasyon testleri.
