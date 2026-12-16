# SonarCloud sorunları — PR #7

Kaynak: [SonarCloud PR #7](https://sonarcloud.io/dashboard?id=anilkay_PodcastRecorder&pullRequest=7) · Toplam **40** sorun · Durum: **29 çözüldü · 11 false positive**

## Özet

| Tür | Adet |
|---|---|
| BUG | 4 |
| CODE_SMELL | 31 |
| VULNERABILITY | 5 |

| Önem | Adet |
|---|---|
| CRITICAL | 3 |
| MAJOR | 15 |
| MINOR | 22 |

| Kural | Açıklama | Adet |
|---|---|---|
| `csharpsquid:S1994` | Döngü koşulu artırılan değişkeni test etmiyor | 1 |
| `csharpsquid:S2325` | Metot static yapılabilir | 15 |
| `csharpsquid:S3358` | İç içe ternary ifade sadeleştirilmeli | 3 |
| `csharpsquid:S3776` | Bilişsel karmaşıklık sınırı aşıyor | 2 |
| `csharpsquid:S3881` | IDisposable desenine uygun değil | 8 |
| `csharpsquid:S4036` | Komut için mutlak yol kullanılmalı | 5 |
| `csharpsquid:S4136` | Aşırı yüklemeler bitişik olmalı | 1 |
| `csharpsquid:S8949` | CancellationToken aktarılmıyor | 4 |
| `csharpsquid:S8970` | Gereksiz null-forgiving operatörü | 1 |

## Sorunlar

| # | Durum | Önem | Tür | Kural | Dosya | Satır | Mesaj |
|---|---|---|---|---|---|---|---|
| 1 | Çözüldü | CRITICAL | CODE_SMELL | `csharpsquid:S1994` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Devices.cs` | 96 | This loop's stop incrementer updates 'n' but the stop condition doesn't test any variables. |
| 2 | Çözüldü | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Recording.cs` | 87 | Refactor this method to reduce its Cognitive Complexity from 19 to the 15 allowed. |
| 3 | Çözüldü | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Speech/Editing/CutAnalyzer.cs` | 44 | Refactor this method to reduce its Cognitive Complexity from 18 to the 15 allowed. |
| 4 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Avalonia/Views/AiPanel.axaml.cs` | 15 | Extract this nested ternary operation into an independent statement. |
| 5 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3881` | `src/PodcastRecorder.Presentation/ViewModels/EditViewModel.Analysis.cs` | 10 | Fix this implementation of 'IDisposable' to conform to the dispose pattern. |
| 6 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3881` | `src/PodcastRecorder.Presentation/ViewModels/EditViewModel.AutoEdit.cs` | 9 | Fix this implementation of 'IDisposable' to conform to the dispose pattern. |
| 7 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Presentation/ViewModels/EditViewModel.AutoEdit.cs` | 60 | Extract this nested ternary operation into an independent statement. |
| 8 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3881` | `src/PodcastRecorder.Presentation/ViewModels/EditViewModel.Export.cs` | 9 | Fix this implementation of 'IDisposable' to conform to the dispose pattern. |
| 9 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3881` | `src/PodcastRecorder.Presentation/ViewModels/EditViewModel.Files.cs` | 9 | Fix this implementation of 'IDisposable' to conform to the dispose pattern. |
| 10 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3881` | `src/PodcastRecorder.Presentation/ViewModels/EditViewModel.Preview.cs` | 7 | Fix this implementation of 'IDisposable' to conform to the dispose pattern. |
| 11 | Çözüldü | MAJOR | BUG | `csharpsquid:S8949` | `src/PodcastRecorder.Presentation/ViewModels/EditViewModel.Preview.cs` | 24 | Pass the 'this._work.Token' to this method to allow cancellation of the operation, or use 'CancellationToken.None' to opt out explicitly. |
| 12 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3881` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Devices.cs` | 10 | Fix this implementation of 'IDisposable' to conform to the dispose pattern. |
| 13 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3881` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Mixer.cs` | 10 | Fix this implementation of 'IDisposable' to conform to the dispose pattern. |
| 14 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3881` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Recording.cs` | 15 | Fix this implementation of 'IDisposable' to conform to the dispose pattern. |
| 15 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Recording.cs` | 128 | Extract this nested ternary operation into an independent statement. |
| 16 | Çözüldü | MAJOR | BUG | `csharpsquid:S8949` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Recording.cs` | 162 | Pass the 'this._checkCancel.Token' to this method to allow cancellation of the operation, or use 'CancellationToken.None' to opt out explicitly. |
| 17 | Çözüldü | MAJOR | BUG | `csharpsquid:S8949` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Recording.cs` | 199 | Pass the 'this._checkCancel.Token' to this method to allow cancellation of the operation, or use 'CancellationToken.None' to opt out explicitly. |
| 18 | Çözüldü | MAJOR | BUG | `csharpsquid:S8949` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Recording.cs` | 245 | Pass the 'this._checkCancel.Token' to this method to allow cancellation of the operation, or use 'CancellationToken.None' to opt out explicitly. |
| 19 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/MainWindow.xaml.cs` | 54 | Make 'CollapseAi' a static method. |
| 20 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/Views/AiPanel.xaml.cs` | 29 | Make 'ScrollToServiceSettings' a static method. |
| 21 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/Views/JinglePad.xaml.cs` | 11 | Make 'FileDrop_DragOver' a static method. |
| 22 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/Views/JinglePad.xaml.cs` | 17 | Make 'JingleCell_Drop' a static method. |
| 23 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/Views/PlaylistPanel.xaml.cs` | 11 | Make 'FileDrop_DragOver' a static method. |
| 24 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/Views/PlaylistPanel.xaml.cs` | 17 | Make 'Playlist_Drop' a static method. |
| 25 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Avalonia/Views/AiPanel.axaml.cs` | 38 | Make 'ScrollToServiceSettings' a static method. |
| 26 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Avalonia/Views/JinglePad.axaml.cs` | 18 | Make 'FileDrop_DragOver' a static method. |
| 27 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Avalonia/Views/JinglePad.axaml.cs` | 24 | Make 'FileDrop_Drop' a static method. |
| 28 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Avalonia/Views/MainWindow.axaml.cs` | 78 | Make 'CollapseAi' a static method. |
| 29 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Avalonia/Views/MainWindow.axaml.cs` | 131 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 30 | Çözüldü | MINOR | VULNERABILITY | `csharpsquid:S4036` | `src/PodcastRecorder.Presentation/Services/ShellService.cs` | 12 | Use an absolute path for this command. |
| 31 | Çözüldü | MINOR | VULNERABILITY | `csharpsquid:S4036` | `src/PodcastRecorder.Presentation/Services/ShellService.cs` | 16 | Use an absolute path for this command. |
| 32 | Çözüldü | MINOR | VULNERABILITY | `csharpsquid:S4036` | `src/PodcastRecorder.Presentation/Services/ShellService.cs` | 20 | Use an absolute path for this command. |
| 33 | Çözüldü | MINOR | VULNERABILITY | `csharpsquid:S4036` | `src/PodcastRecorder.Presentation/Services/ShellService.cs` | 34 | Use an absolute path for this command. |
| 34 | Çözüldü | MINOR | VULNERABILITY | `csharpsquid:S4036` | `src/PodcastRecorder.Presentation/Services/ShellService.cs` | 35 | Use an absolute path for this command. |
| 35 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.cs` | 122 | Make 'HelpTitle' a static property. |
| 36 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.cs` | 124 | Make 'HelpShortcuts' a static property. |
| 37 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S4136` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Devices.cs` | 39 | All 'AddMicrophone' method overloads should be adjacent. |
| 38 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Mixer.cs` | 70 | Make 'IsNoiseReductionAvailable' a static property. |
| 39 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Mixer.cs` | 74 | Make 'MaskOptions' a static property. |
| 40 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Recording.cs` | 17 | Make 'Encoders' a static property. |

## Notlar

- **Çözüldü:** Kolay düzeltmeler ve iki S3776 karmaşıklık uyarısı (`CutAnalyzer.AnalyzeAsync`, `MainViewModel.StartRecording`) ilgili yardımcı metotlara bölünerek giderildi.
- **False positive (S2325):** WPF XAML event handler metotları instance olmak zorunda; `CollapseAi` ve `ScrollToServiceSettings` XAML tarafından üretilen alanlara (`AiExpander`, `ServiceSettings`) erişiyor; `IsNoiseReductionAvailable`, `MaskOptions` ve `Encoders` XAML binding ile kullanılıyor; `Playlist_Drop` `DataContext` erişiyor. Bu nedenle static yapılmadı.
