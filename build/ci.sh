#!/usr/bin/env bash
# CI betiği (GitHub Actions çağırır); yerelde de aynı şekilde çalışır:
#   ./build/ci.sh            restore + build + test + pack
#   ./build/ci.sh restore | build | test | pack | client
#   ./build/ci.sh publish    etiketli derlemede (v1.2.0) paketleri yayınlar; etiket yoksa hiçbir şey yapmaz
#   ./build/ci.sh version    hesaplanan sürümü yazar
# Ortam değişkenleri:
#   CONFIGURATION   Release (varsayılan) / Debug
#   ARTIFACTS       çıktı klasörü (varsayılan: artifacts)
#   CANFX_VERSION, CANFX_FEED   yayınlanmamış CanFx (Core) paketleriyle derleme (Directory.Build.props → CanFxVersion)
#   NUGET_API_KEY   yayın anahtarı (yalnızca publish); NUGET_SOURCE yayın adresi (varsayılan nuget.org)
set -euo pipefail

cd "$(dirname "$0")/.."
CONFIGURATION="${CONFIGURATION:-Release}"
ARTIFACTS="${ARTIFACTS:-artifacts}"
export CI=true                      # golden dosyası eksikse test yazmak yerine hata versin
export DOTNET_NOLOGO=true
export DOTNET_CLI_TELEMETRY_OPTOUT=true

log() { printf '\n==> %s\n' "$*"; }

# Tanımsız CI değişkeni "$(AD)" metni olarak gelebilir: bunları tanımsız say
for variable in CANFX_VERSION CANFX_FEED NUGET_API_KEY NUGET_SOURCE; do
  if [[ "${!variable:-}" == '$('*')' ]]; then unset "$variable"; fi
done

# ------------------------------------------------------------------ sürüm
# Etiket: CI sisteminin değişkeninden, yoksa git'ten (HEAD tam olarak etiketliyse).
release_tag() {
  local tag="${CI_COMMIT_TAG:-${BITBUCKET_TAG:-${TAG_NAME:-}}}"               # GitLab, Bitbucket, Jenkins/Cloud Build
  if [[ -z "$tag" && "${GITHUB_REF_TYPE:-}" == tag ]]; then tag="$GITHUB_REF_NAME"; fi             # GitHub
  if [[ -z "$tag" && "${BUILD_SOURCEBRANCH:-}" == refs/tags/* ]]; then tag="${BUILD_SOURCEBRANCH#refs/tags/}"; fi   # Azure DevOps
  if [[ -z "$tag" && "${CODEBUILD_WEBHOOK_TRIGGER:-}" == tag/* ]]; then tag="${CODEBUILD_WEBHOOK_TRIGGER#tag/}"; fi # AWS
  if [[ -z "$tag" ]]; then tag="$(git describe --tags --exact-match 2>/dev/null || true)"; fi
  printf '%s' "$tag"
}

# v1.2.0 / v1.2.0-rc.1 etiketi → o sürüm (yayınlanır); yoksa VersionPrefix-ci.<derleme no> (yayınlanmaz).
compute_version() {
  local tag prefix number
  tag="$(release_tag)"
  if [[ "$tag" =~ ^v([0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?)$ ]]; then
    VERSION="${BASH_REMATCH[1]}"
    IS_RELEASE=true
    return
  fi
  prefix="$(sed -n 's:.*<VersionPrefix>\(.*\)</VersionPrefix>.*:\1:p' Directory.Build.props | head -n 1)"
  number="${GITHUB_RUN_NUMBER:-${CI_PIPELINE_IID:-${BUILD_BUILDID:-${BITBUCKET_BUILD_NUMBER:-${BUILD_NUMBER:-${CODEBUILD_BUILD_NUMBER:-}}}}}}"
  if [[ -n "$number" ]]; then VERSION="$prefix-ci.$number"; else VERSION="$prefix-local"; fi
  IS_RELEASE=false
}
compute_version

restore() {
  log "restore"
  echo "    .NET SDK $(dotnet --version)"
  dotnet restore Reporting.slnx
}

build() {
  log "build ($CONFIGURATION, sürüm $VERSION)"
  dotnet build Reporting.slnx -c "$CONFIGURATION" --no-restore -p:Version="$VERSION"
}

run_tests() {
  log "test ($CONFIGURATION)"
  rm -rf "$ARTIFACTS/test-results"
  dotnet test --solution Reporting.slnx -c "$CONFIGURATION" --no-build \
    --results-directory "$ARTIFACTS/test-results" --report-xunit-junit
}

pack() {
  log "pack (sürüm $VERSION)"
  rm -rf "$ARTIFACTS/packages"
  # --no-build: test edilen ikililer paketlenir (build aynı sürümle yapılmış olmalı)
  dotnet pack Reporting.slnx -c "$CONFIGURATION" --no-build -p:Version="$VERSION" -o "$ARTIFACTS/packages"
  printf '    %s paket\n' "$(find "$ARTIFACTS/packages" -name '*.nupkg' | wc -l | tr -d ' ')"
}

publish() {
  if [[ "$IS_RELEASE" != true ]]; then
    log "publish atlandı (etiketli derleme değil; sürüm $VERSION)"
    return
  fi
  log "publish $VERSION"
  if ! grep -qE "^## \[$VERSION\]" CHANGELOG.md; then
    echo "    CHANGELOG.md'de '## [$VERSION]' bölümü yok: önce değişiklikleri yaz." >&2
    exit 1
  fi
  if [[ -z "${NUGET_API_KEY:-}" ]]; then
    echo "    NUGET_API_KEY tanımlı değil (CI'ın gizli değişkenlerine ekle)." >&2
    exit 1
  fi
  # .snupkg sembol paketleri aynı klasörde olduğu için birlikte gider; aynı sürüm zaten varsa atlanır
  dotnet nuget push "$ARTIFACTS/packages/*.nupkg" \
    --api-key "$NUGET_API_KEY" \
    --source "${NUGET_SOURCE:-https://api.nuget.org/v3/index.json}" \
    --skip-duplicate
}

client() {
  log "reporting-designer sözdizimi denetimi"
  for file in clients/reporting-designer/*.js clients/reporting-designer/tests/*.js; do
    node --check "$file"
  done
  log "web arayüzü duman testleri"
  node clients/reporting-designer/tests/pivot.test.js
  node clients/reporting-designer/tests/designer.test.js
  node clients/reporting-designer/tests/i18n.test.js
  node clients/reporting-designer/tests/viewer.test.js
}

case "${1:-all}" in
  restore) restore ;;
  build) build ;;
  test) run_tests ;;
  client) client ;;
  pack) pack ;;
  publish) publish ;;
  version) echo "$VERSION" ;;
  all) restore; build; run_tests; pack ;;
  *) echo "Kullanım: $0 [all|restore|build|test|pack|publish|version|client]" >&2; exit 2 ;;
esac
