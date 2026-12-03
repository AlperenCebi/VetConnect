\# VetConnect — Klinik ve Arayüz Geliştirme Planı



\## 1. Amaç



Veteriner kliniği ve hasta takip modüllerinin veritabanına bağlı, güvenli, kullanıcı dostu ve mobil uyumlu şekilde geliştirilmesi.



\## 2. Sayfa Haritası



\### Ziyaretçi

\- Ana sayfa

\- Klinik bilgileri ve çalışma saatleri

\- Hizmetler

\- Veterinerler

\- Giriş ve üyelik



\### Üye

\- Hayvanlarım

\- Hayvan ekleme, düzenleme ve silme

\- Aşı geçmişi ve yaklaşan aşılar

\- Muayene geçmişi

\- Randevu alma ve randevularım



\### Veteriner

\- Kendi profilim

\- Müsaitlik saatlerim

\- Randevularım

\- Hasta bilgileri

\- Aşı kayıtlarının yönetimi

\- Muayene notları



\### Yönetici

\- Yönetim paneli

\- Klinik bilgileri ve çalışma saatleri

\- Hizmet yönetimi

\- Veteriner yönetimi

\- Uzmanlık yönetimi

\- Veteriner müsaitlik yönetimi

\- Hasta ve aşı yönetimi

\- Randevu yönetimi



\## 3. Görsel Tasarım



\- Bootstrap 5 ve Razor View kullanılacaktır.

\- Arayüz dili Türkçe olacaktır.

\- Mobil ve masaüstü ekranlar desteklenecektir.

\- Ortak navigasyon, form, tablo ve kart tasarımları kullanılacaktır.

\- Menü içerikleri kullanıcının rolüne göre gösterilecektir.

\- Silme işlemlerinde kullanıcı onayı alınacaktır.

\- Henüz uygulanmamış sayfalara çalışmayan bağlantılar eklenmeyecektir.



\### Renk Paleti



| Kullanım | Renk |

|---|---|

| Ana renk | #0D9488 |

| İkincil renk | #134E4A |

| Açık vurgu | #F0FDFA |

| Arka plan | #F8FAFC |

| Metin | #1E293B |



\## 4. Geliştirme Sırası



1\. Ortak layout, navigasyon ve ana sayfa

2\. Klinik ve çalışma saatleri

3\. Hizmet CRUD işlemleri

4\. Veteriner ve uzmanlık yönetimi

5\. Veteriner müsaitlik yönetimi

6\. Evcil hayvan CRUD işlemleri

7\. Aşı kayıtları

8\. Muayene notları

9\. Admin paneli

10\. Randevu arayüzü entegrasyonu

11\. Fonksiyonel testler ve dokümantasyon



\## 5. Teknik ve Güvenlik Kuralları



\- AGENTS.md ve DEVELOPMENT\_CONTRACT.md belgeleri esas alınacaktır.

\- Ortak Entity modelleri ve veritabanı şeması korunacaktır.

\- Rol kontrollerinde AppRoles ve AppPolicies kullanılacaktır.

\- İstemci ve sunucu tarafında form doğrulaması yapılacaktır.

\- Kullanıcıların yetkisiz kayıtlara erişmesi engellenecektir.

\- Randevu ve muayene iş kurallarında ortak servisler kullanılacaktır.

\- Tıbbi geçmişin korunması için ortak silme politikası uygulanacaktır.



\## 6. Kabul Kriterleri



\- Yetkilendirilmiş ve veritabanına bağlı CRUD işlemleri.

\- Geçersiz verilerin reddedilmesi.

\- Mobil uyumlu ve tutarlı arayüz.

\- Başarılı build ve ilgili otomatik testler.

\- Klinik dalında anlamlı commitler ve Pull Request üzerinden entegrasyon.



\## 7. Başlangıç Durumu — 03.12.2026



\- .NET 10 SDK hazır.

\- Clinic çalışma dalı hazır.

\- Proje derlemesi başarılı: 2/2.

\- SQLite başlangıç migration işlemi başarılı.

\- Otomatik testler başarılı: 11/11.

\- Web uygulaması yerel ortamda çalışıyor.

\- GitHub yazma yetkisi bekleniyor.



Bu belge geliştirme planıdır. Listelenen modüllerin tamamlandığı anlamına gelmez. Sayfa ve servis entegrasyonları ortak geliştirme sözleşmesine göre gerçekleştirilecektir.

