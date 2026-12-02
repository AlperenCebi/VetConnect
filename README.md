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
- [ ] Klinik, hizmet, veteriner, evcil hayvan, aşı ve muayene modülleri.
- [ ] REST API ve MCP sunucusu entegrasyonu.
- [ ] Kapsamlı güvenlik, fonksiyonel ve entegrasyon testleri.
