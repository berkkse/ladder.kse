# LADDER.KSE

LADDER.KSE, Windows üzerinde çalışan sade ve amaç odaklı bir ladder diyagram editörü ve simülatörüdür. Rung oluşturabilir; NO/NC kontak, seviye sensörü, bobin, LED ve motor çıkışları ekleyebilir; girişleri canlı olarak değiştirebilir ve hazırladığınız devreden otomatik program kodu üretebilirsiniz. Uygulama İngilizce açılır ve üst menüden Türkçeye geçirilebilir.

## Özellikler

- İstenilen sayıda rung oluşturma ve silme
- Rung içine NO kontak, NC kontak, bobin, LED ve motor ekleme
- Elemanları rung içinde sağa/sola taşıma
- Sembol adı ve PLC adresini düzenleme
- Aynı adrese sahip kontakların ortak giriş durumunu kullanması
- Aynı sembol adına sahip bobin/çıkış ve kontakların adresini otomatik eşleme
- Bobin adını taşıyan kontakların çıkışın `0/1` durumunu otomatik takip etmesi
- Seçili kontağın altına paralel kol ekleme ve mühürleme devresi kurma
- Paralel kol içinde seri kontak ekleme, taşıma ve silme
- Ayarlanabilir saniye cinsinden PT değerine sahip TON (on-delay) timer
- Timer `Done` bitini izleyen otomatik bağlı NO ve NC kontaklar
- Simülasyonda canlı `IN`, `ET`, `PT` ve `Done` timer durumları
- Depo seviyesi simülasyonu (`0–100%`)
- Seviyeye göre otomatik çalışan LOW (`%0–20`) ve HIGH (`%80–100`) sensörleri
- LOW/HIGH sensörüyle aynı etiketi alan kontakların sensör adresini ve `0/1` durumunu otomatik takip etmesi
- Rung üzerindeki eleman adına çift tıklayıp `Enter` ile satır içinde yeniden adlandırma
- Açık **Simülasyonu Başlat/Durdur** kontrolü
- Girişlerde renkli `0 · LOW · KAPALI` / `1 · HIGH · AÇIK` göstergesi
- Bobin üzerinde açık `0 · OFF` / `1 · ON` durumu
- Çıkış etiketi enerjilendiğinde yanıp sönen LED ve dönen motor animasyonu
- İngilizce ve Türkçe arayüz; başlangıç dili İngilizce
- Klasik mühendislik yazılımlarını temel alan kompakt ve nötr renkli masaüstü arayüzü
- Structured Text (IEC 61131-3 mantığı) üretimi
- Arduino C kodu üretimi
- Üretilen kodu panoya kopyalama veya dosyaya kaydetme
- Projeyi `.ladder.json` biçiminde kaydetme ve yeniden açma
- Klavye kısayolları: `Ctrl+S` kaydet, `Delete` seçili elemanı sil
- Üst çubukta **Geri al** düğmesi ve `Ctrl+Z` ile son 100 tasarım değişikliğini geri alma

## Programı çalıştırma

Hazır Windows x64 paketi GitHub deposunun **Releases** bölümünden indirilir. Paket bağımsızdır; ayrıca .NET kurulumu gerektirmez. Kaynak klasörünün yerel kopyasında program `release/LadderKSE.exe` konumundadır.

## Kaynak koddan çalıştırma

Gereksinimler:

- Windows 10 veya Windows 11
- .NET 10 SDK

```powershell
dotnet run --project src/LadderLab.Desktop/LadderLab.Desktop.csproj
```

Release derlemesi:

```powershell
dotnet build src/LadderLab.Desktop/LadderLab.Desktop.csproj -c Release
```

Tek dosyalık bağımsız Windows paketi:

```powershell
dotnet publish src/LadderLab.Desktop/LadderLab.Desktop.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None -p:DebugSymbols=false
```

## Kullanım

1. Bir rung seçin veya **Yeni rung** düğmesiyle oluşturun.
2. Araç kutusundan **NO kontak**, **NC kontak**, **Bobin**, **LED** veya **Motor** ekleyin.
3. Elemanı seçerek sembol adını ve PLC adresini değiştirin.
   Aynı sembol adını bir bobin/çıkış ve kontakta kullanırsanız kontak adresi otomatik eşlenir.
4. Üst çubuktan **Start Simulation / Simülasyonu Başlat** düğmesine basın.
5. Kontak kartındaki açık `0/1` düğmesiyle girişleri değiştirin; çıkışları ve animasyonları izleyin.
   Mühürleme için START kontağını seçip **Paralel kol** ekleyin; rung'daki çıkış kontağa otomatik atanır.
   Seviye uygulamalarında LOW/HIGH sensörlerini ekleyip depo seviyesi sürgüsünü hareket ettirin.
   Gecikmeli çalışma için bir rung'a **TON timer** ekleyin, özelliklerden PT süresini saniye cinsinden ayarlayın ve başka bir rung'da aynı etikete bağlı **Done biti NO/NC** kontağını kullanın.
6. Sağ panelden Structured Text veya Arduino C kodunu alın.
7. **Save project / Projeyi kaydet** ile çalışmanızı daha sonra açmak üzere saklayın.

## Proje yapısı

```text
ladder-kse/
├─ src/LadderLab.Desktop/   WPF kaynak kodları
├─ release/                 Hazır Windows programı
├─ examples/                Örnek ladder projeleri
├─ docs/                    Tanıtım görselleri
├─ LadderKSE.slnx           Visual Studio çözümü
└─ CHANGELOG.md             Sürüm notları
```

## Mevcut sınırlar

- Bu sürüm seri elemanları ve kontak altındaki paralel kolları destekler.
- Demo sürümünde yalnızca TON zamanlayıcısı vardır; TOF ve TP henüz eklenmemiştir.
- Sayıcılar ve SET/RESET bobinleri henüz eklenmemiştir.
- Üretilen kod gerçek bir PLC'ye yüklenmeden önce hedef donanımın adresleme kurallarına göre doğrulanmalıdır.

## Lisans

Depo henüz bir açık kaynak lisansı içermiyor. GitHub'da yayımlamadan önce kullanım amacınıza uygun bir lisans (örneğin MIT, Apache-2.0 veya GPL-3.0) seçmeniz önerilir.
