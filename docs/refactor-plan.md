# PodcastRecorder refactor planı

Bu belge, PodcastRecorder deposunda yapılacak yapısal temizliği **küçük, sıralı ve her biri tek başına
derlenip çalışan adımlar** hâlinde anlatır. Başka bir yapay zekanın (ör. DeepSeek) adımları tek tek,
yorum gerektirmeden uygulayabilmesi için yazılmıştır.

Hazırlandığı an: 16 Aralık 2026, `main` = `ada8b9d` (Release 0.0.21).
O anki temel durum: `dotnet build -c Release` uyarısız ve hatasız, `dotnet test -c Release` **241 test geçiyor**.

---

## 0. Uygulayıcı için kurallar (her adımda geçerli)

1. **Davranış değişmez.** Bu bir refactor'dür: kullanıcının gördüğü hiçbir metin, ayar dosyası
   alanı, varsayılan değer, kısayol, dosya adı veya ses çıktısı değişmemeli. Bir adım davranışı
   değiştirmek zorundaysa durun ve sorun.
2. **Sırayı bozmayın.** Adımlar birbirine dayanır. Bir adımın kabul kriterleri sağlanmadan sonrakine geçmeyin.
3. **Her adım = tek commit.** Commit mesajı İngilizce, kısa ve emir kipinde olsun
   (ör. `Move shared view models into PodcastRecorder.Presentation`). Bir adım bitince derleme ve testler
   yeşil değilse commit etmeyin.
4. **Dosya taşırken `git mv` kullanın**, böylece geçmiş korunur. Taşıma ile içerik değişikliğini mümkünse
   aynı adımda ama ayrı düşünerek yapın: önce taşı, derle, sonra düzenle.
5. **Namespace'leri değiştirmeyin** (aksi açıkça yazılmadıkça). Kod `PodcastRecorder.App.ViewModels`,
   `PodcastRecorder.App.Services`, `PodcastRecorder.App.Localization` namespace'lerinde kalır; XAML'deki
   `xmlns` tanımları bu sayede bozulmaz.
6. **Kaynak anahtarları (resx key) yeniden adlandırılmaz.** `Strings.resx` (Türkçe, nötr dil) ve
   `Strings.en.resx` (İngilizce) her zaman aynı anahtarları ve aynı `{0}` yer tutucularını içermelidir;
   `LocalizationTests` bunu denetler.
7. **İki arayüz birlikte güncellenir.** WPF (`src/PodcastRecorder.App`, yalnızca Windows) ve Avalonia
   (`src/PodcastRecorder.Avalonia`, Windows/Linux/macOS) aynı view model'leri kullanır. Bir view model'in
   public API'si değişirse **iki** projenin XAML'i ve code-behind'ı da güncellenir.
8. `Directory.Build.props` içinde `TreatWarningsAsErrors=true` ve `Nullable=enable` açıktır. Uyarıyı
   bastırmak için `#pragma` veya `NoWarn` eklemeyin; uyarının nedenini düzeltin.
9. Yeni paket sürümü eklemeyin, mevcut paketleri yükseltmeyin (bu planın konusu değil).
   Tek istisna adım 4'te açıkça yazılan `System.Security.Cryptography.ProtectedData` referansıdır.
10. Yorumlar ve XML doc'lar İngilizcedir (depodaki mevcut üslup). Kullanıcıya görünen metinler yalnızca
    resx dosyalarındadır.

### Her adımdan sonra çalıştırılacak standart doğrulama

Depo kökünde (PowerShell):

```powershell
dotnet build -c Release
```

```powershell
dotnet test -c Release --no-build
```

Beklenen: `0 Warning(s)`, `0 Error(s)`, testlerde `Failed: 0` ve toplam test sayısı **önceki adımdakinden
az olmamalı** (yeni testler eklendikçe artar).

**Açılış duman testi** (arayüze dokunan her adımdan sonra; iki uygulama da 10 saniye açık kalmalı):

```powershell
$apps = @('src/PodcastRecorder.App/bin/Release/net11.0-windows/PodcastRecorder.exe', 'src/PodcastRecorder.Avalonia/bin/Release/net11.0/PodcastRecorder.Avalonia.exe'); foreach ($exe in $apps) { $p = Start-Process $exe -PassThru; Start-Sleep 10; if ($p.HasExited) { throw "$exe açılışta kapandı (çıkış kodu $($p.ExitCode))" }; Stop-Process $p.Id; "$exe tamam" }
```

Mümkünse pencereyi gözle de kontrol edin: Kayıt ve Düzenle sekmeleri açılıyor, dil Türkçe↔İngilizce
değiştirilebiliyor, tema Açık↔Koyu değiştirilebiliyor.

---

## 1. Mevcut durumun özeti

| Konu | Bulgu | Yer |
|---|---|---|
| Paylaşılan kod "linkli derleme" ile | Avalonia projesi, WPF projesindeki view model'leri ve 8 servis dosyasını `<Compile Include="..\PodcastRecorder.App\...">` ile kendi içine derliyor; resx'ler de linkli. Paylaşılan kod ayrı bir derleme (assembly) değil, bu yüzden test projesi view model'lere hiç erişemiyor. | `src/PodcastRecorder.Avalonia/PodcastRecorder.Avalonia.csproj` |
| Aynı adlı iki `ThemeService` | `MainViewModel` statik `ThemeService.Options/Apply` çağırıyor; WPF ve Avalonia'da aynı ad ve aynı API ile iki ayrı sınıf var. `AppTheme` ve `ThemeOption` iki yerde kopya. | `src/PodcastRecorder.App/Services/ThemeService.cs`, `src/PodcastRecorder.Avalonia/Services/ThemeService.cs`, `MainViewModel.cs:94-99` |
| View model platform koduna bağlı | `MainViewModel` ses arka ucu verilmezse `new WasapiBackend()` oluşturuyor; `Process.Start` ile klasör/URL/dosya açma üç view model'e dağılmış. | `MainViewModel.cs:44`, `MainViewModel.cs:742-757`, `MainViewModel.Update.cs:52-60`, `AiViewModel.cs:253-259`, `EditViewModel.cs:744-748` |
| Çok büyük view model'ler | `MainViewModel.cs` 929 satır (cihazlar, mikrofonlar, mikser, kayıt başlat/durdur, normalize, etiket, bölüm, ayar kaydı). `EditViewModel.cs` 854 satır; analiz hattı (sessizlik → Whisper → kesim inceltme → nefes) doğrudan view model içinde. | `src/PodcastRecorder.App/ViewModels/` |
| Ayar sınıfları tek dosyada | 8 sınıf tek dosyada. | `src/PodcastRecorder.App/Services/AppSettings.cs` |
| Çok büyük XAML'ler | WPF `MainWindow.xaml` 1142, Avalonia `MainWindow.axaml` 885 satır; sekmeler ve paneller tek dosyada. | iki `MainWindow` |
| Ses kaynağı zinciri kopyası | `ReducedFile → DenoisedFile → MaskedFile` zinciri iki yerde birebir aynı yazılmış. | `EditExporter.cs:103-107`, `EpisodeMaster.cs:102-107` |
| Yardım penceresi kopyası | Kısayol yardım penceresi iki code-behind'da ayrı ayrı kodla kuruluyor (metin zaten resx'te). | WPF `MainWindow.xaml.cs:86-116`, Avalonia `MainWindow.axaml.cs:117-169` |
| Testler | 241 test, hepsi `PodcastRecorder.Audio.Tests` içinde ve yalnızca Audio/Speech'e bakıyor. View model ve ayar kodunun testi yok. | `tests/` |

İyi durumda olan ve **dokunulmayacak** kısımlar: ses motoru (`PodcastRecorder.Audio`), kodlayıcılar,
FLAC/MP4 bölüm yazıcıları, PortAudio arka ucu, kurulum projeleri (MSI/MSIX), CI'nin genel yapısı.

## 2. Hedef yapı

```
src/
  PodcastRecorder.Audio/            (değişmez; yalnızca adım 12'de küçük bir yardımcı eklenir)
  PodcastRecorder.Audio.PortAudio/  (değişmez)
  PodcastRecorder.Speech/           (adım 8'de CutAnalyzer eklenir)
  PodcastRecorder.Presentation/     YENİ  net11.0 sınıf kütüphanesi
      ViewModels/   Services/ (platformsuz olanlar)   Localization/ (Loc.cs + Strings*.resx)
  PodcastRecorder.App/              WPF: yalnızca görünümler + WPF'e özel servisler
  PodcastRecorder.Avalonia/         Avalonia: yalnızca görünümler + Avalonia'ya özel servisler
tests/
  PodcastRecorder.Audio.Tests/          (mevcut)
  PodcastRecorder.Presentation.Tests/   YENİ  view model ve ayar testleri
```

Bağımlılık yönü: `App`/`Avalonia` → `Presentation` → `Speech` → `Audio`. `Presentation` hiçbir UI
çerçevesine (WPF, Avalonia) referans vermez; platforma özel her şey bir arayüz arkasından verilir
(`IFileDialogs`, `ILiveSettingsDialog` zaten böyle; bunlara `IThemeService` ve `IShellService` eklenir).

## 3. Adımlar

Özet sıra:

| # | Adım | Risk |
|---|---|---|
| 1 | Temel durumu doğrula | yok |
| 2 | Tema seçeneklerini paylaşılan dosyaya al, `IThemeService` ekle | düşük |
| 3 | Ses arka ucunu zorunlu parametre yap | düşük |
| 4 | Klasör/URL/dosya açmayı `IShellService` arkasına al | düşük |
| 5 | `PodcastRecorder.Presentation` projesini kur, paylaşılan kodu taşı | **orta** |
| 6 | `PodcastRecorder.Presentation.Tests` projesini kur | düşük |
| 7 | `AppSettings.cs`'i dosyalara böl | düşük |
| 8 | Kesim analizini `CutAnalyzer`'a taşı | orta |
| 9 | `EditViewModel`'i partial dosyalara böl | düşük |
| 10 | `MainViewModel`'i partial dosyalara böl | düşük |
| 11 | Kayıt hedeflerini `RecordingPlan`'a çıkar | orta |
| 12 | Düzenleme kaynak zincirini tek yardımcıya topla | düşük |
| 13 | Yardım penceresi metnini/başlığını tek yerden besle | düşük |
| 14a–14d | XAML'leri UserControl'lere böl (WPF + Avalonia) | **orta** |
| 15 | Son kontrol, README/CI güncellemesi | düşük |

---

### Adım 1 — Temel durumu doğrula

**Amaç:** Başlangıç noktasının yeşil olduğunu kanıtlamak ve test sayısını kaydetmek.

**Etkilenen dosyalar:** yok.

**Değişiklikler:** yok. Sadece komutları çalıştırın.

```powershell
git status
```

```powershell
dotnet build -c Release
```

```powershell
dotnet test -c Release --no-build
```

Ardından açılış duman testi (bölüm 0).

**Kabul kriterleri:** çalışma ağacı temiz; build 0 uyarı/0 hata; testler 241/241 geçiyor (sayı farklıysa
o sayıyı not edip temel olarak kullanın); iki uygulama da 10 saniye açık kalıyor.

**Commit:** yok.

---

### Adım 2 — Tema seçeneklerini paylaşılan dosyaya al, `IThemeService` ekle

**Amaç:** `MainViewModel`'in, her uygulamada ayrı yazılmış aynı adlı statik `ThemeService` sınıfına derleme
anında bağlı olmasını kaldırmak. Bu, adım 5'teki proje ayrımının ön koşulu.

**Etkilenen dosyalar:**
- yeni: `src/PodcastRecorder.App/Services/ThemeOptions.cs`
- `src/PodcastRecorder.App/Services/ThemeService.cs` (WPF)
- `src/PodcastRecorder.Avalonia/Services/ThemeService.cs`
- `src/PodcastRecorder.App/ViewModels/MainViewModel.cs`
- `src/PodcastRecorder.App/App.xaml.cs`, `src/PodcastRecorder.Avalonia/App.axaml.cs`
- `src/PodcastRecorder.Avalonia/PodcastRecorder.Avalonia.csproj` (yeni dosyayı linkli derlemeye ekle)

**Değişiklikler:**
1. `ThemeOptions.cs` oluşturun (namespace `PodcastRecorder.App.Services`). İçine iki `ThemeService.cs`
   dosyasından **kesip** taşıyın:
   - `public enum AppTheme { System, Light, Dark }` (XML doc'u platformdan bağımsız yazın:
     "Follows the system's light or dark setting.")
   - `public sealed record ThemeOption(AppTheme Theme, string NameKey) { public string Name => Loc.T(NameKey); }`
   - Yeni: `public static class ThemeOptions { public static IReadOnlyList<ThemeOption> All { get; } = [ new(AppTheme.System, "Theme_System"), new(AppTheme.Light, "Theme_Light"), new(AppTheme.Dark, "Theme_Dark") ]; }`
   - Yeni: `public interface IThemeService { void Apply(AppTheme theme); }`
2. İki `ThemeService.cs` dosyasında: enum, record ve `Options` listesini silin. Sınıfı statik olmaktan
   çıkarın: `public sealed class ThemeService : IThemeService`. Statik alanlar (WPF'te `_theme`, `_isDark`,
   `_hooked`) örnek alanı olur; statik yardımcı metotlar (DWM çağrıları vb.) `private static` kalabilir.
   `Apply` örnek metodu olur ve içeriği aynen kalır.
3. `MainViewModel`:
   - Kurucuya `IThemeService theme` parametresi ekleyin ve `_theme` alanında saklayın. Parametre sırası:
     `(SettingsStore settingsStore, IFileDialogs dialogs, ILiveSettingsDialog liveDialog, IThemeService theme, IAudioBackend? audio = null)`.
   - `public static IReadOnlyList<ThemeOption> Themes => ThemeOptions.All;`
   - `SelectedTheme = ThemeOptions.All.FirstOrDefault(...) ?? ThemeOptions.All[0];`
   - `partial void OnSelectedThemeChanged(ThemeOption value) => _theme.Apply(value.Theme);`
   - **Dikkat:** `SelectedTheme` kurucuda atanırken `OnSelectedThemeChanged` tetiklenir; bu yüzden `_theme`
     alanı `SelectedTheme` atamasından **önce** doldurulmalı.
4. `App.xaml.cs` (WPF) ve `App.axaml.cs` (Avalonia): `new MainViewModel(..., new ThemeService(), ...)`.
5. `PodcastRecorder.Avalonia.csproj` içindeki linkli `Compile Include` listesine
   `..\PodcastRecorder.App\Services\ThemeOptions.cs` ekleyin.
6. Kodda başka `ThemeService.Options` veya statik `ThemeService.Apply` kullanımı kalmadığını kontrol edin:

```powershell
git grep -n "ThemeService\.\(Options\|Apply\)" -- src
```

**Kabul kriterleri:** grep sonuç vermiyor; `AppTheme`/`ThemeOption` depoda tek bir yerde tanımlı; tema
seçimi iki uygulamada da eskisi gibi çalışıyor (Açık/Koyu/Sistem); ayar dosyasındaki `Theme` alanı aynı.

**Doğrulama:** standart doğrulama + açılış duman testi + elle tema değiştirme.

---

### Adım 3 — Ses arka ucunu zorunlu parametre yap

**Amaç:** `MainViewModel`'in Windows'a özel `WasapiBackend`'i kendisinin oluşturmasını kaldırmak; arka ucu
her zaman uygulama versin (Avalonia zaten veriyor).

**Etkilenen dosyalar:** `MainViewModel.cs`, `src/PodcastRecorder.App/App.xaml.cs`, `src/PodcastRecorder.Avalonia/App.axaml.cs`.

**Değişiklikler:**
1. `MainViewModel` kurucusunda `IAudioBackend? audio = null` → `IAudioBackend audio`; `_devices = audio;`.
   `<param name="audio">` açıklamasını "The sound system: WASAPI on Windows, PortAudio elsewhere; chosen by the app." yapın.
2. WPF `App.xaml.cs`: `new MainViewModel(settingsStore, new FileDialogs(), new LiveSettingsDialog(), new ThemeService(), new WasapiBackend())`
   (`using PodcastRecorder.Audio.Devices;` ekleyin).
3. Avalonia `App.axaml.cs`: çağrıyı yeni parametre sırasına göre düzeltin (`CreateAudioBackend()` aynen kalır).

**Kabul kriterleri:** `git grep -n "new WasapiBackend" -- src/PodcastRecorder.App/ViewModels` sonuç vermiyor.

**Doğrulama:** standart doğrulama + açılış duman testi (WPF'te cihaz listeleri dolu geliyor).

---

### Adım 4 — Klasör/URL/dosya açmayı `IShellService` arkasına al

**Amaç:** `Process.Start` çağrılarını view model'lerden çıkarıp tek bir platform servisine toplamak;
view model'leri test edilebilir yapmak.

**Etkilenen dosyalar:**
- yeni: `src/PodcastRecorder.App/Services/IShellService.cs`, `src/PodcastRecorder.App/Services/ShellService.cs`
- `MainViewModel.cs`, `MainViewModel.Update.cs`, `AiViewModel.cs`, `EditViewModel.cs`
- iki `App` başlangıç dosyası, `PodcastRecorder.Avalonia.csproj` (iki yeni dosyayı linke ekle)

**Değişiklikler:**
1. `IShellService.cs`:
   ```csharp
   namespace PodcastRecorder.App.Services;

   /// <summary>Opens things outside the app: folders, files and web pages.</summary>
   public interface IShellService
   {
       /// <summary>Opens <paramref name="folder"/> in the file manager, with <paramref name="file"/> selected where the platform can.</summary>
       void RevealInFolder(string folder, string? file);

       /// <summary>Opens <paramref name="path"/> with its default app.</summary>
       void OpenFile(string path);

       /// <summary>Opens <paramref name="url"/> in the browser.</summary>
       void OpenUrl(string url);
   }
   ```
2. `ShellService.cs` (`public sealed class ShellService : IShellService`): gövdeleri **aynen** taşıyın:
   - `RevealInFolder` ← `MainViewModel.RevealInFolder` (MainViewModel.cs:742-757)
   - `OpenUrl` ← `MainViewModel.OpenUrl` (MainViewModel.Update.cs:52-60), try/catch dahil
   - `OpenFile` ← `AiViewModel.OpenTranscript` içindeki `Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })`.
     Windows dışı için davranışı değiştirmemek adına aynı çağrıyı koruyun.
3. `MainViewModel` kurucusuna `IShellService shell` ekleyin (`IThemeService`'ten sonra, `IAudioBackend`'ten önce).
   `Ai` ve `Edit` view model'lerine de kurucu parametresi olarak geçirin.
4. Çağrı yerlerini değiştirin: `MainViewModel.OpenRecordingFolder`, `MainViewModel.Update` içindeki
   indirme/"Neler yeni" komutları, `AiViewModel.OpenTranscript`, `EditViewModel.RevealExport`
   (`MainViewModel.RevealInFolder(...)` yerine `_shell.RevealInFolder(...)`).
5. Eski statik `RevealInFolder` ve `OpenUrl` metotlarını silin. Code-behind'larda bunlara referans varsa
   (`git grep -n "RevealInFolder\|OpenUrl" -- src` ile bakın) onları da servise yönlendirin.
6. İki uygulamada `new ShellService()` oluşturup `MainViewModel`'e verin.

**Kabul kriterleri:** `git grep -n "Process\.Start" -- src/PodcastRecorder.App/ViewModels` sonuç vermiyor;
"Kayıt klasörünü aç", "Dışa aktarılan dosyayı göster", "Dökümü aç" ve güncelleme çubuğundaki "İndir/Neler yeni"
eskisi gibi çalışıyor.

**Doğrulama:** standart doğrulama + açılış duman testi + Kayıt klasörünü aç düğmesine bir kez basın.

---

### Adım 5 — `PodcastRecorder.Presentation` projesini kur ve paylaşılan kodu taşı

**Amaç:** Linkli derlemeyi bitirmek. View model'ler, platformsuz servisler ve uygulama metinleri tek bir
gerçek sınıf kütüphanesinde olsun; WPF ve Avalonia ona proje referansı versin.

**Etkilenen dosyalar:**
- yeni: `src/PodcastRecorder.Presentation/PodcastRecorder.Presentation.csproj`
- taşınacaklar (`git mv`, klasör yapısı korunarak `src/PodcastRecorder.App/X` → `src/PodcastRecorder.Presentation/X`):
  - `ViewModels/*.cs` (hepsi)
  - `Services/AppSettings.cs`, `SettingsStore.cs`, `SpeechProviders.cs`, `Secrets.cs`, `SecretKeyFile.cs`,
    `IFileDialogs.cs`, `ILiveSettingsDialog.cs`, `UpdateChecker.cs`, `ThemeOptions.cs`, `IShellService.cs`, `ShellService.cs`
  - `Localization/Loc.cs`, `Localization/Strings.resx`, `Localization/Strings.en.resx`
- WPF'te **kalanlar:** `App.xaml(.cs)`, pencereler, `Controls/`, `Themes/`, `Localization/TExtension.cs`,
  `Services/ButtonAssist.cs`, `FileDialogs.cs`, `LiveSettingsDialog.cs`, `PasswordBoxAssist.cs`, `ThemeService.cs`.
- `PodcastRecorder.slnx`, `src/PodcastRecorder.App/PodcastRecorder.App.csproj`,
  `src/PodcastRecorder.Avalonia/PodcastRecorder.Avalonia.csproj`,
  `tests/PodcastRecorder.Audio.Tests/PodcastRecorder.Audio.Tests.csproj`,
  `tests/PodcastRecorder.Audio.Tests/LocalizationTests.cs`

**Değişiklikler:**
1. Yeni csproj:
   ```xml
   <Project Sdk="Microsoft.NET.Sdk">

     <!-- The view models, settings and texts shared by the WPF and the Avalonia app. No UI framework here. -->
     <PropertyGroup>
       <TargetFramework>net11.0</TargetFramework>
       <!-- Keeps the namespaces and the resource name PodcastRecorder.App.Localization.Strings that Loc reads. -->
       <RootNamespace>PodcastRecorder.App</RootNamespace>
       <!-- Strings.resx is Turkish; Strings.en.resx becomes the en satellite assembly. -->
       <NeutralLanguage>tr</NeutralLanguage>
     </PropertyGroup>

     <ItemGroup>
       <PackageReference Include="CommunityToolkit.Mvvm" Version="8.4.2" />
       <PackageReference Include="System.Security.Cryptography.ProtectedData" Version="11.0.0" />
     </ItemGroup>

     <ItemGroup>
       <ProjectReference Include="..\PodcastRecorder.Audio\PodcastRecorder.Audio.csproj" />
       <ProjectReference Include="..\PodcastRecorder.Speech\PodcastRecorder.Speech.csproj" />
     </ItemGroup>

     <ItemGroup>
       <InternalsVisibleTo Include="PodcastRecorder" />
       <InternalsVisibleTo Include="PodcastRecorder.Avalonia" />
       <InternalsVisibleTo Include="PodcastRecorder.Presentation.Tests" />
     </ItemGroup>

   </Project>
   ```
   (`PodcastRecorder` WPF uygulamasının assembly adıdır; view model'lerdeki `internal` üyeler code-behind'dan
   kullanılıyorsa böylece erişim bozulmaz.)
2. Dosyaları `git mv` ile taşıyın. **İçeriklerine dokunmayın**; namespace'ler aynı kalır.
3. `Loc.cs`'teki `new ResourceManager("PodcastRecorder.App.Localization.Strings", typeof(Loc).Assembly)`
   satırı **değişmez**: `RootNamespace=PodcastRecorder.App` + `Localization/` klasörü aynı manifest adını üretir,
   `typeof(Loc).Assembly` artık otomatik olarak yeni kütüphanedir.
4. WPF csproj: `CommunityToolkit.Mvvm` paket referansı kalabilir (XAML'de toolkit kullanılmıyorsa silin; emin
   değilseniz bırakın). Mevcut iki proje referansının yanına
   `<ProjectReference Include="..\PodcastRecorder.Presentation\PodcastRecorder.Presentation.csproj" />` ekleyin.
5. Avalonia csproj: paylaşılan kodu linkleyen **iki `Compile Include` ve bir `EmbeddedResource Include`
   satırını silin**, `System.Security.Cryptography.ProtectedData` paket referansını silin (artık
   Presentation'dan geliyor), Presentation'a proje referansı ekleyin. Dosyanın başındaki
   "shares the view models ... by compiling the same files" yorumunu "references PodcastRecorder.Presentation
   for the view models, settings and texts" olarak güncelleyin.
6. `PodcastRecorder.slnx` içindeki `/src/` klasörüne
   `<Project Path="src/PodcastRecorder.Presentation/PodcastRecorder.Presentation.csproj" />` ekleyin.
7. Test projesi: `SecretKeyFile.cs` linkini (`<Compile Include="..\..\src\PodcastRecorder.App\Services\SecretKeyFile.cs" .../>`)
   silin, yerine `PodcastRecorder.Presentation` proje referansı ekleyin. `SecretKeyFile` `internal` olduğu için
   Presentation csproj'una `<InternalsVisibleTo Include="PodcastRecorder.Audio.Tests" />` da ekleyin.
8. `LocalizationTests.ResourceFolders` içindeki `"src/PodcastRecorder.App/Localization"` →
   `"src/PodcastRecorder.Presentation/Localization"`.
9. WPF ve Avalonia'daki `TExtension.cs` dosyaları `Loc`'u kullanmaya devam eder; değişiklik gerekmez.
10. Satellite derlemeyi kontrol edin: build sonrası şu dosya oluşmalı:

```powershell
Test-Path src/PodcastRecorder.App/bin/Release/net11.0-windows/en/PodcastRecorder.Presentation.resources.dll
```

```powershell
Test-Path src/PodcastRecorder.Avalonia/bin/Release/net11.0/en/PodcastRecorder.Presentation.resources.dll
```

11. Kurulum paketleri `publish` klasörünün tamamını aldığı için (`Package.wxs` içinde `Files Include="**"`)
    ek iş gerekmez, ama bir kez doğrulayın:

```powershell
dotnet build src/PodcastRecorder.Installer -c Release
```

**Kabul kriterleri:**
- `git grep -nF "PodcastRecorder.App\" -- src/PodcastRecorder.Avalonia/PodcastRecorder.Avalonia.csproj tests/PodcastRecorder.Audio.Tests/PodcastRecorder.Audio.Tests.csproj` sonuç vermiyor (linkli derleme kalmadı).
- `src/PodcastRecorder.Presentation` hiçbir `System.Windows`, `Avalonia` veya `Microsoft.Win32` `using`'i içermiyor:
  `git grep -n "System.Windows\|using Avalonia\|Microsoft.Win32" -- src/PodcastRecorder.Presentation` boş.
- İki uygulama da Türkçe açılıyor ve İngilizceye geçince metinler İngilizce görünüyor (satellite çalışıyor).
- Eski ayar dosyası (`%APPDATA%` altındaki settings JSON) aynen okunuyor.
- Test sayısı değişmedi, hepsi geçiyor; MSI build başarılı.

**Doğrulama:** standart doğrulama + açılış duman testi + dil değiştirme + MSI build.
Linux/macOS'ta CI'deki `cross-platform` işi de bu adımdan sonra yeşil olmalı (push sonrası kontrol edin).

---

### Adım 6 — `PodcastRecorder.Presentation.Tests` projesini kur

**Amaç:** View model ve ayar mantığına ilk testleri eklemek; sonraki adımların (8–11) güvenlik ağı olmak.

**Etkilenen dosyalar:**
- yeni: `tests/PodcastRecorder.Presentation.Tests/PodcastRecorder.Presentation.Tests.csproj`
- yeni: `tests/PodcastRecorder.Presentation.Tests/EditViewModelHelperTests.cs`,
  `ChannelStripTests.cs`, `JinglePadTests.cs`, `LevelMeterTests.cs`, `AppSettingsTests.cs`, `Fakes.cs`
- `PodcastRecorder.slnx`, `.github/workflows/build.yml`

**Değişiklikler:**
1. csproj, mevcut test projesinin kopyası (aynı xunit sürümleri), referans olarak yalnızca
   `src/PodcastRecorder.Presentation` (o da Audio ve Speech'i getirir). `<Using Include="Xunit" />`.
2. slnx'teki `/tests/` klasörüne ekleyin.
3. `.github/workflows/build.yml` `cross-platform` işinde `dotnet test tests/PodcastRecorder.Audio.Tests ...`
   satırının altına `- run: dotnet test tests/PodcastRecorder.Presentation.Tests --configuration Release` ekleyin.
   (Windows işi `dotnet test` ile çözümün tamamını zaten çalıştırır.)
4. `Fakes.cs`: test çiftleri — `FakeFileDialogs : IFileDialogs` (dönüş değerleri ayarlanabilir),
   `FakeShell : IShellService` (çağrıları bir listeye yazar), `FakeTheme : IThemeService`.
5. Testler (her biri `[Fact]` veya `[Theory]`; yalnızca mevcut davranışı sabitler, hiçbir şeyi değiştirmez):
   - `EditViewModel.Deduplicate`: çakışan iki bölgeden birinin atıldığını; çakışmayanların kaldığını.
   - `EditViewModel.FormatTime`: 0 s, 59 s, 61 s, 1 saat üstü örnekler (beklenen değerleri mevcut koddan okuyun).
   - `EditViewModel.IsLossy`: `.mp3/.m4a/.wma/.ogg/.opus` için true, `.wav/.flac` için false.
   - `EditViewModel.LatestRecording` ve `FindStems`: geçici klasörde (`Directory.CreateTempSubdirectory()`)
     sahte dosyalarla; `_yayin`/düzenlenmiş dosyaların atlandığını doğrulayın.
   - `ChannelStripViewModel.FormatGain`: 0, 1.0, 2.0 değerleri.
   - `JinglePadViewModel.ShortcutFor`: (0,0)='1', (1,0)='Q', tablo dışı için null.
   - `LevelMeterViewModel`: tepe tutma ve düşüş (sınıf `IPeakSource` gibi bir arayüz alıyorsa sahte verin;
     somut `PeakMeter` alıyorsa bu testi atlayın — refactor gerektirecek test yazmayın).
   - `AppSettings`: `SettingsStore` ile var olmayan bir dosyadan yükleme varsayılanları verir; kaydet-yükle
     tur atışında alanlar korunur (`SettingsStore` yolu parametre alıyorsa geçici dosya kullanın; almıyorsa
     yalnızca `JsonSerializer` ile tur atışı test edin).

**Kabul kriterleri:** yeni projede en az 12 test, hepsi geçiyor; toplam test sayısı 241 + yeni testler.

**Doğrulama:** standart doğrulama (`dotnet test` iki test projesini de çalıştırmalı).

---

### Adım 7 — `AppSettings.cs`'i dosyalara böl

**Amaç:** 278 satırlık, 8 sınıflı dosyayı her sınıf için bir dosyaya ayırmak.

**Etkilenen dosyalar:** `src/PodcastRecorder.Presentation/Services/AppSettings.cs` → aynı klasörde
`AppSettings.cs`, `JingleBankSettings.cs`, `AiSettings.cs`, `EditSettings.cs`, `RecordingTagsSettings.cs`,
`MicrophoneSettings.cs`, `LiveStreamSettings.cs`, `JingleSlot.cs`.

**Değişiklikler:** Saf taşıma. Sınıf gövdeleri, attribute'lar (`[JsonPropertyName]`, `[JsonIgnore]` vb.),
varsayılan değerler ve yorumlar birebir kalır. Her dosya yalnızca kendi ihtiyaç duyduğu `using`'leri alır.

**Kabul kriterleri:** `git diff --stat` sadece bu dosyaları gösterir; adım 6'daki `AppSettings` tur atışı
testi geçer; uygulama mevcut ayar dosyasını aynen okur.

**Doğrulama:** standart doğrulama.

---

### Adım 8 — Kesim analizini `CutAnalyzer`'a taşı

**Amaç:** `EditViewModel.FindCutsAsync` içindeki ses işleme hattını (sessizlik → Whisper dolgu/tekrar →
`CutRefiner` → tekilleştirme → nefes) UI'dan bağımsız, test edilebilir bir sınıfa almak. View model yalnızca
seçenekleri toplar, ilerlemeyi ve durum metnini gösterir.

**Etkilenen dosyalar:**
- yeni: `src/PodcastRecorder.Speech/Editing/CutAnalyzer.cs`
- `src/PodcastRecorder.Presentation/ViewModels/EditViewModel.cs`
- yeni test: `tests/PodcastRecorder.Audio.Tests/CutAnalyzerTests.cs`

**Değişiklikler:**
1. `CutAnalyzer.cs` (namespace `PodcastRecorder.Speech.Editing`):
   ```csharp
   public enum CutAnalysisStage { Silences, Speech, Breaths }

   public sealed record CutAnalysisProgress(CutAnalysisStage Stage, double Fraction, string? SpeechStage = null);

   public sealed record CutAnalysisOptions
   {
       public required SilenceOptions Silence { get; init; }
       public bool DetectFillers { get; init; }
       public bool DetectRepeats { get; init; }
       public bool DetectBreaths { get; init; }
       public bool ReduceNoise { get; init; }
       public IReadOnlyList<string> FillerWords { get; init; } = [];
       public string WhisperModelFolder { get; init; } = "";
       public string WhisperModel { get; init; } = "";
       public string? Language { get; init; }
       /// <summary>When Whisper fails, keep the silences instead of failing (the automatic edit).</summary>
       public bool SilencesIfWhisperFails { get; init; }
   }

   public sealed record CutAnalysisResult(TimeSpan Length, IReadOnlyList<CutRegion> Regions, string? WhisperProblem);

   public static class CutAnalyzer
   {
       public static Task<CutAnalysisResult> AnalyzeAsync(string path, CutAnalysisOptions options,
           IProgress<CutAnalysisProgress>? progress = null, CancellationToken cancellationToken = default);
   }
   ```
2. Gövde: `EditViewModel.cs:382-495` arasındaki `try` bloğunun **hesaplama kısmını** buraya taşıyın:
   `Task.Run` ile sessizlik tespiti, `FillerDetector` ile Whisper, `RepeatMatcher`, kelime aralıkları,
   `CutRefiner.RefineFile`, tekilleştirme, `BreathDetector`. İlerleme oranları aynı kalmalı
   (Whisper varsa sessizlik payı 0.1, yoksa 1; nefes aşaması kendi 0–1 aralığını raporlar).
   `OrderBy(r => r.Start)` sıralaması sonuçta yapılır.
3. `EditViewModel.Deduplicate` ve onun kullandığı `Overlap` `CutAnalyzer`'a `internal static` olarak taşınır;
   `EditViewModel`'de aynı adlı `internal static` metot `CutAnalyzer.Deduplicate`'e yönlendiren tek satır olarak
   kalır (adım 6'daki testler bozulmasın). `PodcastRecorder.Speech.csproj`'taki `InternalsVisibleTo` listesine
   `PodcastRecorder.Presentation` ekleyin.
4. `EditViewModel.FindCutsAsync` artık: dosya var mı kontrolü, UI durumunun sıfırlanması (`Cuts.Clear()`,
   `IsAnalyzing`, `Status`), seçeneklerin `CutAnalysisOptions`'a doldurulması
   (`WhisperModelFolder = SpeechProviders.WhisperModelFolder`), `IProgress<CutAnalysisProgress>` ile
   `Progress`/`Status` güncellemesi (aşamaya göre `Edit_FindingSilences`, `Ai_Progress`, `Edit_FindingBreaths`
   metinleri — **aynı anahtarlar, aynı sırada**), sonucu `Cuts`'a doldurma ve aynı `catch`/`finally` blokları.
   `_whisperProblem = result.WhisperProblem`.
5. `CutAnalyzerTests`: mevcut `AutoEditTests`/`EditingTests`'teki sentetik ses üretme yardımcılarını kullanarak
   (Whisper'sız) en az iki test: sessizlik bulunur; `DetectBreaths=true` iken nefes bölgeleri diğer
   bölgelerle çakışmaz. Whisper modeli gerektiren test yazmayın.

**Kabul kriterleri:** `EditViewModel.cs` içinde `SilenceDetector`, `FillerDetector`, `CutRefiner`,
`BreathDetector`, `RepeatMatcher` doğrudan çağrılmıyor (`git grep` ile kontrol); Düzenle sekmesinde
"Analiz et" ve "Otomatik kurgula" bir WAV dosyası üzerinde eskisiyle aynı sayıda kesim buluyor.

**Doğrulama:** standart doğrulama + elle: bir kayıt seçip yalnızca sessizlik algılamayla "Analiz et"; bulunan
kesim sayısını adımdan önce ve sonra karşılaştırın (adımdan önce not alın).

---

### Adım 9 — `EditViewModel`'i partial dosyalara böl

**Amaç:** 850 satırlık dosyayı konu başına okunur parçalara ayırmak. Saf taşıma, mantık değişmez.

**Etkilenen dosyalar:** `src/PodcastRecorder.Presentation/ViewModels/` altında:
- `EditOptions.cs` ← `LoudnessPresetOption`, `BreathOption` record'ları (EditViewModel.cs:19-29)
- `CutItemViewModel.cs` ← `CutItemViewModel` sınıfı (EditViewModel.cs:31-72)
- `EditViewModel.cs` ← alanlar, kurucu, ayar/özellikler, `Initialize`, `UseRecording`, `RecordingFinished*`, `SaveTo`, `Dispose`, statik dosya yardımcıları
- `EditViewModel.Analysis.cs` ← `Analyze`, `FindCutsAsync`, `Cancel`, `Select*`, `SetKind`, `CutsChanged`, `Deduplicate`, `Regions`, `ForExport`
- `EditViewModel.Export.cs` ← `CanExport`, `Export`, `RevealExport`, `HasExport`
- `EditViewModel.AutoEdit.cs` ← `CanAutoEdit`, `AutoEdit`, intro/outro komutları, `IsLossy`, `ExistingFile`
- `EditViewModel.Preview.cs` ← `PreviewAsync`, `StopPreview`

**Değişiklikler:** her yeni dosya `public partial class EditViewModel` bildirir. `[ObservableProperty]` ve
`[RelayCommand]` attribute'ları üyeleriyle birlikte taşınır. `partial void On...Changed` metotları ilgili
özelliğin bulunduğu dosyada kalır.

**Kabul kriterleri:** hiçbir dosya 350 satırı geçmiyor; `git diff -M --stat` taşıma olarak görünüyor;
public API aynı (XAML'e dokunulmadı).

**Doğrulama:** standart doğrulama + açılış duman testi.

---

### Adım 10 — `MainViewModel`'i partial dosyalara böl

**Amaç:** 929 satırlık dosyayı konu başına ayırmak (mevcut `MainViewModel.Check.cs` ve `MainViewModel.Update.cs`
gibi). Saf taşıma.

**Etkilenen dosyalar:** `src/PodcastRecorder.Presentation/ViewModels/` altında:
- `MainViewModel.cs` ← alanlar, kurucu, alt view model özellikleri, tema/dil, `Initialize`, `RefreshLoopAsync`, `Refresh`, `Dispose`, `SaveSettings`
- `MainViewModel.Devices.cs` ← giriş/çıkış cihaz listeleri, `OnSelectedOutputChanged`, `AddMicrophone` (iki overload), `RemoveMicrophone`, `LoadMicrophones`, `Pick`
- `MainViewModel.Mixer.cs` ← ana/monitör ses seviyesi, ducking, limiter, gürültü azaltma, maske (`OnMicrophoneMaskChanged`, `NotifyMaskChanged`, `ToggleVoiceMask`, `ToggleMicrophone`)
- `MainViewModel.Recording.cs` ← `StartRecording`, `TogglePause`, `StopRecording`, `AddChapterMarker`, `WriteChaptersAsync`, `WriteTagsAsync`, `StartPostRecordingTasks`, `RunPostRecordingSequentiallyAsync`, `StemTargets`, `BackupTarget`, klasör komutları, `PendingNormalization` record'u
- `DuckingModeOption` record'u kendi dosyasına (`DuckingModeOption.cs`)

**Kabul kriterleri:** hiçbir dosya 350 satırı geçmiyor; davranış aynı; XAML'e dokunulmadı.

**Doğrulama:** standart doğrulama + açılış duman testi.

---

### Adım 11 — Kayıt hedeflerini `RecordingPlan`'a çıkar

**Amaç:** `StartRecording` içindeki dosya adı/hedef üretme mantığını (zaman damgalı ad, normalize için geçici
WAV, stem klasörü, yedek hedefi) saf ve test edilebilir bir sınıfa almak. Kaydı başlatma, hata durumunda
kodlayıcıları iptal etme ve durum mesajları view model'de kalır.

**Etkilenen dosyalar:**
- yeni: `src/PodcastRecorder.Presentation/Services/RecordingPlan.cs`
- `MainViewModel.Recording.cs`
- yeni test: `tests/PodcastRecorder.Presentation.Tests/RecordingPlanTests.cs`

**Değişiklikler:**
1. `RecordingPlan` (internal sealed record) şu alanlarla: `string Name`, `string FinalPath`,
   `string MixPath`, `bool NormalizeOnStop`, `string? StemsFolder`. Statik fabrika:
   `RecordingPlan.Create(string folder, DateTime now, string extension, bool normalizeOnStop, bool recordStems, string stemsFolderSuffix)`.
   - `Name = $"podcast-{now:yyyy-MM-dd_HH-mm-ss}"`
   - `FinalPath = Path.Combine(folder, Name + extension)`
   - `MixPath = normalizeOnStop ? Path.Combine(folder, Name + ".tmp.wav") : FinalPath`
   - `StemsFolder = recordStems ? Path.Combine(folder, Name + " " + stemsFolderSuffix) : null`
   Bu ifadeler bugünkü `StartRecording` koduyla **birebir** aynı olmalı.
2. `StartRecording` bu planı kullanır: `RecordingPlan.Create(RecordingFolder, DateTime.Now, encoder.FileExtension, NormalizeOnStop, RecordStems, Loc.T("Main_StemsFolderSuffix"))`;
   `RecordingTarget` nesnelerini plan yollarıyla kurar. Kodlayıcı oluşturma, `Recorder.Start` ve `catch` bloğu aynı kalır.
3. Testler: normalize açık/kapalı, stem açık/kapalı kombinasyonları için yol beklentileri; sabit bir `DateTime` ile.

**Kabul kriterleri:** yeni testler geçiyor; gerçek bir kayıt (çıkış cihazı açıkken birkaç saniye) eskisiyle
aynı adlı dosyayı üretiyor; normalize açıkken `.tmp.wav` kayıt bitince siliniyor (eskisi gibi).

**Doğrulama:** standart doğrulama + elle: WPF'te 5 saniyelik kayıt alın, dosya adını kontrol edin.

---

### Adım 12 — Düzenleme kaynak zincirini tek yardımcıya topla

**Amaç:** `EditExporter` ve `EpisodeMaster`'da birebir kopya olan "azaltma → gürültü azaltma → maske" zincirini
tek yerde tutmak.

**Etkilenen dosyalar:**
- yeni: `src/PodcastRecorder.Audio/Editing/EditChain.cs`
- `src/PodcastRecorder.Audio/Editing/EditExporter.cs` (satır ~103-107)
- `src/PodcastRecorder.Audio/Editing/EpisodeMaster.cs` (satır ~102-107)

**Değişiklikler:**
1. ```csharp
   namespace PodcastRecorder.Audio.Editing;

   /// <summary>The processing every edited file goes through before its cuts: turned-down breaths, noise reduction, voice mask.</summary>
   internal static class EditChain
   {
       /// <summary>Wraps <paramref name="source"/>; dispose <paramref name="owned"/> (the denoiser, if any) after reading.</summary>
       public static ISampleProvider Apply(ISampleProvider source, IReadOnlyList<GainRange>? reductions, bool reduceNoise,
           VoiceMaskStyle? mask, out IDisposable? owned)
       {
           if (reductions is { Count: > 0 }) source = new ReducedFile(source, reductions);
           var denoised = reduceNoise ? new DenoisedFile(source) : null;
           owned = denoised;
           source = (ISampleProvider?)denoised ?? source;
           if (mask is { } style) source = new MaskedFile(source, style);
           return source;
       }
   }
   ```
   (Tür adları — `GainRange`, `DenoisedFile`, `MaskedFile` — mevcut koddakilerle aynı olmalı; derleyici
   farklı derse mevcut kodda kullanılan türleri kullanın.)
2. İki çağrı yerinde 4 satırlık zinciri `var source = EditChain.Apply(..., out var owned); using var _ = owned;`
   ile değiştirin. `using` ömrü öncekiyle aynı blokta kalmalı (denoiser render bitene kadar açık).
3. `EditPreview` yalnızca azaltma uyguladığı ve başlangıç ofseti aldığı için **değiştirilmez**.

**Kabul kriterleri:** mevcut `EditingTests`, `AutoEditTests`, `NoiseReductionTests`, `VoiceMaskingTests`,
`BreathTests` değişmeden geçiyor.

**Doğrulama:** standart doğrulama.

---

### Adım 13 — Yardım penceresinin ortak kısmını tek yere al

**Amaç:** İki code-behind'da ayrı yazılmış yardım penceresinin içeriğini (başlık + kısayol metni) tek yerden
beslemek. Pencere çizimi platforma özel kalır.

**Etkilenen dosyalar:** `MainViewModel.cs` (Presentation), WPF `MainWindow.xaml.cs`, Avalonia `Views/MainWindow.axaml.cs`.

**Değişiklikler:**
1. `MainViewModel`'e `public string HelpTitle => Loc.T("Help_Title");` ve
   `public string HelpShortcuts => Loc.T("Help_Shortcuts");` ekleyin.
2. İki code-behind'da `Loc.T("Help_Title")` / `Loc.T("Help_Shortcuts")` yerine view model özelliklerini
   kullanın. Pencere düzeni ve görünümü **değişmez**.

Not: Bu adım küçük bir kazanç sağlar; zaman kısıtlıysa atlanabilir. Atlanırsa adım 14 etkilenmez.

**Kabul kriterleri:** F1 iki uygulamada da aynı yardım penceresini açıyor.

**Doğrulama:** standart doğrulama + iki uygulamada F1.

---

### Adım 14 — XAML'leri UserControl'lere böl (dört alt adım)

**Amaç:** 1142 satırlık WPF `MainWindow.xaml` ve 885 satırlık Avalonia `MainWindow.axaml`'i bölge bölge
ayrı denetimlere ayırmak. Her alt adım **hem WPF hem Avalonia** için aynı bölgeyi böler ve ayrı commit'tir.

**Genel kurallar (14a–14d için):**
- Yeni denetimler WPF'te `src/PodcastRecorder.App/Views/`, Avalonia'da `src/PodcastRecorder.Avalonia/Views/`
  altına gider; adları iki tarafta aynıdır.
- Denetim kendi `DataContext`'ini **ayarlamaz**; pencereden miras alır. Pencere içinde bir `Expander` gibi
  öğe `DataContext="{Binding Ai}"` kullanıyorsa bu atama pencerede, denetimin kullanıldığı yerde kalır.
- Avalonia'da derlenmiş bağlamalar açık (`AvaloniaUseCompiledBindingsByDefault=true`): her yeni `.axaml`
  dosyasının kökünde doğru `x:DataType` olmalı (pencerede o bölgenin bağlam türü neyse).
- `StaticResource`/`DynamicResource` anahtarları `App.xaml`/`App.axaml` ve `Themes/*.xaml` içinde
  tanımlı olduğu için yeni dosyalardan da erişilir; pencerenin kendi `Window.Resources`'ında tanımlı bir
  kaynak kullanılıyorsa onu `App` düzeyine taşıyın veya denetimin `Resources`'ına kopyalayın.
- Bölgedeki olay işleyicileri (`Click="..."`, `Drop="..."`) ve `x:Name` ile code-behind'dan erişilen öğeler
  (`AiExpander`, `ServiceSettings`, `BrowserList`) bölgeyle birlikte denetimin code-behind'ına taşınır.
  Pencere code-behind'ı o öğeye hâlâ erişiyorsa denetim üzerinde küçük bir public metot açın
  (ör. `AiPanel.ScrollToServiceSettings()`), pencere onu çağırsın.
- Klavye kısayolları (`InputBindings`, `KeyDown`) pencerede kalır.
- `loc:T` işaretleme uzantısının `xmlns:loc` tanımını yeni dosyalara da ekleyin.

**14a — Düzenle sekmesi → `EditTab`**
- WPF: `MainWindow.xaml` içindeki ikinci `TabItem`'ın içeriği (yaklaşık satır 567-834) → `Views/EditTab.xaml`.
- Avalonia: karşılık gelen `TabItem` içeriği → `Views/EditTab.axaml` (`x:DataType="vm:MainViewModel"` veya
  bağlamalar `Edit.` ön ekiyle yazılmışsa ona göre; mevcut bağlamaları birebir koruyun).
- Pencerede `<views:EditTab/>` kalır.

**14b — AI paneli → `AiPanel`**
- WPF: `AiExpander` (satır ~310) ve içindeki servis ayarları sekmeleri (satır ~917-990) → `Views/AiPanel.xaml`.
- Avalonia: karşılığı → `Views/AiPanel.axaml`. `ServiceSettingsButton_Click`, `AiClose_Click`,
  `ServiceSettings_Changed`, `ScrollToServiceSettings` denetimin code-behind'ına taşınır.

**14c — Kayıt sekmesi: tarayıcı, çalma listesi, jingle pad → `BrowserPanel`, `PlaylistPanel`, `JinglePad`**
- Sürükle-bırak işleyicileri (`BrowserList_*`, `FileDrop_*`, `Playlist_Drop`, `JingleCell_Drop`,
  `DroppedAudioFiles`) ilgili denetime taşınır. Tarayıcıdan sürüklenen veri biçimi
  (Avalonia'da `BrowserFile` `DataFormat`'ı) iki denetimin ortak kullandığı bir yerde (ör. statik
  `DragFormats` sınıfı) tanımlanır.
- Jingle kısayol tuşları (`JingleKey_KeyDown`) **pencerede kalır**.

**14d — Kayıt çubuğu ve mikser → `RecordBar`, `MixerPanel`**
- WPF'teki `RecordPulse` storyboard'u kayıt düğmesiyle birlikte `RecordBar`'a taşınır.
- Güncelleme çubuğu (`MainViewModel.Update`) ve ön kontrol bölümü pencerede kalabilir veya `RecordBar`'a
  girebilir; hangisi daha az code-behind taşıyorsa.

**Her alt adım için kabul kriterleri:**
- Taşınan bölge iki uygulamada da görsel olarak aynı (adımdan önce ve sonra ekran görüntüsü alıp karşılaştırın:
  açık ve koyu tema, Türkçe ve İngilizce).
- Bağlamalar çalışıyor: WPF'te çalışırken Visual Studio "Output" penceresinde veya
  `PresentationTraceSources` ile `BindingExpression path error` yok; Avalonia'da derleme zaten derlenmiş
  bağlamaları denetler.
- Bölgedeki her düğme, sürükle-bırak ve kısayol eskisi gibi çalışıyor.
- 14d sonunda `MainWindow.xaml` 300, `MainWindow.axaml` 250 satırın altında.

**Doğrulama:** standart doğrulama + açılış duman testi + bölgeye özel elle deneme (14a: analiz; 14b: AI
panelini aç/kapat, servis ayarlarına kaydır; 14c: dosya sürükle-bırak, jingle tuşu; 14d: kayıt başlat/duraklat/durdur).

---

### Adım 15 — Son kontrol ve belgeler

**Amaç:** Refactor'ün tamamının yeşil olduğunu ve belgelerin yeni yapıyı anlattığını garanti etmek.

**Etkilenen dosyalar:** `README.md` (proje yapısı bölümü varsa), bu plan dosyası.

**Değişiklikler:**
1. README'de proje listesi/mimari anlatılıyorsa `PodcastRecorder.Presentation` ve yeni test projesini ekleyin;
   "Avalonia projesi WPF dosyalarını derler" gibi artık yanlış olan cümleleri düzeltin.
2. Bu plandaki her adımın yanına tamamlandığı commit'in kısa hash'ini yazın (bölüm 5'teki tablo).

**Kabul kriterleri / doğrulama:**

```powershell
dotnet build -c Release
```

```powershell
dotnet test -c Release --no-build
```

```powershell
dotnet build src/PodcastRecorder.Installer -c Release
```

```powershell
./src/PodcastRecorder.Msix/build-msix.ps1 -PublishDir src/PodcastRecorder.Installer/obj/app/Release -Version 0.0.0 -Output check.msix
```

- Hepsi başarılı, `check.msix` sonra silinir.
- Push sonrası GitHub Actions `build` iş akışının üç işi de (Windows, Ubuntu, macOS) yeşil.
- Açılış duman testi + bir kayıt al → Düzenle sekmesinde "Otomatik kurgula" → `_yayin` dosyası oluşuyor.

---

## 4. Bu planın kapsamı dışında (sonraya bırakılanlar)

- **WASAPI'yi ayrı projeye almak** (`PodcastRecorder.Audio.Wasapi`, PortAudio'nun eşi). `NAudio.Wasapi`
  paketi Media Foundation kodlayıcılarını (M4A/WMA) da içerdiği için kodlayıcıların da taşınması gerekir;
  daha büyük ve ayrı bir iş.
- **`SynchronizationContext` yerine bir UI dispatcher arayüzü.** Şu anki yapı zaten test edilebilir; fayda düşük.
- **Kayıt sonrası işlem hattının** (normalize → etiket → bölüm → otomatik kurgu) ayrı bir servise alınması.
  Adım 10–11'den sonra doğal bir sonraki adım; davranış riski yüksek olduğu için gerçek kayıtla test
  imkânı olunca yapılmalı.
- Paket sürüm yükseltmeleri, yeni özellikler, UI tasarım değişiklikleri.

## 5. İlerleme tablosu

| Adım | Durum | Commit |
|---|---|---|
| 1 Temel durum | ☑ | – |
| 2 IThemeService | ☑ | `57b4f8d` |
| 3 Zorunlu ses arka ucu | ☑ | `9a7c9f4` |
| 4 IShellService | ☑ | `9ea2fce` |
| 5 Presentation projesi | ☑ | `592a856` |
| 6 Presentation testleri | ☑ | `90fcd47` |
| 7 AppSettings bölme | ☑ | `696e910` |
| 8 CutAnalyzer | ☑ | `28e2390` |
| 9 EditViewModel partial | ☑ | `8221177` |
| 10 MainViewModel partial | ☑ | `292917c` |
| 11 RecordingPlan | ☑ | `6707c61` |
| 12 EditChain | ☑ | `3d17742` |
| 13 Yardım penceresi | ☑ | `e99215d` |
| 14a EditTab | ☑ | `2268eb7` |
| 14b AiPanel | ☑ | `f4c7d9f` |
| 14c Browser/Playlist/JinglePad | ☑ | `7e4eb7f` |
| 14d RecordBar/Mixer | ☑ | `3ab7a29` |
| 15 Son kontrol | ☑ | bu commit |
