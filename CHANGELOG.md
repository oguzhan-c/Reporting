# Değişiklik geçmişi

Bu dosya [Keep a Changelog](https://keepachangelog.com/tr-TR/1.1.0/) biçimindedir; sürümler
[Semantic Versioning](https://semver.org/lang/tr/)'e uyar. Tüm `CanFx.Reporting.*` paketleri aynı sürümle yayınlanır.

- **major** (2.0.0): kırıcı değişiklik (public API'den bir şey kaldırıldı/değişti, davranış uyumsuz değişti)
- **minor** (1.3.0): geriye uyumlu yeni özellik (`feat` commit'leri)
- **patch** (1.2.1): geriye uyumlu düzeltme (`fix` commit'leri)
- 1.0.0'dan önce (0.x) minor sürümler de kırıcı olabilir.

Yayın: `## [Unreleased]` başlığını `## [x.y.z] - YYYY-AA-GG` yap, `Directory.Build.props`'taki `VersionPrefix`'i bir
sonraki sürüme al, commit'le ve `vx.y.z` etiketini push et. CI paketleri derler, test eder ve NuGet'e yayınlar
(bu dosyada sürümün bölümü yoksa yayın durur).

## [Unreleased]

### Değişti
- Raporlama paketleri (`CanFx.Reporting`, `.AspNetCore`, `.Documents`, `.EntityFrameworkCore`, `.Jobs`, `.Skia`) ve
  `@canfx/reporting-react` CanFx (Core) reposundan bu repoya taşındı (git geçmişiyle). Paket adları ve ad alanları
  aynı; sürümler bundan sonra Core'dan bağımsız ilerler. Core paketleri NuGet'ten gelir (`CanFxVersion`).
- 0.6.0 ve önceki sürümlerin notları: [Core CHANGELOG](https://github.com/oguzhan-c/Core/blob/main/CHANGELOG.md).
