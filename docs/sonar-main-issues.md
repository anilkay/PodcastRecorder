# SonarCloud ana dal (main) sorunları

Kaynak: [SonarCloud](https://sonarcloud.io/dashboard?id=anilkay_PodcastRecorder&branch=main) · Toplam **164** sorun · 30 sorunluk PR gruplarına bölündü.

> Sorunlar kolaydan zora sıralanır (önce null-forgiving, ternary, boş bloklar, iptal jetonları; en son bilişsel karmaşıklık refactor'leri). Her satırın grup numarası ilgili PR'ı gösterir.

## Özet

| Tür | Adet |
|---|---|
| BUG | 16 |
| CODE_SMELL | 134 |
| VULNERABILITY | 14 |

| Önem | Adet |
|---|---|
| BLOCKER | 2 |
| CRITICAL | 31 |
| MAJOR | 60 |
| MINOR | 71 |

| Kural | Açıklama | Adet |
|---|---|---|
| `csharpsquid:S107` | Çok fazla parametre | 2 |
| `csharpsquid:S1075` | Sabit kodlanmış yol/URI | 4 |
| `csharpsquid:S108` | Boş kod bloğu | 8 |
| `csharpsquid:S1125` | Gereksiz Boolean literal | 4 |
| `csharpsquid:S1244` | Kayan noktada kesin eşitlik karşılaştırması | 6 |
| `csharpsquid:S1994` | Döngü koşulu artırılan değişkeni test etmiyor | 2 |
| `csharpsquid:S2325` | Metot/özellik static yapılabilir | 22 |
| `csharpsquid:S2365` | Özellik koleksiyon kopyalıyor | 2 |
| `csharpsquid:S3218` | Özellik dış sınıf üyesini gölgeliyor | 1 |
| `csharpsquid:S3267` | Döngü LINQ ile sadeleştirilebilir | 3 |
| `csharpsquid:S3358` | İç içe ternary ifade sadeleştirilmeli | 18 |
| `csharpsquid:S3398` | Metot iç sınıfa taşınmalı | 1 |
| `csharpsquid:S3604` | Gereksiz üye başlatıcı | 1 |
| `csharpsquid:S3776` | Bilişsel karmaşıklık sınırı aşıyor | 20 |
| `csharpsquid:S3877` | Throw ifadesi kaldırılmalı | 2 |
| `csharpsquid:S3881` | IDisposable desenine uygun değil | 1 |
| `csharpsquid:S4220` | EventHandler null olay argümanıyla çağrılıyor | 2 |
| `csharpsquid:S4275` | Getter/setter ilgili alanı kullanmıyor | 2 |
| `csharpsquid:S4487` | Okunmayan özel alan | 1 |
| `csharpsquid:S4790` | Zayıf hash algoritması | 1 |
| `csharpsquid:S5445` | Güvensiz geçici dosya adı | 1 |
| `csharpsquid:S6444` | Regex için zaman aşımı yok | 1 |
| `csharpsquid:S6640` | Unsafe kod bloğu | 7 |
| `csharpsquid:S6966` | Async metot senkron çağrılıyor | 3 |
| `csharpsquid:S8949` | CancellationToken aktarılmıyor | 7 |
| `csharpsquid:S8970` | Gereksiz null-forgiving (!) operatörü | 35 |
| `csharpsquid:S927` | Parametre adı arayüzle uyuşmuyor | 1 |
| `csharpsquid:S9426` | await foreach üzerinde iptal aktarılmıyor | 1 |
| `githubactions:S8233` | Workflow yazma izni iş seviyesine taşınmalı | 1 |
| `shell:S6506` | İndirmede HTTPS zorunlu değil | 3 |
| `shell:S7688` | Testlerde [ yerine [[ kullanılmalı | 1 |

## Sorunlar

| # | Grup | Durum | Önem | Tür | Kural | Dosya | Satır | Mesaj |
|---|---|---|---|---|---|---|---|---|
| 1 | PR-1 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3881` | `src/PodcastRecorder.Presentation/ViewModels/AiViewModel.cs` | 13 | Fix this implementation of 'IDisposable' to conform to the dispose pattern. |
| 2 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio.PortAudio/PortAudioInput.cs` | 99 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 3 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio.PortAudio/PortAudioOutput.cs` | 84 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 4 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Masking/VoiceMasker.cs` | 146 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 5 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/BackupEncoder.cs` | 86 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 6 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/FlacEncoder.cs` | 71 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 7 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/FlacEncoder.cs` | 81 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 8 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/FlacEncoder.cs` | 111 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 9 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 43 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 10 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 52 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 11 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 53 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 12 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 192 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 13 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 394 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 14 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 394 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 15 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 394 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 16 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 401 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 17 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 401 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 18 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 515 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 19 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 525 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 20 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 527 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 21 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 529 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 22 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 531 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 23 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 551 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 24 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/RecordingTags.cs` | 55 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 25 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/RecordingTags.cs` | 58 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 26 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/RecordingTags.cs` | 59 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 27 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/RecordingTags.cs` | 62 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 28 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/RecordingTags.cs` | 65 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 29 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Audio/Recording/RecordingTags.cs` | 66 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 30 | PR-1 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Avalonia/Services/LiveSettingsDialog.cs` | 9 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 31 | PR-2 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Presentation/Services/SecretKeyFile.cs` | 28 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 32 | PR-2 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Presentation/Services/SettingsStore.cs` | 33 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 33 | PR-2 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Presentation/ViewModels/FolderBrowserViewModel.cs` | 65 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 34 | PR-2 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.cs` | 256 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 35 | PR-2 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.cs` | 293 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 36 | PR-2 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S8970` | `src/PodcastRecorder.Presentation/ViewModels/RecordingTagsViewModel.cs` | 115 | Remove this null-forgiving operator; nullable warnings are disabled here. |
| 37 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/Controls/LevelBar.cs` | 40 | Make 'Value' a static property. |
| 38 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/Controls/LevelBar.cs` | 46 | Make 'Peak' a static property. |
| 39 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/Controls/LevelBar.cs` | 52 | Make 'TrackBrush' a static property. |
| 40 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/MainWindow.xaml.cs` | 29 | Make 'JingleKey_KeyDown' a static method. |
| 41 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/MainWindow.xaml.cs` | 54 | Make 'CollapseAi' a static method. |
| 42 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/RecordingTagsWindow.xaml.cs` | 24 | Make 'Convert' a static method. |
| 43 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/RecordingTagsWindow.xaml.cs` | 48 | Make 'ConvertBack' a static method. |
| 44 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/Views/AiPanel.xaml.cs` | 29 | Make 'ScrollToServiceSettings' a static method. |
| 45 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/Views/JinglePad.xaml.cs` | 11 | Make 'FileDrop_DragOver' a static method. |
| 46 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/Views/JinglePad.xaml.cs` | 17 | Make 'JingleCell_Drop' a static method. |
| 47 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/Views/PlaylistPanel.xaml.cs` | 11 | Make 'FileDrop_DragOver' a static method. |
| 48 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.App/Views/PlaylistPanel.xaml.cs` | 17 | Make 'Playlist_Drop' a static method. |
| 49 | PR-2 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Audio.PortAudio/PortAudioBackend.cs` | 68 | Make 'Find' a static method. |
| 50 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Avalonia/Views/AiPanel.axaml.cs` | 41 | Make 'ScrollToServiceSettings' a static method. |
| 51 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Avalonia/Views/MainWindow.axaml.cs` | 78 | Make 'CollapseAi' a static method. |
| 52 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Presentation/ViewModels/ChannelStripViewModel.cs` | 71 | Make 'MaskOptions' a static property. |
| 53 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Presentation/ViewModels/EditViewModel.cs` | 111 | Make 'IsNoiseReductionAvailable' a static property. |
| 54 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Presentation/ViewModels/EditViewModel.cs` | 117 | Make 'MaskOptions' a static property. |
| 55 | PR-2 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Check.cs` | 157 | Make 'LevelText' a static method. |
| 56 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Mixer.cs` | 70 | Make 'IsNoiseReductionAvailable' a static property. |
| 57 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Mixer.cs` | 74 | Make 'MaskOptions' a static property. |
| 58 | PR-2 | False positive | MINOR | CODE_SMELL | `csharpsquid:S2325` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Recording.cs` | 17 | Make 'Encoders' a static property. |
| 59 | PR-2 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.App/Controls/LevelBar.cs` | 79 | Extract this nested ternary operation into an independent statement. |
| 60 | PR-2 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Audio/Editing/CutList.cs` | 98 | Extract this nested ternary operation into an independent statement. |
| 61 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Audio/Recording/Flac/BitWriter.cs` | 65 | Extract this nested ternary operation into an independent statement. |
| 62 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Audio/Recording/Flac/BitWriter.cs` | 65 | Extract this nested ternary operation into an independent statement. |
| 63 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Audio/Recording/Flac/BitWriter.cs` | 65 | Extract this nested ternary operation into an independent statement. |
| 64 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Audio/Recording/Flac/BitWriter.cs` | 65 | Extract this nested ternary operation into an independent statement. |
| 65 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Audio/Recording/PreRecordingCheck.cs` | 93 | Extract this nested ternary operation into an independent statement. |
| 66 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Audio/Recording/PreRecordingCheck.cs` | 94 | Extract this nested ternary operation into an independent statement. |
| 67 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Audio/Recording/PreRecordingCheck.cs` | 95 | Extract this nested ternary operation into an independent statement. |
| 68 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Audio/Recording/PreRecordingCheck.cs` | 100 | Extract this nested ternary operation into an independent statement. |
| 69 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Audio/Recording/PreRecordingCheck.cs` | 101 | Extract this nested ternary operation into an independent statement. |
| 70 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Audio/Recording/PreRecordingCheck.cs` | 102 | Extract this nested ternary operation into an independent statement. |
| 71 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Audio/Recording/PreRecordingCheck.cs` | 114 | Extract this nested ternary operation into an independent statement. |
| 72 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Audio/Sources/AudioFiles.cs` | 76 | Extract this nested ternary operation into an independent statement. |
| 73 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Avalonia/Controls/LevelBar.cs` | 83 | Extract this nested ternary operation into an independent statement. |
| 74 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Check.cs` | 134 | Extract this nested ternary operation into an independent statement. |
| 75 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Check.cs` | 135 | Extract this nested ternary operation into an independent statement. |
| 76 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S3358` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Check.cs` | 190 | Extract this nested ternary operation into an independent statement. |
| 77 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S108` | `src/PodcastRecorder.Audio/Editing/EditExporter.cs` | 176 | Either remove or fill this block of code. |
| 78 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S108` | `src/PodcastRecorder.Audio/Recording/ConversionFallback.cs` | 24 | Either remove or fill this block of code. |
| 79 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S108` | `src/PodcastRecorder.Audio/Recording/ConversionFallback.cs` | 46 | Either remove or fill this block of code. |
| 80 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S108` | `src/PodcastRecorder.Audio/Recording/Recorder.cs` | 239 | Either remove or fill this block of code. |
| 81 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S108` | `src/PodcastRecorder.Audio/Sources/AudioFiles.cs` | 188 | Either remove or fill this block of code. |
| 82 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S108` | `src/PodcastRecorder.Speech/Providers/LocalWhisperTranscriber.cs` | 151 | Either remove or fill this block of code. |
| 83 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S108` | `src/PodcastRecorder.Speech/Providers/LocalWhisperTranscriber.cs` | 165 | Either remove or fill this block of code. |
| 84 | PR-3 | Çözüldü | MAJOR | CODE_SMELL | `csharpsquid:S108` | `src/PodcastRecorder.Speech/SpeechException.cs` | 45 | Either remove or fill this block of code. |
| 85 | PR-3 | Çözüldü | MAJOR | BUG | `csharpsquid:S8949` | `src/PodcastRecorder.Audio/Streaming/LiveStreamer.cs` | 157 | Pass the 'session' to this method to allow cancellation of the operation, or use 'CancellationToken.None' to opt out explicitly. |
| 86 | PR-3 | Çözüldü | MAJOR | BUG | `csharpsquid:S8949` | `src/PodcastRecorder.Audio/Streaming/LiveStreamer.cs` | 230 | Pass the 'session' to this method to allow cancellation of the operation, or use 'CancellationToken.None' to opt out explicitly. |
| 87 | PR-3 | Çözüldü | MAJOR | BUG | `csharpsquid:S8949` | `src/PodcastRecorder.Audio/Streaming/LiveStreamer.cs` | 279 | Pass the 'session' to this method to allow cancellation of the operation, or use 'CancellationToken.None' to opt out explicitly. |
| 88 | PR-3 | Çözüldü | MAJOR | BUG | `csharpsquid:S8949` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.cs` | 176 | Pass the 'this._checkCancel.Token' to this method to allow cancellation of the operation, or use 'CancellationToken.None' to opt out explicitly. |
| 89 | PR-3 | Çözüldü | MAJOR | BUG | `csharpsquid:S8949` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.cs` | 235 | Pass the 'this._checkCancel.Token' to this method to allow cancellation of the operation, or use 'CancellationToken.None' to opt out explicitly. |
| 90 | PR-3 | Çözüldü | MAJOR | BUG | `csharpsquid:S8949` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Update.cs` | 24 | Pass the 'this._checkCancel.Token' to this method to allow cancellation of the operation, or use 'CancellationToken.None' to opt out explicitly. |
| 91 | PR-4 | Çözüldü | MAJOR | BUG | `csharpsquid:S8949` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Update.cs` | 25 | Pass the 'this._checkCancel.Token' to this method to allow cancellation of the operation, or use 'CancellationToken.None' to opt out explicitly. |
| 92 | PR-4 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S1125` | `src/PodcastRecorder.App/Services/FileDialogs.cs` | 16 | Remove the unnecessary Boolean literal(s). |
| 93 | PR-4 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S1125` | `src/PodcastRecorder.App/Services/FileDialogs.cs` | 27 | Remove the unnecessary Boolean literal(s). |
| 94 | PR-4 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S1125` | `src/PodcastRecorder.App/Services/FileDialogs.cs` | 33 | Remove the unnecessary Boolean literal(s). |
| 95 | PR-4 | Çözüldü | MINOR | CODE_SMELL | `csharpsquid:S1125` | `src/PodcastRecorder.App/Services/LiveSettingsDialog.cs` | 8 | Remove the unnecessary Boolean literal(s). |
| 96 | PR-4 | Çözüldü | MAJOR | BUG | `csharpsquid:S1244` | `src/PodcastRecorder.Audio/AudioEngine.cs` | 267 | Do not check floating point inequality with exact values, use a range instead. |
| 97 | PR-4 | Çözüldü | MAJOR | BUG | `csharpsquid:S1244` | `src/PodcastRecorder.Audio/Masking/VoiceMasker.cs` | 110 | Do not check floating point inequality with exact values, use a range instead. |
| 98 | PR-4 | Çözüldü | MAJOR | BUG | `csharpsquid:S1244` | `src/PodcastRecorder.Audio/Mixing/Fade.cs` | 15 | Do not check floating point equality with exact values, use a range instead. |
| 99 | PR-4 | Çözüldü | MAJOR | BUG | `csharpsquid:S1244` | `src/PodcastRecorder.Audio/Mixing/Fade.cs` | 29 | Do not check floating point equality with exact values, use a range instead. |
| 100 | PR-4 | Çözüldü | MAJOR | BUG | `csharpsquid:S1244` | `src/PodcastRecorder.Audio/Mixing/GainRamp.cs` | 21 | Do not check floating point equality with exact values, use a range instead. |
| 101 | PR-4 | Çözüldü | MAJOR | BUG | `csharpsquid:S1244` | `src/PodcastRecorder.Audio/Mixing/GainRamp.cs` | 23 | Do not check floating point equality with exact values, use a range instead. |
| 102 | PR-4 | False positive | MINOR | CODE_SMELL | `csharpsquid:S1075` | `src/PodcastRecorder.Avalonia/Views/MainWindow.axaml.cs` | 27 | Refactor your code not to use hardcoded absolute paths or URIs. |
| 103 | PR-4 | False positive | MINOR | CODE_SMELL | `csharpsquid:S1075` | `src/PodcastRecorder.Presentation/Services/UpdateChecker.cs` | 19 | Refactor your code not to use hardcoded absolute paths or URIs. |
| 104 | PR-4 | False positive | MINOR | CODE_SMELL | `csharpsquid:S1075` | `src/PodcastRecorder.Speech/Providers/OpenAiEndpoint.cs` | 11 | Refactor your code not to use hardcoded absolute paths or URIs. |
| 105 | PR-4 | False positive | MINOR | CODE_SMELL | `csharpsquid:S1075` | `src/PodcastRecorder.Speech/Providers/OpenAiEndpoint.cs` | 16 | Remove this hardcoded path-delimiter. |
| 106 | PR-4 | False positive | MAJOR | VULNERABILITY | `csharpsquid:S6640` | `src/PodcastRecorder.Audio.PortAudio/PortAudioBackend.cs` | 11 | Avoid using this unsafe code block. |
| 107 | PR-4 | False positive | MAJOR | VULNERABILITY | `csharpsquid:S6640` | `src/PodcastRecorder.Audio.PortAudio/PortAudioInput.cs` | 14 | Avoid using this unsafe code block. |
| 108 | PR-4 | False positive | MAJOR | VULNERABILITY | `csharpsquid:S6640` | `src/PodcastRecorder.Audio.PortAudio/PortAudioNative.cs` | 6 | Avoid using this unsafe code block. |
| 109 | PR-4 | False positive | MAJOR | VULNERABILITY | `csharpsquid:S6640` | `src/PodcastRecorder.Audio.PortAudio/PortAudioOutput.cs` | 13 | Avoid using this unsafe code block. |
| 110 | PR-4 | False positive | MAJOR | VULNERABILITY | `csharpsquid:S6640` | `src/PodcastRecorder.Audio/Denoising/NoiseSuppressor.cs` | 138 | Avoid using this unsafe code block. |
| 111 | PR-4 | False positive | MAJOR | VULNERABILITY | `csharpsquid:S6640` | `src/PodcastRecorder.Audio/Denoising/RnnoiseNative.cs` | 39 | Avoid using this unsafe code block. |
| 112 | PR-4 | False positive | MAJOR | VULNERABILITY | `csharpsquid:S6640` | `src/PodcastRecorder.Audio/Denoising/RnnoiseNative.cs` | 72 | Avoid using this unsafe code block. |
| 113 | PR-4 | Çözüldü | BLOCKER | CODE_SMELL | `csharpsquid:S3877` | `src/PodcastRecorder.Audio/Recording/M4aEncoder.cs` | 89 | Remove this 'throw' statement. |
| 114 | PR-4 | Çözüldü | BLOCKER | CODE_SMELL | `csharpsquid:S3877` | `src/PodcastRecorder.Audio/Recording/WmaEncoder.cs` | 81 | Remove this 'throw' statement. |
| 115 | PR-4 | False positive | MAJOR | CODE_SMELL | `csharpsquid:S4220` | `src/PodcastRecorder.Audio.PortAudio/PortAudioInput.cs` | 90 | Use 'EventArgs.Empty' instead of null as the event args of this event invocation. |
| 116 | PR-4 | False positive | MAJOR | CODE_SMELL | `csharpsquid:S4220` | `src/PodcastRecorder.Audio.PortAudio/PortAudioOutput.cs` | 66 | Use 'EventArgs.Empty' instead of null as the event args of this event invocation. |
| 117 | PR-4 | Çözüldü | CRITICAL | BUG | `csharpsquid:S4275` | `src/PodcastRecorder.Audio/Masking/VoiceMasker.cs` | 80 | Refactor this getter so that it actually refers to the field '_style'. |
| 118 | PR-4 | Çözüldü | CRITICAL | BUG | `csharpsquid:S4275` | `src/PodcastRecorder.Audio/Masking/VoiceMasker.cs` | 81 | Refactor this setter so that it actually refers to the field '_style'. |
| 119 | PR-4 | Çözüldü | CRITICAL | CODE_SMELL | `csharpsquid:S1994` | `src/PodcastRecorder.Audio/Editing/EditExporter.cs` | 32 | This loop's stop condition tests 'path' but the incrementer updates 'n'. |
| 120 | PR-4 | Çözüldü | CRITICAL | CODE_SMELL | `csharpsquid:S1994` | `src/PodcastRecorder.Audio/Recording/ConversionFallback.cs` | 35 | This loop's stop incrementer updates 'n' but the stop condition doesn't test any variables. |
| 121 | PR-5 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S2365` | `src/PodcastRecorder.Audio/Editing/VoiceLeveler.cs` | 30 | Refactor 'GainsDb' into a method, properties should not copy collections. |
| 122 | PR-5 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S2365` | `src/PodcastRecorder.Audio/Recording/Recorder.cs` | 58 | Refactor 'Markers' into a method, properties should not copy collections. |
| 123 | PR-5 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S927` | `src/PodcastRecorder.Audio/Editing/EditPreview.cs` | 47 | Rename parameter 'wanted' to 'count' to match the interface declaration. |
| 124 | PR-5 | Bekliyor | CRITICAL | VULNERABILITY | `csharpsquid:S5445` | `src/PodcastRecorder.Speech/Providers/SystemSpeechSynthesizer.cs` | 35 | 'Path.GetTempFileName()' is insecure. Use 'Path.GetRandomFileName()' instead. |
| 125 | PR-5 | Bekliyor | MINOR | VULNERABILITY | `csharpsquid:S6444` | `src/PodcastRecorder.Presentation/ViewModels/AiViewModel.cs` | 378 | Pass a timeout to limit the execution time. |
| 126 | PR-5 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S4487` | `src/PodcastRecorder.Presentation/ViewModels/RecordingTagsViewModel.cs` | 16 | Remove this unread private field '_settings' or refactor the code to use its value. |
| 127 | PR-5 | Bekliyor | MINOR | CODE_SMELL | `csharpsquid:S3604` | `src/PodcastRecorder.Presentation/ViewModels/LiveStreamViewModel.cs` | 60 | Remove the member initializer, all constructors set an initial value for the member. |
| 128 | PR-5 | Bekliyor | MINOR | CODE_SMELL | `csharpsquid:S3398` | `src/PodcastRecorder.Audio/Editing/VoiceLeveler.cs` | 81 | Move this method inside 'Analyzer'. |
| 129 | PR-5 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3218` | `src/PodcastRecorder.Audio/Editing/BreathDetector.cs` | 103 | Rename this property to not shadow the outer class' member with the same name. |
| 130 | PR-5 | Bekliyor | MAJOR | CODE_SMELL | `csharpsquid:S6966` | `src/PodcastRecorder.Audio/Streaming/LiveStreamer.cs` | 186 | Await CancelAsync instead. |
| 131 | PR-5 | Bekliyor | MAJOR | CODE_SMELL | `csharpsquid:S6966` | `src/PodcastRecorder.Audio/Streaming/LiveStreamer.cs` | 237 | Await WriteAsync instead. |
| 132 | PR-5 | Bekliyor | MAJOR | CODE_SMELL | `csharpsquid:S6966` | `src/PodcastRecorder.Audio/Streaming/LiveStreamer.cs` | 264 | Await DisposeAsync instead. |
| 133 | PR-5 | Bekliyor | MAJOR | BUG | `csharpsquid:S9426` | `src/PodcastRecorder.Audio/Streaming/LiveStreamer.cs` | 230 | Pass the 'session' to this 'await foreach' via 'WithCancellation' to allow cancellation of the operation. |
| 134 | PR-5 | Bekliyor | MAJOR | VULNERABILITY | `githubactions:S8233` | `.github/workflows/release.yml` | 10 | Move this write permission from workflow level to job level. |
| 135 | PR-5 | Bekliyor | MAJOR | CODE_SMELL | `shell:S7688` | `src/PodcastRecorder.Avalonia/linux/package-appimage.sh` | 14 | Use '[[' instead of '[' for conditional tests. The '[[' construct is safer and more feature-rich. |
| 136 | PR-5 | Bekliyor | MAJOR | VULNERABILITY | `shell:S6506` | `src/PodcastRecorder.Avalonia/linux/get-appimagetool.sh` | 13 | Not enforcing HTTPS here might allow for redirections to insecure websites. Make sure it is safe here. |
| 137 | PR-5 | Bekliyor | MAJOR | VULNERABILITY | `shell:S6506` | `src/PodcastRecorder.Avalonia/linux/get-appimagetool.sh` | 15 | Not enforcing HTTPS here might allow for redirections to insecure websites. Make sure it is safe here. |
| 138 | PR-5 | Bekliyor | MAJOR | VULNERABILITY | `shell:S6506` | `src/PodcastRecorder.Avalonia/macOS/build-rnnoise.sh` | 19 | Not enforcing HTTPS here might allow for redirections to insecure websites. Make sure it is safe here. |
| 139 | PR-5 | Bekliyor | MINOR | CODE_SMELL | `csharpsquid:S3267` | `src/PodcastRecorder.Audio/Recording/RecordingTags.cs` | 38 | Loops should be simplified using the "Where" LINQ method |
| 140 | PR-5 | Bekliyor | MINOR | CODE_SMELL | `csharpsquid:S3267` | `src/PodcastRecorder.Speech/Fillers/FillerMatcher.cs` | 52 | Loops should be simplified using the "Where" LINQ method |
| 141 | PR-5 | Bekliyor | MINOR | CODE_SMELL | `csharpsquid:S3267` | `src/PodcastRecorder.Speech/Fillers/RepeatMatcher.cs` | 131 | Loops should be simplified using the "Where" LINQ method |
| 142 | PR-5 | Bekliyor | MAJOR | CODE_SMELL | `csharpsquid:S107` | `src/PodcastRecorder.Audio/Editing/EpisodeMaster.cs` | 180 | Method has 11 parameters, which is greater than the 7 authorized. |
| 143 | PR-5 | Bekliyor | MAJOR | CODE_SMELL | `csharpsquid:S107` | `src/PodcastRecorder.Presentation/ViewModels/EditViewModel.cs` | 36 | Constructor has 9 parameters, which is greater than the 7 authorized. |
| 144 | PR-5 | Bekliyor | CRITICAL | VULNERABILITY | `csharpsquid:S4790` | `src/PodcastRecorder.Audio/Recording/FlacEncoder.cs` | 46 | Use a stronger hashing algorithm. |
| 145 | PR-5 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Editing/BreathDetector.cs` | 105 | Refactor this method to reduce its Cognitive Complexity from 31 to the 15 allowed. |
| 146 | PR-5 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Editing/BreathDetector.cs` | 223 | Refactor this method to reduce its Cognitive Complexity from 40 to the 15 allowed. |
| 147 | PR-5 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Editing/CutRefiner.cs` | 81 | Refactor this method to reduce its Cognitive Complexity from 114 to the 15 allowed. |
| 148 | PR-5 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Editing/CutRenderer.cs` | 77 | Refactor this method to reduce its Cognitive Complexity from 17 to the 15 allowed. |
| 149 | PR-5 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Editing/CutRenderer.cs` | 283 | Refactor this method to reduce its Cognitive Complexity from 26 to the 15 allowed. |
| 150 | PR-5 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Editing/EpisodeMaster.cs` | 180 | Refactor this method to reduce its Cognitive Complexity from 16 to the 15 allowed. |
| 151 | PR-6 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Editing/SilenceDetector.cs` | 45 | Refactor this method to reduce its Cognitive Complexity from 39 to the 15 allowed. |
| 152 | PR-6 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Editing/SilenceDetector.cs` | 105 | Refactor this method to reduce its Cognitive Complexity from 25 to the 15 allowed. |
| 153 | PR-6 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Editing/VoiceLeveler.cs` | 81 | Refactor this method to reduce its Cognitive Complexity from 18 to the 15 allowed. |
| 154 | PR-6 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Masking/VoiceMasker.cs` | 88 | Refactor this method to reduce its Cognitive Complexity from 41 to the 15 allowed. |
| 155 | PR-6 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Recording/Chapters.cs` | 47 | Refactor this method to reduce its Cognitive Complexity from 16 to the 15 allowed. |
| 156 | PR-6 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Recording/Flac/BitWriter.cs` | 57 | Refactor this method to reduce its Cognitive Complexity from 17 to the 15 allowed. |
| 157 | PR-6 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 23 | Refactor this method to reduce its Cognitive Complexity from 27 to the 15 allowed. |
| 158 | PR-6 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 184 | Refactor this method to reduce its Cognitive Complexity from 17 to the 15 allowed. |
| 159 | PR-6 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Recording/Mp4Chapters.cs` | 361 | Refactor this method to reduce its Cognitive Complexity from 18 to the 15 allowed. |
| 160 | PR-6 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Recording/PreRecordingCheck.cs` | 83 | Refactor this method to reduce its Cognitive Complexity from 21 to the 15 allowed. |
| 161 | PR-6 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Audio/Recording/RecordingTags.cs` | 30 | Refactor this method to reduce its Cognitive Complexity from 21 to the 15 allowed. |
| 162 | PR-6 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Presentation/ViewModels/MainViewModel.Check.cs` | 71 | Refactor this method to reduce its Cognitive Complexity from 20 to the 15 allowed. |
| 163 | PR-6 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Speech/Fillers/RepeatMatcher.cs` | 27 | Refactor this method to reduce its Cognitive Complexity from 17 to the 15 allowed. |
| 164 | PR-6 | Bekliyor | CRITICAL | CODE_SMELL | `csharpsquid:S3776` | `src/PodcastRecorder.Speech/Fillers/RepeatMatcher.cs` | 70 | Refactor this method to reduce its Cognitive Complexity from 26 to the 15 allowed. |

## PR Grupları

- PR-1: 1-30
- PR-2: 31-60
- PR-3: 61-90
- PR-4: 91-120
- PR-5: 121-150
- PR-6: 151-164

## Notlar

- Durumlar: `Bekliyor`, `Çözüldü`, `False positive`.
- Her PR ilgili 30 sorunun durumunu günceller ve ayrı bir commit olarak ilerler.
