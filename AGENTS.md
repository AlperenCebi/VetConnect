# VetConnect — Ortak AI Ajan ve Ekip Çalışma Kuralları (`AGENTS.md`)

Bu dosya, VetConnect projesinde çalışan **Geliştirici A (Ajan A)** ve **Geliştirici B (Ajan B)** için bağlayıcı ve kalıcı mühendislik standartlarını tanımlar. Her iki ekip üyesi ve yardımcı AI ajanları tüm geliştirme aşamalarında bu kurallara uymakla yükümlüdür.

---

## 1. Mimari ve Kodlama İlkeleri

- **Modüler Monolit Mimari:** Gereksiz mikroservis, aşırı katmanlı enterprise mimarisi veya işlevsiz soyutlamalar oluşturma. Sade, okunabilir ve sürdürülebilir bir ASP.NET Core MVC (.NET 10 LTS) yapısı koru.
- **Tek Gerçeklik Kaynağı (Single Source of Truth):** İş kurallarını (özellikle randevu çakışma kontrolü, çalışma saati/müsaitlik doğrulaması ve veri sahipliği kontrolü) MVC Controller, REST API ve MCP katmanlarında ayrı ayrı tekrarlama. Tüm giriş noktaları aynı ortak uygulama servislerini kullanmalıdır.
- **İsimlendirme Standardı:** Tüm C# sınıfları, özellikler, metotlar, değişkenler, dosya adları ve API sözleşmeleri için anlamlı ve tutarlı **İngilizce** isimler kullan.
- **Sade ve Temiz Proje Ağacı:** Gereksiz boş klasör, işlevsiz şablon dosyası veya kullanılmayan NuGet paketi ekleme.
- **Kapsam Sınırı:** İlgisiz proje veya dosyalara dokunma. Yalnızca sorumluluğun kapsamındaki modülleri geliştir; ortak veri modelinde değişiklik gerekiyorsa karşı tarafla sözleşme üzerinden koordine et.

---

## 2. Doğal Türkçe Kod Yorumlama Standardı

Kodun akademik sunum sırasında bir bilgisayar mühendisliği öğrencisi tarafından rahatça okunup savunulabilmesi zorunludur.

- Önemli kod bloklarında doğal ve akıcı **Türkçe** yorumlar kullan.
- Yorumlarda şunları açıkla:
  - Bu kod bloğu **ne yapıyor?**
  - **Neden** bu yaklaşımla yazıldı?
  - **Hangi problemi veya kısıtı** çözüyor?
  - **Hangi güvenlik riskini** (IDOR, CSRF, XSS, veri sızıntısı, eş zamanlılık vb.) önlüyor?
  - Algoritmanın temel **çalışma mantığı** nedir?
- Her satıra yorum yazma; açık ve basit atamaları tekrar etme.
- Mekanik, yapay, gereksiz uzun veya kodun gerçek davranışıyla çelişen yorumlar yazma.
- Bu kural C#, Razor (`.cshtml`), JavaScript ve CSS dosyalarında uygun olduğu ölçüde geçerlidir.

---

## 3. Veritabanı, Migration ve Şema Yönetimi

- Veritabanı motoru **SQLite**, ORM katmanı **Entity Framework Core (Code First & Migrations)** olmalıdır.
- Veritabanı şeması, ortak Entity modelleri, `ApplicationDbContext` konfigürasyonu ve EF Core migration dosyalarının ana sorumlusu **Geliştirici A**'dır.
- **Geliştirici B** kendi modüllerini geliştirirken şemada eksik veya değişiklik gerektiren bir durum tespit ederse doğrudan migration üretmeden önce Geliştirici A'ya bildirmelidir.
- Migration ve test işlemlerinde gerçek kullanıcı verisi içeren veritabanlarını asla silme veya sıfırlama; testlerde yalnızca izole geçici SQLite veritabanları kullan.
- Geçmiş tıbbi ve randevu kayıtlarını korumak için kritik ilişkilerde kontrolsüz `Cascade` silme yerine `Restrict` ve gerektiğinde `IsActive = false` (pasifleştirme) yaklaşımı korunmalıdır.

---

## 4. Güvenlik Standartları

- **Merkezi Rol ve Politika Sabitleri:** Rol isimlerini kod içine ham metin (magic string) olarak yazma; her zaman `AppRoles` ve `AppPolicies` sabitlerini kullan.
- **Kaynak Sahipliği ve IDOR Önleme:** Kullanıcıya ait kaynaklara (`Pet`, `Appointment`, `VaccinationRecord` vb.) yapılan her erişimde oturum açmış kullanıcının sahipliği veya rol yetkisi sunucu tarafında doğrulanmalıdır.
- **Sunucu Taraflı Doğrulama:** İstemci tarafı validasyona asla tek başına güvenme; tüm iş kuralları ve model doğrulamaları sunucu tarafında uygulanmalıdır.
- **CSRF & XSS Koruması:** Durum değiştiren MVC formlarında Anti-Forgery Token doğrulamasını koru; Razor görünümlerinde güvenilmeyen kullanıcı girdilerini ham HTML (`Html.Raw`) olarak basma.
- **API DTO Kullanımı:** Entity sınıflarını doğrudan REST API veya MCP yanıtı/girdisi olarak dışarı açma; over-posting ve hassas alan sızıntısını önlemek için her zaman DTO kullan.
- **Gizli Bilgi Hijyeni:** Parola, API anahtarı, token, bağlantı gizlileri veya yerel `.db` dosyalarını asla Git deposuna ekleme. Geliştirme ortamında demo hesap bilgileri yalnızca yerel `dotnet user-secrets` veya ortam değişkenleriyle sağlanmalı, üretim ortamında devre dışı bırakılmalıdır.

---

## 5. Git ve İş Akışı Kuralları

- **Dallar:**
  - `main`: Doğrulanmış, derlenen ve testleri geçen ortak proje dalı.
  - `backend`: Geliştirici A'nın çalışma dalı.
  - `clinic`: Geliştirici B'nin çalışma dalı.
- Geliştirmeler ilgili çalışma dalında yapılır ve `main` dalına **Pull Request** üzerinden entegre edilir.
- Her iki geliştirici kendi GitHub hesabı ve Git kimliğiyle düzenli commit yapmalıdır.
- **Kesinlikle Yasak:** Sahte commit, yapay tarih değiştirme, `force push` veya paylaşılan Git geçmişini yeniden yazma (`rebase` / `reset --hard` sonrası zorla push).

---

## 6. Test, Doğrulama ve Dürüst Raporlama

- Test edilmemiş hiçbir çalışmayı "tamamlandı" olarak raporlama.
- Başarısız testleri gizleme, atlama veya susturma; kök nedeni analiz edip kapsam dahilinde düzelt ve yeniden doğrula.
- Artık gerekmeyeceği doğrulanan geçici test dosyalarını ve yalnızca kendin başlattığın arka plan süreçlerini temizle; kaynak kodları, migration dosyalarını ve önemli test kanıtlarını koru.
- Riskli veya geri dönüşsüz silme işlemleri yapma.
- Teknik referans olarak her zaman [`docs/DEVELOPMENT_CONTRACT.md`](docs/DEVELOPMENT_CONTRACT.md) belgesini güncel ve kodla birebir uyumlu tut.
