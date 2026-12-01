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
- **Veri Erişimi & Veritabanı:** Entity Framework Core (Code First, Migrations, LINQ), SQLite
- **Kimlik Doğrulama & Yetkilendirme:** ASP.NET Core Identity (Rol bazlı yetkilendirme: Admin, Veteriner, Üye)
- **MCP Entegrasyonu:** `ModelContextProtocol.AspNetCore`, MCP Inspector
- **Ön Yüz:** Bootstrap 5, HTML5, CSS3, JavaScript, jQuery
- **Test & Sürüm Kontrolü:** xUnit, Git, GitHub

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

### Geliştirici A — Altyapı, Backend, API & MCP
- Ana sistem mimarisi, GitHub ve ortak proje altyapısı
- Veritabanı modelleri ve EF Core migration yönetimi
- ASP.NET Core Identity ve rol bazlı yetkilendirme
- Randevu sistemi ve randevu çakışma algoritması
- REST API ve DTO katmanı
- MCP sunucusu entegrasyonu
- Güvenlik ve entegrasyon testleri

### Geliştirici B — Klinik Modülleri, Hasta Takip & Arayüz
- Klinik ve çalışma saati yönetimi
- Hizmet ve ücret yönetimi
- Veteriner, uzmanlık ve müsaitlik yönetimi
- Evcil hayvan yönetimi, aşı kayıtları ve muayene notları
- Admin paneli ve genel arayüz tasarımı
- Kendi modüllerinin fonksiyonel testleri

## Geliştirme Durumu

- [x] Proje deposu oluşturuldu ve başlangıç dokümantasyonu hazırlandı.
- [ ] Ortak ASP.NET Core MVC (.NET 10) ve EF Core / SQLite veritabanı altyapısı.
- [ ] ASP.NET Core Identity ve yetkilendirme modülü.
- [ ] Klinik, hizmet, veteriner, evcil hayvan, aşı ve muayene modülleri.
- [ ] Randevu sistemi ve çakışma kontrolü.
- [ ] REST API ve MCP sunucusu entegrasyonu.
- [ ] Kapsamlı güvenlik, fonksiyonel ve entegrasyon testleri.
