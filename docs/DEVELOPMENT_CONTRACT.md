# VetConnect — Ortak Geliştirme Sözleşmesi (`DEVELOPMENT_CONTRACT.md`)

Bu belge, **Geliştirici A (Backend & Altyapı)** ile **Geliştirici B (Klinik, Hasta Takip & Arayüz)** ekiplerinin ve yardımcı AI ajanlarının birbirini beklemeden, çakışmadan ve aynı mimari kurallara uyarak geliştirme yapabilmesi için hazırlanmış birincil teknik referanstır.

> **Senkronizasyon Kuralı:** Bu belgede yer alan tüm varlıklar, özellik adları, veri tipleri, kısıtlar, roller ve kimlik/yetkilendirme servis sözleşmeleri `src/VetConnect.Web` içerisindeki mevcut kod ve EF Core migration (`InitialSchema`) ile **birebir uyumludur**. Henüz uygulanmamış planlanan bileşenler her bölümde açıkça **`[Planlanan]`** etiketiyle belirtilmiştir.

---

## 1. Proje Klasör Yapısı

### Mevcut Yapı (Görev 05 itibarıyla doğrulanmış)

```text
VetConnect/
├── dotnet-tools.json                    # Yerel dotnet-ef (10.0.15) araç bildirimi
├── VetConnect.slnx                      # .NET 10 çözüm dosyası
├── AGENTS.md                            # Ortak AI ajan ve ekip mühendislik kuralları
├── README.md                            # Proje özeti, REST API + MCP rehberi ve ER diyagramı
├── .gitignore                           # Build, SQLite .db ve gizli dosya kuralları
├── docs/
│   └── DEVELOPMENT_CONTRACT.md          # Bu teknik sözleşme
├── src/
│   └── VetConnect.Web/
│       ├── Controllers/
│       │   ├── Api/                     # REST API denetleyicileri (/api/veterinarians, /api/appointments, /api/pets/.../vaccinations, /api/reports, /api/antiforgery)
│       │   ├── AccountController.cs     # Kayıt (yalnızca Üye), giriş, POST çıkış ve AccessDenied
│       │   ├── AppointmentsController.cs # Randevu CRUD, uygun saat yardımcısı ve durum geçiş ekranları
│       │   └── HomeController.cs        # Geçici ana sayfa ve hata denetleyicisi
│       ├── DTOs/                        # REST API ve MCP güvenli Request/Response DTO sözleşmeleri
│       ├── Data/
│       │   ├── ApplicationDbContext.cs  # Identity + VetConnect EF Core DbContext
│       │   ├── Configurations/          # Fluent API tablo, indeks ve CHECK tanımları
│       │   └── Migrations/              # EF Core Code First migration dosyaları
│       ├── Mcp/                         # ModelContextProtocol.AspNetCore (2.4.0) Streamable HTTP MCP katmanı
│       │   ├── McpOptions.cs            # İzinli Host ve Origin yapılandırma modeli (Mcp:AllowedHosts / AllowedOrigins)
│       │   ├── McpOriginValidationMiddleware.cs # Host (DNS rebinding) ve Origin (CSRF) doğrulaması
│       │   ├── McpToolResults.cs        # MCP araçları için tutarlı JSON ve hata zarfı yardımcıları
│       │   ├── AppointmentMcpTools.cs   # uygun_saatler ve randevu_olustur MCP araçları
│       │   └── VaccinationMcpTools.cs   # asi_takvimi MCP aracı (sahiplik ve MultipleMatches korumalı)
│       ├── Models/
│       │   ├── Entities/                # 12 ortak alan varlığı (Entity)
│       │   ├── Enums/                   # AppointmentStatus enum'ı
│       │   └── ErrorViewModel.cs
│       ├── Security/
│       │   ├── AppRoles.cs              # Merkezi rol sabitleri ve Türkçe etiketler
│       │   ├── AppPolicies.cs           # Merkezi yetkilendirme politika adları
│       │   ├── DemoAdminOptions.cs      # Demo yönetici yapılandırma modeli
│       │   └── TurkishIdentityErrorDescriber.cs # Türkçe Identity doğrulama hataları
│       ├── Services/
│       │   ├── ServiceResult.cs         # Ortak servis sonuç/durum kodu modeli
│       │   ├── AppointmentSchedulingOptions.cs # Saat adımı (15 dk) ve SQLite kilitleme/retry ayarları
│       │   ├── AppointmentModels.cs     # Randevu sorgu, oluşturma, güncelleme ve detay DTO modelleri
│       │   ├── IAppointmentService.cs   # MVC, REST API ve MCP ortak randevu servis sözleşmesi
│       │   ├── AppointmentService.cs    # Çakışma, uygun saat, durum makinesi ve BEGIN IMMEDIATE motoru
│       │   ├── IVeterinarianQueryService.cs / VeterinarianQueryService.cs # LINQ veteriner filtreleme
│       │   ├── IVaccinationQueryService.cs / VaccinationQueryService.cs   # Sahiplik korumalı aşı ve yetkili hayvan arama sorguları
│       │   ├── IReportService.cs / ReportService.cs                       # Admin hizmet bazlı LINQ raporu
│       │   ├── IIdentitySeedService.cs / IdentitySeedService.cs
│       │   ├── IVeterinarianAccountService.cs / VeterinarianAccountService.cs
│       │   └── IResourceOwnershipService.cs / ResourceOwnershipService.cs
│       ├── ViewModels/
│       │   ├── Account/                 # RegisterViewModel, LoginViewModel
│       │   └── Appointments/            # Create/Edit/Index/Reason ViewModel sınıfları
│       ├── Views/                       # Razor görünümleri (Home, Account, Appointments, Shared)
│       ├── wwwroot/                     # Statik varlıklar (CSS, JS, Bootstrap, jQuery)
│       ├── appsettings.json             # Temel ayarlar (gizli bilgi içermez)
│       ├── appsettings.Development.json # Yerel geliştirme ayarları (MCP Inspector localhost:6274 izni)
│       ├── Program.cs                   # DI, SQLite, Identity, API/MCP 401/403/405 ProblemDetails, X-CSRF-TOKEN, Dev OpenAPI, Streamable HTTP /mcp
│       └── VetConnect.Web.csproj
└── tests/
    └── VetConnect.Tests/
        ├── TestWebApplicationFactory.cs         # İzole geçici SQLite tabanlı HTTP test fabrikası
        ├── DatabaseModelTests.cs                # Migration, ilişki, Restrict, CHECK ve concurrency testleri
        ├── SecurityFoundationTests.cs           # Rol, politika, Identity DI ve DemoAdmin testleri
        ├── AccountAuthFlowTests.cs              # Kayıt, rol koruma, giriş, lockout, aktif oturum, CSRF çıkış
        ├── IdentitySeedAndDemoAdminTests.cs     # Idempotent seed ve Development/Production demo admin koruması
        ├── VeterinarianAccountServiceTests.cs   # Admin-özel veteriner hesabı oluşturma/bağlama/pasifleştirme
        ├── ResourceOwnershipServiceTests.cs     # Üye, Veteriner ve Admin IDOR/sahiplik matrisi testleri
        ├── AppointmentServiceTests.cs           # Randevu kuralları, çakışma, slot hesabı, durum geçişleri ve yetki
        ├── AppointmentConcurrencyTests.cs       # Ayrı bağlantı/DbContext ile tekrarlı SQLite eş zamanlılık testleri
        ├── AppointmentMvcFlowTests.cs           # MVC randevu CRUD, sahte fiyat/süre manipülasyonu ve CSRF testleri
        ├── RestApiIntegrationTests.cs           # Tüm REST API uçları, DTO güvenliği, LINQ rapor, CSRF ve 401/403/409
        ├── McpServerIntegrationTests.cs         # Gerçek McpClient protokolü, 401/403/405, Host/DNS rebinding, 3 MCP aracı, IDOR, MultipleMatches ve katmanlar arası çakışma
        ├── EndToEndCrossLayerIntegrationTests.cs # Kayıt->Giriş->API->MVC->MCP->Çakışma->Veteriner Onayı->İzolasyon->Pasif Hesap 10 adımlı bütünleşik test
        ├── WebSmokeTests.cs                     # HTTP GET / smoke ve güvenli çerez testleri
        └── VetConnect.Tests.csproj
```

---

## 2. Mimari ve Ortak Servis Kullanım Prensipleri

VetConnect **Modüler Monolit** mimarisiyle tasarlanmıştır:

```text
MVC Controllers       REST API       MCP Tools
       |                 |               |
       +-----------------+---------------+
                         |
              Shared Application Services
                         |
              Business Rules and Models
                         |
               Entity Framework Core
                         |
                       SQLite
```

### Bağlayıcı Kurallar

1. **İş Kuralları Tekrarlanmaz:** Randevu çakışma kontrolü, klinik çalışma saati ve veteriner müsaitlik kontrolü, hizmet süresi/ücret snapshot kopyalaması, veri sahipliği kontrolü (IDOR) ve muayene notu yetki kontrolü yalnızca ortak servis katmanında (`Services/`) uygulanacaktır.
2. **İnce Controller / İnce MCP Tool:** MVC Controller'lar, REST API uç noktaları ve MCP araçları doğrudan karmaşık iş kuralı yazmaz; kullanıcı kimliğini (`ClaimsPrincipal` / `userId` / roller) alıp ortak servislere iletir.
3. **Veritabanı Erişimi:** Basit okuma ve Geliştirici B'nin kendi CRUD modülleri (Klinik, Hizmet, Uzmanlık vb.) `ApplicationDbContext` veya kendi modül servisleri üzerinden çalışabilir; ancak **randevu oluşturma, uygun saat sorgulama, güncelleme, onay/ret/iptal/tamamlama ve güvenli silme** işlemleri yalnızca ortak `IAppointmentService` üzerinden çağrılacaktır.

### Ortak Servis Sözleşmeleri (Mevcut ve Planlanan)

| Servis Arayüzü | Durum | Sorumlu | Amaç |
|---|---|---|---|
| `IIdentitySeedService` | **Uygulandı** | Geliştirici A | Uygulama başlangıcında 3 sistem rolünü ve yalnızca Development'ta etkinleştirilen demo admin hesabını idempotent oluşturma |
| `IVeterinarianAccountService` | **Uygulandı** | Geliştirici A | Yalnızca Admin yetkisiyle veteriner hesabı oluşturma, mevcut kullanıcıyla ilişkilendirme ve geçmişi koruyarak pasifleştirme |
| `IResourceOwnershipService` | **Uygulandı** | Geliştirici A | Hayvan, aşı, randevu, muayene notu ve veteriner müsaitliği için merkezi sahiplik ve IDOR kontrolü |
| `IAppointmentService` | **Uygulandı** | Geliştirici A | Uygun saat hesaplama, randevu CRUD, çakışma kontrolü, `BEGIN IMMEDIATE` eş zamanlılık kilidi, durum geçişleri ve güvenli silme |
| `IVeterinarianQueryService` | **Uygulandı** | Geliştirici A | Aktif veterinerlerin uzmanlık ve hizmet filtreli LINQ sorgulaması (REST API & MCP ortak) |
| `IVaccinationQueryService` | **Uygulandı** | Geliştirici A | Kaynak sahipliği korumalı aşı geçmişi ve yaklaşan aşı LINQ sorgulaması (REST API & MCP ortak) |
| `IReportService` | **Uygulandı** | Geliştirici A | Admin-özel hizmet bazlı randevu ve kesin decimal ücret snapshot toplam raporu |
| Klinik, Hizmet, Veteriner servisleri | `[Planlanan]` | Geliştirici B | Klinik, çalışma saati, hizmet, veteriner CRUD ve müsaitlik yönetimi (`IVeterinarianAccountService` ve `IResourceOwnershipService` ile entegre) |
| Hasta ve Sağlık ekranları | `[Planlanan]` | Geliştirici B | Evcil hayvan, aşı geçmişi ve veteriner muayene notu ekran akışları (`IResourceOwnershipService` ile korumalı) |

#### REST API ve MCP Katmanlarının Tüketeceği Ortak Randevu Metotları

Görev 04 (REST API) ve Görev 05 (MCP) doğrudan aşağıdaki `IAppointmentService` metotlarını çağıracaktır (iş kuralları tekrar yazılmayacaktır):
- `GetAvailableSlotsAsync(AvailableSlotQuery)`
- `CreateAppointmentAsync(ClaimsPrincipal, CreateAppointmentRequest)`
- `GetAppointmentsAsync(ClaimsPrincipal, AppointmentFilter?)`
- `GetAppointmentByIdAsync(ClaimsPrincipal, int)`
- `UpdateAppointmentAsync(ClaimsPrincipal, int, UpdateAppointmentRequest)`
- `ApproveAppointmentAsync(ClaimsPrincipal, int)`
- `RejectAppointmentAsync(ClaimsPrincipal, int, string?)`
- `CancelAppointmentAsync(ClaimsPrincipal, int, string?)`
- `CompleteAppointmentAsync(ClaimsPrincipal, int)`
- `DeleteAppointmentAsync(ClaimsPrincipal, int)`

#### Geliştirici B İçin Servis ve Muayene Modülü Kullanım Kuralları

- **Veteriner Oluşturma / İlişkilendirme (Admin Paneli):** `Veterinarian` tablosuna doğrudan ham kayıt atmak yerine DI'dan `IVeterinarianAccountService` alınarak `CreateVeterinarianAccountAsync(User, request)`, `LinkExistingUserAsVeterinarianAsync(User, request)` ve `DeactivateVeterinarianAccountAsync(User, veterinarianId)` çağrılmalıdır. Böylece Identity kullanıcısı, `Veterinarian` rolü ve `Veterinarian` tablosu tek transaction içinde tutarlı yönetilir.
- **Kaynak Sahipliği ve IDOR Kontrolü:** Evcil hayvan, aşı kaydı, muayene notu ve veteriner müsaitliği controller aksiyonlarında DI'dan `IResourceOwnershipService` alınıp ilgili metot (`CanViewPetAsync`, `CanManagePetAsync`, `CanViewVaccinationRecordsAsync`, `CanRecordVaccinationAsync`, `CanEditExaminationNotesAsync`, `CanManageVeterinarianAvailabilityAsync`) kontrol edilmeli, yetkisiz durumda `Forbid()` dönülmelidir.
- **Muayene Notu Modülü (Geliştirici B):**
  - `ExaminationNotes`, `Diagnosis` ve `TreatmentPlan` alanları yalnızca `IResourceOwnershipService.CanEditExaminationNotesAsync(User, appointmentId) == true` (atanmış aktif veteriner) koşulu sağlandığında güncellenebilir.
  - Muayene notu girişi yalnızca `Approved` veya `Completed` durumundaki randevularda yapılmalıdır (`Pending`, `Rejected`, `Cancelled` randevulara klinik not girilmemelidir).
  - Muayene notu girilmiş veya `Completed` durumuna geçmiş randevular `IAppointmentService.DeleteAppointmentAsync` tarafından fiziksel silmeye karşı otomatik korunur.
  - Muayene kaydı güncellenirken EF Core'un `Appointment.ConcurrencyStamp` damgası otomatik yenilenir; `DbUpdateConcurrencyException` yakalanıp kullanıcıya çakışma uyarısı gösterilmelidir.

---

## 3. Veritabanı Şeması ve Entity Sözleşmesi

Veritabanı sağlayıcısı **SQLite**, ORM **Entity Framework Core 10** (`10.0.15`) ve bağlantı dizesi `Foreign Keys=True` ile yapılandırılmıştır.

### Genel Tasarım Kararları

- **Zaman Dilimi:** Tarih + saat gerektiren tüm alanlar (`StartTimeUtc`, `EndTimeUtc`, `CreatedAtUtc`, `UpdatedAtUtc`) veritabanında **UTC** olarak saklanır. Kliniğin yerel çalışma saatleri (`ClinicWorkingHour`) ve hekim müsaitlikleri (`VeterinarianAvailability`) `TimeOnly` olarak saklanır ve `Clinic.TimeZoneId` (varsayılan: `"Europe/Istanbul"`) üzerinden karşılaştırılır.
- **Para ve Ondalık Değerler:** `Service.Price`, `Appointment.ServicePriceSnapshot` (`decimal(10,2)`) ve `Pet.WeightKg` (`decimal(5,2)`) SQLite'ta hassasiyet kaybını önlemek için EF Core'un varsayılan `TEXT` temsiliyle saklanır; negatif değerler `CAST(... AS REAL) >= 0` CHECK kısıtı ile engellenir.
- **Kayıt Silme Güvenliği:** Kullanıcı silme işlemlerinin ilişkili hayvan, aşı, veteriner veya randevu geçmişini zincirleme yok etmesini önlemek için kritik ilişkilerde `DeleteBehavior.Restrict` tanımlıdır. Hesap/kayıt kapatma senaryolarında `IsActive = false` kullanılmalıdır.

---

### 3.1 `ApplicationUser` (Tablo: `AspNetUsers`)

`IdentityUser` sınıfından türer. Standart Identity kolonlarına ek olarak aşağıdaki alanları içerir:

| Özellik | C# Tipi | Zorunlu | Kısıtlar / Açıklama |
|---|---|---|---|
| `Id` | `string` | Evet (PK) | IdentityUser birincil anahtarı |
| `Email` | `string?` | Uygulamada Zorunlu | `RequireUniqueEmail = true` |
| `FullName` | `string` | Evet | Max 120 karakter |
| `CreatedAtUtc` | `DateTime` | Evet | Varsayılan `DateTime.UtcNow` |
| `IsActive` | `bool` | Evet | Varsayılan `true` (pasifleştirme için) |

**İlişkiler:**
- `1 : 0..1` → `Veterinarian` (`Veterinarian.UserId`, `DeleteBehavior.Restrict`)
- `1 : N` → `Pet` (`Pet.OwnerId`, `DeleteBehavior.Restrict`)

---

### 3.2 `Clinic` (Tablo: `Clinics`)

| Özellik | C# Tipi | Zorunlu | Kısıtlar / Açıklama |
|---|---|---|---|
| `Id` | `int` | Evet (PK) | Otomatik artan |
| `Name` | `string` | Evet | Max 150 |
| `Address` | `string` | Evet | Max 300 |
| `Phone` | `string` | Evet | Max 30 |
| `Email` | `string?` | Hayır | `[EmailAddress]`, Max 150 |
| `Description` | `string?` | Hayır | Max 1000 |
| `TimeZoneId` | `string` | Evet | Max 64, varsayılan `"Europe/Istanbul"` |
| `IsActive` | `bool` | Evet | Varsayılan `true` |

---

### 3.3 `ClinicWorkingHour` (Tablo: `ClinicWorkingHours`)

| Özellik | C# Tipi | Zorunlu | Kısıtlar / Açıklama |
|---|---|---|---|
| `Id` | `int` | Evet (PK) | Otomatik artan |
| `ClinicId` | `int` | Evet (FK) | `Clinic.Id` (`Cascade`) |
| `DayOfWeek` | `DayOfWeek` | Evet | `0` (Sunday) – `6` (Saturday) |
| `OpenTime` | `TimeOnly?` | Koşullu | `IsClosed == false` ise zorunlu |
| `CloseTime` | `TimeOnly?` | Koşullu | `IsClosed == false` ise zorunlu ve `OpenTime < CloseTime` |
| `IsClosed` | `bool` | Evet | Kapalı günler için `true` |

**İndeks ve Kısıtlar:**
- Unique Index: `(ClinicId, DayOfWeek)`
- CHECK (`CK_ClinicWorkingHours_ValidRange`): `IsClosed = 1 OR (OpenTime IS NOT NULL AND CloseTime IS NOT NULL AND OpenTime < CloseTime)`

---

### 3.4 `Service` (Tablo: `Services`)

| Özellik | C# Tipi | Zorunlu | Kısıtlar / Açıklama |
|---|---|---|---|
| `Id` | `int` | Evet (PK) | Otomatik artan |
| `ClinicId` | `int` | Evet (FK) | `Clinic.Id` (`Restrict`) |
| `Name` | `string` | Evet | Max 120 |
| `Description` | `string?` | Hayır | Max 500 |
| `DurationMinutes` | `int` | Evet | `[Range(5, 480)]`, CHECK `DurationMinutes > 0` |
| `Price` | `decimal` | Evet | `Precision(10, 2)`, `[Range(0, 1000000)]`, CHECK `>= 0` |
| `IsActive` | `bool` | Evet | Varsayılan `true` |

**İndeks:** Unique Index `(ClinicId, Name)`

---

### 3.5 `Veterinarian` (Tablo: `Veterinarians`)

| Özellik | C# Tipi | Zorunlu | Kısıtlar / Açıklama |
|---|---|---|---|
| `Id` | `int` | Evet (PK) | Otomatik artan |
| `UserId` | `string` | Evet (FK) | `ApplicationUser.Id` (`Restrict`), **Unique** |
| `ClinicId` | `int` | Evet (FK) | `Clinic.Id` (`Restrict`) |
| `LicenseNumber` | `string` | Evet | Max 50, **Unique** |
| `Title` | `string?` | Hayır | Max 50 (ör. `"Uzm. Vet. Hek."`) |
| `Biography` | `string?` | Hayır | Max 1000 |
| `IsActive` | `bool` | Evet | Varsayılan `true` |

---

### 3.6 `Specialty` (Tablo: `Specialties`)

| Özellik | C# Tipi | Zorunlu | Kısıtlar / Açıklama |
|---|---|---|---|
| `Id` | `int` | Evet (PK) | Otomatik artan |
| `Name` | `string` | Evet | Max 100, **Unique** |
| `Description` | `string?` | Hayır | Max 400 |

---

### 3.7 `VeterinarianSpecialty` (Tablo: `VeterinarianSpecialties`)

| Özellik | C# Tipi | Zorunlu | Kısıtlar / Açıklama |
|---|---|---|---|
| `VeterinarianId` | `int` | Evet (PK, FK) | `Veterinarian.Id` (`Cascade`) |
| `SpecialtyId` | `int` | Evet (PK, FK) | `Specialty.Id` (`Restrict`) |

---

### 3.8 `VeterinarianService` (Tablo: `VeterinarianServices`)

| Özellik | C# Tipi | Zorunlu | Kısıtlar / Açıklama |
|---|---|---|---|
| `VeterinarianId` | `int` | Evet (PK, FK) | `Veterinarian.Id` (`Cascade`) |
| `ServiceId` | `int` | Evet (PK, FK) | `Service.Id` (`Restrict`) |

---

### 3.9 `VeterinarianAvailability` (Tablo: `VeterinarianAvailabilities`)

| Özellik | C# Tipi | Zorunlu | Kısıtlar / Açıklama |
|---|---|---|---|
| `Id` | `int` | Evet (PK) | Otomatik artan |
| `VeterinarianId` | `int` | Evet (FK) | `Veterinarian.Id` (`Cascade`) |
| `DayOfWeek` | `DayOfWeek` | Evet | Haftanın günü |
| `StartTime` | `TimeOnly` | Evet | Vardiya başlangıcı |
| `EndTime` | `TimeOnly` | Evet | Vardiya bitişi (`StartTime < EndTime`) |
| `IsAvailable` | `bool` | Evet | Varsayılan `true` |

**İndeks ve Kısıt:**
- Index: `(VeterinarianId, DayOfWeek, StartTime, EndTime)` — aynı gün içinde birden fazla vardiya destekler.
- CHECK (`CK_VeterinarianAvailabilities_ValidRange`): `StartTime < EndTime`

---

### 3.10 `Pet` (Tablo: `Pets`)

| Özellik | C# Tipi | Zorunlu | Kısıtlar / Açıklama |
|---|---|---|---|
| `Id` | `int` | Evet (PK) | Otomatik artan |
| `OwnerId` | `string` | Evet (FK) | `ApplicationUser.Id` (`Restrict`) |
| `Name` | `string` | Evet | Max 100 |
| `Species` | `string` | Evet | Max 60 (ör. Kedi, Köpek, Kuş) |
| `Breed` | `string?` | Hayır | Max 80 |
| `Gender` | `string?` | Hayır | Max 20 |
| `BirthDate` | `DateOnly?` | Hayır | Doğum tarihi |
| `WeightKg` | `decimal?` | Hayır | `Precision(5, 2)`, `[Range(0.05, 500)]` |
| `MicrochipNumber` | `string?` | Hayır | Max 50, **Unique Filtered Index** (`IS NOT NULL`) |
| `Notes` | `string?` | Hayır | Max 1000 |
| `IsActive` | `bool` | Evet | Varsayılan `true` |
| `CreatedAtUtc` | `DateTime` | Evet | Varsayılan `DateTime.UtcNow` |

**İndeksler:** `OwnerId` indeksi ve `MicrochipNumber` filtrelenmiş tekil indeksi.

---

### 3.11 `VaccinationRecord` (Tablo: `VaccinationRecords`)

| Özellik | C# Tipi | Zorunlu | Kısıtlar / Açıklama |
|---|---|---|---|
| `Id` | `int` | Evet (PK) | Otomatik artan |
| `PetId` | `int` | Evet (FK) | `Pet.Id` (`Restrict`) |
| `VeterinarianId` | `int?` | Hayır (FK) | `Veterinarian.Id` (`Restrict`) — dış klinik geçmiş aşıları için isteğe bağlı |
| `VaccineName` | `string` | Evet | Max 120 |
| `AdministeredDate` | `DateOnly` | Evet | Uygulama tarihi |
| `NextDueDate` | `DateOnly?` | Hayır | Sonraki doz hatırlatma tarihi |
| `BatchNumber` | `string?` | Hayır | Max 60 (seri/lot numarası) |
| `Notes` | `string?` | Hayır | Max 500 |
| `CreatedAtUtc` | `DateTime` | Evet | Varsayılan `DateTime.UtcNow` |

**İndeks:** `(PetId, AdministeredDate)`

---

### 3.12 `Appointment` (Tablo: `Appointments`)

| Özellik | C# Tipi | Zorunlu | Kısıtlar / Açıklama |
|---|---|---|---|
| `Id` | `int` | Evet (PK) | Otomatik artan |
| `PetId` | `int` | Evet (FK) | `Pet.Id` (`Restrict`) |
| `VeterinarianId` | `int` | Evet (FK) | `Veterinarian.Id` (`Restrict`) |
| `ServiceId` | `int` | Evet (FK) | `Service.Id` (`Restrict`) |
| `StartTimeUtc` | `DateTime` | Evet | Randevu başlangıcı (UTC) |
| `EndTimeUtc` | `DateTime` | Evet | `StartTimeUtc.AddMinutes(ServiceDurationMinutesSnapshot)` |
| `ServiceDurationMinutesSnapshot` | `int` | Evet | Randevu anındaki hizmet süresi (`> 0`) |
| `ServicePriceSnapshot` | `decimal` | Evet | Randevu anındaki hizmet ücreti (`Precision(10, 2)`, `>= 0`) |
| `Status` | `AppointmentStatus` | Evet | Veritabanında `string` (Max 20), varsayılan `Pending` |
| `OwnerNotes` | `string?` | Hayır | Max 500 — hayvan sahibinin başvuru notu |
| `ExaminationNotes` | `string?` | Hayır | Max 2000 — **yalnızca yetkili veteriner** |
| `Diagnosis` | `string?` | Hayır | Max 500 — **yalnızca yetkili veteriner** |
| `TreatmentPlan` | `string?` | Hayır | Max 1000 — **yalnızca yetkili veteriner** |
| `CancellationReason` | `string?` | Hayır | Max 300 — iptal veya ret gerekçesi |
| `CreatedAtUtc` | `DateTime` | Evet | Oluşturulma zamanı (UTC) |
| `UpdatedAtUtc` | `DateTime?` | Hayır | `SaveChanges` sırasında otomatik güncellenir |
| `ConcurrencyStamp` | `Guid` | Evet | EF Core `IsConcurrencyToken()`, her güncellemede otomatik yenilenir |

**İndeksler ve Kısıtlar:**
- Index: `(VeterinarianId, StartTimeUtc, EndTimeUtc, Status)` — çakışma sorgusu optimizasyonu
- Index: `(PetId, StartTimeUtc)`
- CHECK: `StartTimeUtc < EndTimeUtc`, `ServiceDurationMinutesSnapshot > 0`, `CAST(ServicePriceSnapshot AS REAL) >= 0`

---

## 4. Randevu Durum Modeli ve Çakışma Kuralları

### 4.1 Durum Yaşam Döngüsü (`AppointmentStatus`)

| Durum | Zaman Dilimini Bloklar mı? | Açıklama |
|---|---|---|
| `Pending` | **Evet** | Üye tarafından talep edildi, onay bekliyor. Çift rezervasyonu önlemek için zaman dilimini tutar. |
| `Approved` | **Evet** | Veteriner veya klinik tarafından onaylandı. Aktif randevudur. |
| `Rejected` | Hayır | Klinik veya veteriner tarafından reddedildi. Zaman dilimi serbest kalır; kayıt denetim izi için korunur. |
| `Completed` | Hayır (geçmiş) | Muayene tamamlandı. Tıbbi kayıt olarak kalıcı biçimde saklanır. |
| `Cancelled` | Hayır | Hayvan sahibi veya yetkili tarafından iptal edildi. Kaydı silmeden `CancellationReason` ile takip edilir ve slot yeniden açılır. |

### 4.2 İzinli Durum Geçişleri

| Mevcut Durum | İzinli Hedef Durumlar | Yetkili Roller |
|---|---|---|
| `Pending` | `Approved`, `Rejected` | Admin, atanmış aktif Veteriner |
| `Pending` | `Cancelled` | Admin, hayvan sahibi Üye, atanmış aktif Veteriner |
| `Approved` | `Completed` | Admin, atanmış aktif Veteriner |
| `Approved` | `Cancelled` | Admin, hayvan sahibi Üye, atanmış aktif Veteriner |
| `Rejected`, `Completed`, `Cancelled` | **Yok (Terminal)** | Yeniden etkinleştirme kesin olarak engellenir |

### 4.3 Çakışma, Uygun Saat ve Eş Zamanlılık Motoru (Uygulandı)

Ortak [`AppointmentService`](../src/VetConnect.Web/Services/AppointmentService.cs) içerisinde aşağıdaki kurallar atomik olarak uygulanmaktadır:

1. **Güvenilir Sunucu Verisi:** İstemciden gelen ücret, süre, sahip kimliği veya durum değerleri kabul edilmez. Hizmet süresi (`Service.DurationMinutes`) ve ücreti (`Service.Price`) veritabanından okunarak `ServiceDurationMinutesSnapshot` ve `ServicePriceSnapshot` alanlarına yazılır; yeni randevular her zaman `AppointmentStatus.Pending` başlar.
2. **Hizmet ve Veteriner Uygunluğu:** Aktif evcil hayvan + sahiplik (`IResourceOwnershipService.CanBookAppointmentForPetAsync`), aktif hizmet, aktif klinik, aktif veteriner + aktif kullanıcı hesabı, aynı klinik eşleşmesi ve `VeterinarianServices` yetkinliği doğrulanır.
3. **Zaman Dilimi, Saat Adımı ve Çalışma Aralığı:**
   - Tüm randevular UTC (`StartTimeUtc`, `EndTimeUtc`) saklanır; uygunluk ve çalışma saatleri `Clinic.TimeZoneId` (varsayılan `"Europe/Istanbul"`) yerel saatine çevrilerek kontrol edilir.
   - `GetAvailableSlotsAsync` varsayılan **15 dakikalık başlangıç adımı** (`AppointmentScheduling:SlotStepMinutes`, 5–60 dk arası yapılandırılabilir) ile aday başlangıç saatleri üretir. Bu adım yalnızca takvim ızgarasıdır; her aday için hizmetin **tam süresi** (`Service.DurationMinutes`) klinik çalışma saati (`ClinicWorkingHour`) ve veteriner müsaitliği (`VeterinarianAvailability`) kesişimine sığmalıdır.
   - Geçmiş tarih ve saatler (`StartTimeUtc <= nowUtc`) reddedilir; uygun saat listesi göstermek tek başına rezervasyon garantisi değildir, kayıt anında tüm kurallar yeniden doğrulanır.
4. **Zaman Aralığı Çakışma Kuralı:**

```text
existing.Status IN (Pending, Approved)
AND existing.StartTimeUtc < requestedEndUtc
AND existing.EndTimeUtc > requestedStartUtc
```

- Aynı veteriner (`existing.VeterinarianId == requested.VeterinarianId`) ve aynı evcil hayvan (`existing.PetId == requested.PetId`) için ayrı ayrı uygulanır.
- Bitişiyle diğerinin başlangıcı aynı olan ardışık randevular (`<` ve `>` karşılaştırması sayesinde) kabul edilir.
- `Rejected` ve `Cancelled` randevular zaman dilimini serbest bırakır.
- `UpdateAppointmentAsync` yalnızca `Pending` durumundaki randevularda çalışır ve `excludeAppointmentId` ile randevunun kendisiyle çakışmasını önler.

5. **Eş Zamanlı İstek (Concurrency) Koruması:**
   - **Veritabanı Düzeyi Yazma Kilidi (TOCTOU Koruması):** SQLite üzerinde `SqliteConnection.BeginTransaction(IsolationLevel.Serializable, deferred: false)` (= **`BEGIN IMMEDIATE`**) ve `PRAGMA busy_timeout = 5000` kullanılır; EF Core bu transaction'a `UseTransactionAsync` ile bağlanır. Yazma kilidi çakışma `SELECT` sorgusundan önce alındığı için ayrı bağlantı ve ayrı `DbContext` örneklerinden gelen paralel `INSERT` istekleri veritabanı motoru düzeyinde sıraya sokulur ve aynı slot için yalnızca **tek** rezervasyon onaylanır. Geçici `SQLITE_BUSY`/`SQLITE_LOCKED` durumları sınırlı retry (`MaxConcurrencyRetries = 5`) ile yönetilir.
   - **Güncelleme Çakışması (Lost Update):** `Appointment.ConcurrencyStamp` (`IsConcurrencyToken`) aktif tutulur; `DbUpdateConcurrencyException` yakalanıp kullanıcıya Türkçe `409 Conflict` sonucu döndürülür.

6. **İptal (Cancel) ve Güvenli Silme (Delete) Politikası:**
   - Günlük operasyonlarda Üye, Veteriner ve Admin **İptal (`CancelAppointmentAsync`)** akışını kullanır; bu işlem denetim izini ve `CancellationReason` bilgisini koruyarak takvim slotunu serbest bırakır.
   - Fiziksel silme (`DeleteAppointmentAsync`) yalnızca **Admin** rolüne açıktır ve `Status == Completed` olan ya da `ExaminationNotes`, `Diagnosis`, `TreatmentPlan` alanlarından herhangi biri dolu olan tıbbi kayıtlarda kesin olarak engellenir (`409 Conflict`).

---

## 5. Roller ve Güvenlik Sınırları

### 5.1 Roller (`VetConnect.Web.Security.AppRoles`)

| Sabit | Veritabanı / Claim Değeri | Arayüz Etiketi |
|---|---|---|
| `AppRoles.Admin` | `"Admin"` | Yönetici |
| `AppRoles.Veterinarian` | `"Veterinarian"` | Veteriner |
| `AppRoles.Member` | `"Member"` | Üye |

> **Kural:** Hiçbir geliştirici `[Authorize(Roles = "Admin")]` şeklinde ham metin yazmamalıdır. Daima `[Authorize(Roles = AppRoles.Admin)]` veya `[Authorize(Policy = AppPolicies.RequireAdmin)]` kullanılmalıdır.

### 5.2 Yetkilendirme Matrisi

| İşlem / Kaynak | Admin | Veteriner | Üye |
|---|:---:|:---:|:---:|
| Klinik, Çalışma Saati, Hizmet, Uzmanlık yönetimi | Tam Yetki | Salt Okunur | Salt Okunur |
| Veteriner profili oluşturma ve rol atama | Tam Yetki | Kendi Profili (okuma) | Salt Okunur |
| Veteriner müsaitlik yönetimi | Tam Yetki | Kendi Müsaitliği | Salt Okunur |
| Evcil hayvan oluşturma / düzenleme | Tam Yetki (destek) | İlgili Hasta (okuma) | **Yalnızca Kendi Hayvanları** |
| Aşı kayıtları ekleme / görüntüleme | Tam Yetki | Klinik Hastaları | **Yalnızca Kendi Hayvanları** (okuma) |
| Randevu oluşturma / iptal etme | Tam Yetki | Kendi Randevuları (onay/ret/iptal) | **Yalnızca Kendi Hayvanları İçin** |
| Muayene notu (`ExaminationNotes`, `Diagnosis`, `TreatmentPlan`) | Salt Okunur | **Yalnızca Kendisine Atanmış Randevu** | Kendi Hayvanı (salt okunur) |

### 5.3 Güvenlik Mimarisi Kuralları

- **Kaynak Sahipliği ve IDOR Önleme:** URL veya formdan gelen `petId`, `appointmentId` gibi kimliklerde kayıt çekildikten sonra `pet.OwnerId == currentUserId` veya `appointment.Veterinarian.UserId == currentUserId` kontrolü sunucu tarafında zorunludur. Yetkisiz erişimlerde `403 Forbid` veya kayıt varlığını sızdırmamak için `404 NotFound` dönülür.
- **CSRF Koruması:** `Program.cs` içinde global `AutoValidateAntiforgeryTokenAttribute` aktiftir. Tüm durum değiştiren MVC formlarında ASP.NET Core Tag Helper'ları (`<form asp-action="...">`) otomatik olarak Anti-Forgery Token üretir.
- **XSS Koruması:** Razor `@Model.Property` varsayılan HTML kodlaması korunur; kullanıcı girdilerinde `@Html.Raw(...)` kesinlikle kullanılmaz. Oturum çerezleri `HttpOnly = true`, `SameSite = Lax` olarak yapılandırılmıştır.
- **Sunucu Taraflı Validation:** Data Annotations ve servis katmanı iş kuralı kontrolleri sunucuda zorunlu olarak işletilir.
- **API DTO Kullanımı (Uygulandı):** Tüm REST API uç noktaları (`Controllers/Api/`) yalnızca `DTOs/` altındaki sınıfları kullanır; `PasswordHash`, `SecurityStamp`, `ConcurrencyStamp`, e-posta/telefon gibi kişisel iletişim verileri ve yetkisiz muayene notları JSON yanıtlarına alınmaz. `/api/` yollarında anonim/yetkisiz erişimler HTML yönlendirme yerine `401`/`403` `ProblemDetails` döndürür; cookie tabanlı yazma uçlarında `X-CSRF-TOKEN` başlığı ile CSRF doğrulaması zorunludur.
- **MCP Kullanıcı Kimliği Doğrulaması (Uygulandı):** `/mcp` uç noktası `ModelContextProtocol.AspNetCore 2.4.0` ile Stateless Streamable HTTP modunda (`POST /mcp`, kimlik doğrulamalı `GET`/`DELETE` için `405 Allow: POST`) yayınlanır ve `.RequireAuthorization()` ile korunur. Anonim istekler HTML Login yönlendirmesi yerine `401 application/problem+json` döner; `McpOriginValidationMiddleware` önce `Host` başlığını (loopback veya `Mcp:AllowedHosts` — wildcard `*` kabul edilmez) doğrulayarak DNS rebinding saldırılarını, ardından `Origin` başlığını (`same-origin` veya `Mcp:AllowedOrigins`) doğrulayarak CSRF isteklerini `403 application/problem+json` ile engeller. Her araç çağrısı `OnValidatePrincipal` (`IsActive` + `SecurityStamp`) doğrulamasından geçen `HttpContext.User` bağlamıyla ortak servisleri (`IAppointmentService`, `IVaccinationQueryService`, `IResourceOwnershipService`) çağırır; istemciden gelen `userId`/fiyat/süre/durum parametreleri dikkate alınmaz. Mevcut cookie tabanlı kimlik doğrulaması yerel/ders kapsamı içindir ve tam standart uzak MCP yetkilendirmesi değildir; uzak/çok kiracılı üretim kurulumlarında MCP OAuth 2.1 + RFC 9728 geçişi gereklidir. Ayrıca araç açıklamalarındaki kullanıcı onayı uyarısı ve `ReadOnly = false` annotation'ı MCP istemcisine yönelik danışman (advisory) işarettir; tek başına sunucu tarafı onay mekanizması değildir.
- **Demo Yönetici Hesabı Güvenliği:** `DemoAdminOptions` varsayılan olarak `Enabled = false` durumundadır. Üretim (`Production`) ortamında kesinlikle etkinleştirilmez. Geliştirme/sunum aşamasında örnek yönetici hesabı gerekiyorsa bilgiler Git'e yazılmadan şu şekilde yerel makinede tanımlanacaktır:

```bash
dotnet user-secrets init --project src/VetConnect.Web
dotnet user-secrets set "DemoAdmin:Enabled" "true" --project src/VetConnect.Web
dotnet user-secrets set "DemoAdmin:Email" "<ogrenci-numarasi>@sakarya.edu.tr" --project src/VetConnect.Web
dotnet user-secrets set "DemoAdmin:Password" "<yerel-demo-parolasi>" --project src/VetConnect.Web
```

---

## 6. Geliştirici Dosya ve Modül Sorumlulukları

| Alan | Geliştirici A (`backend`) | Geliştirici B (`clinic`) |
|---|---|---|
| **Ortak Altyapı & DB** | `Data/`, `Migrations/`, `Models/Entities/`, `Security/`, `Program.cs` | Salt okunur kullanım; şema ihtiyacı için Geliştirici A'ya talep açar |
| **Kimlik & Yetkilendirme** | `Controllers/AccountController.cs`, `IIdentitySeedService`, `IVeterinarianAccountService`, `IResourceOwnershipService` **(Tamamlandı)** | Arayüz şablonuna giriş/çıkış menü tasarımı ve kendi ekranlarında `[Authorize]` + `IResourceOwnershipService` kullanımı |
| **Klinik & Hizmetler** | — | Klinik, Çalışma Saati, Hizmet/Ücret Controller + View + servisleri |
| **Veteriner & Müsaitlik** | — | Veteriner, Uzmanlık, Veteriner-Hizmet ve Müsaitlik ekranları |
| **Hasta & Sağlık** | — | Evcil Hayvan, Aşı Kayıtları ve Muayene Notu ekranları (yetki kurallarına uyarak) |
| **Randevu & Çakışma** | `IAppointmentService`, `AppointmentService`, `AppointmentsController`, `Views/Appointments/` **(Tamamlandı)** | Takvim/arayüz iyileştirmeleri ve muayene notu ekranı (iş kuralını `IAppointmentService` ve `IResourceOwnershipService` üzerinden kullanır) |
| **REST API & MCP** | `Controllers/Api/`, `DTOs/`, `IVeterinarianQueryService`, `IVaccinationQueryService`, `IReportService`, `Mcp/` **(REST API ve MCP Tamamlandı)** | — |
| **Admin Paneli & UI** | — | Admin Paneli, `_Layout.cshtml`, `wwwroot/css`, `wwwroot/js`, Bootstrap 5 tasarım |
| **Testler** | Mimari, DB, güvenlik, çakışma, API ve MCP testleri | Klinik, hizmet, veteriner, hayvan, aşı ve muayene fonksiyonel testleri |

### 6.1 Geliştirici B Entegrasyon Hızlı Rehberi ve Merge Conflict Önleme Kuralları

`clinic` dalının güncel `main` ile sorunsuz birleşmesi için aşağıdaki entegrasyon kuralları geçerlidir:

1. **`ClinicService` ve Yeni Modül Servisleri İçin DI Kaydı (`Program.cs`):**
   - Identity, cookie, `OnValidatePrincipal`, CSRF (`AutoValidateAntiforgeryTokenAttribute`), `McpOriginValidationMiddleware`, `UseAuthentication`/`UseAuthorization` ve `MapMcp("/mcp")` sıralamasına dokunulmamalıdır.
   - Geliştirici B'nin `ClinicService`, `ServiceManagementService` ve sonraki modül servisleri `Program.cs` içinde `builder.Services.AddScoped<IReportService, ReportService>();` satırının hemen altına tek blok hâlinde eklenmelidir:
     ```csharp
     // Geliştirici B — Klinik, Hizmet ve Hasta Takip servisleri
     builder.Services.AddScoped<ClinicService>();
     builder.Services.AddScoped<ServiceManagementService>();
     ```
2. **Başlangıç Klinik Kaydının İdempotent Oluşturulması (Geliştirici B Sorumluluğu):**
   - `ClinicService` ekranlarının boş veritabanında çalışabilmesi için başlangıç `Clinic` ve haftalık 7 `ClinicWorkingHour` kaydının idempotent tohumlanması Geliştirici B'nin sorumluluğundadır.
   - Uygulama açılışında (ör. `IdentitySeedService.SeedAsync()` çağrısından hemen sonra) yalnızca `Clinics` tablosunda kayıt yoksa (`!await dbContext.Clinics.AnyAsync()`) ekleme yapılmalı, mevcut kayıtlar asla silinmemeli veya üzerine yazılmamalı, tablo/şema henüz yoksa hata fırlatılmamalıdır.
3. **Demo Yönetici Hesabı ve Kullanıcı Giriş Sistemi:**
   - **Yerel Demo Admin (Yalnızca Development — Git'e yazılmaz):** Bölüm 5.3'teki `dotnet user-secrets` komutlarıyla `DemoAdmin:Enabled=true`, `DemoAdmin:Email`, `DemoAdmin:Password` tanımlanır; `Production` ortamında kesin olarak devre dışıdır.
   - **Kimlik Uç Noktaları:** Kayıt `GET/POST /Account/Register` (daima `Member` rolü), giriş `GET/POST /Account/Login`, yetkisiz `GET /Account/AccessDenied` (`403`) ve çıkış **`POST /Account/Logout`** (CSRF korumalı form; asla `GET` linki yapılmaz).
   - **Yetkilendirme Politikaları:** Controller/Action üzerinde ham metin yerine `AppRoles` ve `AppPolicies` sabitleri kullanılmalıdır (`[Authorize(Policy = AppPolicies.RequireAdmin)]`, `AppPolicies.RequireVeterinarian`, `AppPolicies.RequireMember`, `AppPolicies.RequireClinicStaff`).
4. **Yüksek Çakışma Riskli Dosyalar:**
   - **`Views/Shared/_Layout.cshtml`:** Yeni Klinik/Hizmet/Admin/Veteriner/Evcil Hayvan menü bağlantıları ve responsive tasarım korunurken `Appointments/Index` bağlantısı, `@User.Identity.Name` gösterimi, `Login`/`Register` bağlantıları ve **`POST /Account/Logout`** formu mutlaka korunmalıdır.
   - **`appsettings.json`:** `DefaultConnection`, `DemoAdmin`, `AppointmentScheduling` ve `Mcp` bölümleri korunmalı; hiçbir parola veya gizli anahtar eklenmemelidir.
   - **`ApplicationDbContext` ve `Models/Entities/`:** 12 ortak varlık ve `InitialSchema` hazırdır; yeni kolon/tablo gerekirse `dotnet ef migrations add` çalıştırmadan önce Geliştirici A ile eşgüdüm kurulmalıdır.
5. **Modül Bazlı Hazır Ortak Servis Çağrıları:**
   - **Veteriner Yönetimi (Admin Paneli):** `IVeterinarianAccountService.CreateVeterinarianAccountAsync(User, request)`, `LinkExistingUserAsVeterinarianAsync(User, request)` ve `DeactivateVeterinarianAccountAsync(User, veterinarianId)` kullanılmalıdır (ham `Veterinarians.Add` ile yetim kayıt oluşturulmamalıdır).
   - **Evcil Hayvan & Aşı Ekranları:** Her aksiyonda `IResourceOwnershipService.CanViewPetAsync`, `CanManagePetAsync`, `CanViewVaccinationRecordsAsync`, `CanRecordVaccinationAsync` doğrulanmalı; salt okunur aşı geçmişi ve yaklaşan aşı listeleri için `IVaccinationQueryService.GetPetVaccinationsAsync` / `GetUpcomingVaccinationsAsync` yeniden kullanılabilir.
   - **Veteriner Müsaitlik Ekranları:** `IResourceOwnershipService.CanManageVeterinarianAvailabilityAsync(User, veterinarianId)` doğrulanmalıdır.
   - **Muayene Notları Ekranı:** `IResourceOwnershipService.CanEditExaminationNotesAsync(User, appointmentId)` doğrulanmalı, yalnızca `Approved`/`Completed` durumlarındaki randevularda düzenlemeye izin verilmeli ve `DbUpdateConcurrencyException` yakalanmalıdır.
   - **Randevu İşlemleri:** Tüm oluşturma/güncelleme/durum geçişi/silme işlemleri yalnızca `IAppointmentService` üzerinden çağrılmalıdır.
6. **Güncel `main` Dalının `clinic` Dalına Güvenli Birleştirilmesi:**
   ```bash
   git fetch origin
   git checkout clinic
   git pull --ff-only origin clinic
   git merge origin/main
   # Çakışma yalnızca Views/Shared/_Layout.cshtml dosyasında çıkarsa:
   # yeni klinik/hizmet menülerini koruyup Appointments + Login/Register + POST Logout bloklarını birleştirin.
   dotnet tool restore
   dotnet tool run dotnet-ef database update --project src/VetConnect.Web --startup-project src/VetConnect.Web
   dotnet build VetConnect.slnx
   dotnet test VetConnect.slnx
   ```

---

## 7. Git Branch, Pull Request ve Migration İş Akışı

### Branch Yapısı

- `main`: Doğrulanmış, derlenen ve tüm testleri geçen ortak dal. Doğrudan kontrolsüz değişiklik yapılmaz.
- `backend`: Geliştirici A'nın çalışma dalı.
- `clinic`: Geliştirici B'nin çalışma dalı.

### Çalışma Akışı

1. Geliştirmeler yalnızca kendi dalında (`backend` veya `clinic`) yapılır.
2. Her geliştirici kendi GitHub hesabı ve yerel Git `user.name` / `user.email` kimliğiyle anlamlı commit mesajları yazar.
3. Çalışma dalı güncellenmeden önce `main` dalından güncel değişiklikler çekilir (`git fetch origin && git merge origin/main`).
4. `main` dalına entegrasyon yalnızca **Pull Request (PR)** üzerinden, `dotnet build` ve `dotnet test` doğrulamasından sonra yapılır.
5. `force push`, geçmiş yeniden yazma veya sahte commit kesinlikle yasaktır.

### Migration Yönetimi

- Yeni migration oluşturma ve şema değişikliği yalnızca **Geliştirici A** sorumluluğundadır.
- Geliştirici B şemada değişiklik gereksinimi gördüğünde doğrudan `dotnet ef migrations add` çalıştırmak yerine Geliştirici A'ya bildirir.
- `main` dalına yeni bir migration geldiğinde her iki geliştirici yerel geliştirme veritabanını günceller:

```bash
dotnet tool restore
dotnet tool run dotnet-ef database update --project src/VetConnect.Web --startup-project src/VetConnect.Web
```

---

## 8. Yerel Kurulum, Çalıştırma ve Test Komutları

### İlk Kurulum

```bash
git clone https://github.com/AlperenCebi/VetConnect.git
cd VetConnect
dotnet tool restore
dotnet restore VetConnect.slnx
dotnet build VetConnect.slnx
```

### Yerel SQLite Veritabanını Oluşturma / Güncelleme

```bash
dotnet tool run dotnet-ef database update --project src/VetConnect.Web --startup-project src/VetConnect.Web
```

### Uygulamayı Çalıştırma

```bash
dotnet run --project src/VetConnect.Web
```

### Otomatik Testleri Çalıştırma

```bash
dotnet test VetConnect.slnx
```

> Testler izole in-memory veya geçici SQLite dosyaları kullanır ve yerel geliştirme veritabanına (`vetconnect.db`) dokunmaz.

---

## 9. Kod Yorumlama Standartları

Tüm C#, Razor, JavaScript ve CSS dosyalarında:
- Sınıf, değişken ve metot adları **İngilizce** yazılır.
- İş kuralı, güvenlik kontrolü, kısıt nedeni veya algoritma mantığı içeren bloklarda **doğal Türkçe** yorumlar kullanılır.
- Basit atama ve kendini açıkça anlatan satırlara gereksiz yorum eklenmez.
- Detaylı kurallar için kök dizindeki [`AGENTS.md`](../AGENTS.md) dosyasına uyulur.
