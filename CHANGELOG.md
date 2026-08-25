# Değişiklik Günlüğü

## 0.6.1 Demo — Done Biti, Tek Tıklama ve Geri Al

- Timer bitinin kullanıcı arayüzündeki adı `Done biti` olarak değiştirildi; standart IEC kodundaki `.Q` korunuyor.
- Rung kartının seçim olayının START/input düğmesinin ilk tıklamasını engellemesi düzeltildi.
- START kontağı artık tek fare tıklamasında gecikmeden `0` ile `1` arasında değişiyor.
- Üst çubuğa Geri al düğmesi ve `Ctrl+Z` kısayolu eklendi.
- Eleman/rung ekleme, silme, taşıma, paralel kol, isim ve özellik değişiklikleri için 100 adımlık geri alma geçmişi eklendi.

## 0.6.0 Demo — TON Timer

- Son eleman ile sağ güç rayı arasındaki boşluk kaldırıldı; hat artık raya kesintisiz bağlanıyor.
- Ayarlanabilir PT değerine sahip TON zamanlayıcısı eklendi.
- Timer Done bitini izleyen NO ve NC kontak seçenekleri eklendi.
- Timer kartında canlı IN/Done durumu ile ET/PT süreleri gösteriliyor.
- TON simülasyonu 100 ms tarama aralığıyla çalışıyor ve giriş kesildiğinde sıfırlanıyor.
- Structured Text çıktısına IEC 61131-3 `TON` bloğu ve `.Q` kullanımı eklendi.
- Arduino çıktısına taşmasız `millis()` tabanlı TON mantığı eklendi.

## 0.5.0 — LADDER.KSE Arayüzü

- Ürün adı LADDER.KSE olarak yenilendi ve çalıştırılabilir dosya `LadderKSE.exe` oldu.
- Arayüz, klasik mühendislik IDE'lerini temel alan sade ve kompakt bir düzene geçirildi.
- Renkler nötr gri palete indirildi; yeşil ve kırmızı yalnızca canlı durum bilgileri için kullanılıyor.
- Araç kutusu, rung çalışma alanı, kod görünümü ve durum çubukları daha amaç odaklı hale getirildi.

## 0.4.2 — LOW Sensör Aralığı Düzeltmesi

- LOW sensörü `%0–20` aralığında `1`, `%20` üzerindeyken `0` olacak şekilde düzeltildi.
- HIGH sensörü `%80–100` aralığında `1` olmaya devam ediyor.

## 0.4.1 — Sensör Etiketleri ve Satır İçi Adlandırma

- HIGH/LOW sensörüyle aynı sembol adına sahip kontakların adresi otomatik eşleniyor.
- Sensöre bağlı normal kontaklar sensörün `0/1` durumunu otomatik takip ediyor.
- Kontak, bobin, LED, motor ve sensör adları rung üzerinde çift tıklanarak düzenlenebiliyor.
- `Enter` değişikliği kaydediyor, `Esc` iptal ediyor.
- Satır içinde yeniden adlandırma sonrası çıkış ve sensör eşlemeleri anında güncelleniyor.

## 0.4.0 — Paralel Kollar ve Seviye Sensörleri

- Seçili ana kontağın altına paralel kol ekleme eklendi.
- Mühürleme devresi için rung çıkışını kullanan NO kontak otomatik oluşturuluyor.
- Paralel kollar simülasyon ve kod üretiminde `OR`, kol içindeki kontaklar `AND` olarak değerlendiriliyor.
- Paralel kol elemanlarını ekleme, taşıma, silme ve JSON olarak kaydetme desteği eklendi.
- LOW ve HIGH seviye sensörleri eklendi.
- Ayarlanabilir `0–100%` depo seviyesi simülasyonu eklendi.
- LOW sensörü `%20` ve altında, HIGH sensörü `%80` ve üzerinde otomatik `1` oluyor.

## 0.3.1 — Otomatik Sinyal Eşleme

- Aynı sembol adına sahip çıkış ve kontakların PLC adresleri otomatik eşleniyor.
- Çıkışa bağlı kontaklar bobinin `0/1` durumunu otomatik takip ediyor.
- Çıkış geri-bildirim zincirleri simülasyon taramasında kararlı duruma kadar değerlendiriliyor.
- Bağlı çıkış kontaklarının elle değiştirilmesi engellendi ve bağlantı bilgisi eklendi.
- Structured Text ve Arduino kod üretimi, çıkış kontağı geri-bildirimlerini destekleyecek şekilde güncellendi.

## 0.3.0 — Simülasyon ve Çıkış Aygıtları

- Belirgin Simülasyonu Başlat/Durdur düğmesi eklendi.
- Giriş ve bobinlerin 0/1 durumu daha açık ve renkli hale getirildi.
- Çıkış etiketi enerjilendiğinde yanıp sönen LED eklendi.
- Çıkış etiketi enerjilendiğinde dönen motor eklendi.
- İngilizce ve Türkçe arayüz eklendi; başlangıç dili İngilizce yapıldı.
- Kaynaklar ve bağımsız Windows x64 paketi v0.3.0 olarak güncellendi.

## 0.2.0 — Serbest Editör

- Birden fazla rung oluşturma ve silme eklendi.
- Rung içine istenilen sayıda NO/NC kontak ve bobin ekleme eklendi.
- Eleman sıralama, silme, sembol adı ve PLC adresi düzenleme eklendi.
- Tüm rung'ları değerlendiren canlı simülasyon eklendi.
- Bobin çıkış monitörü eklendi.
- Çoklu rung'lardan Structured Text ve Arduino C üretimi eklendi.
- Projeyi JSON biçiminde kaydetme/açma eklendi.

## 0.1.0 — İlk Prototip

- Tek START butonu ve tek MOTOR bobini simülasyonu.
- NO/NC kontak seçimi.
- Structured Text ve Arduino C kod çıktısı.
