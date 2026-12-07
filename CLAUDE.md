# CLAUDE.md

**[PLAN.md](PLAN.md) bu projenin tek kaynak dokümanıdır.** Ürün kapsamı, mimari, milestone'lar, kabul kriterleri ve açık kararlar orada. Bu dosya yalnızca çalışma kurallarını ve kullanıcının oturumlarda verdiği kalıcı tercihleri tutar; PLAN.md ile çelişirse PLAN.md geçerlidir, ama çelişkiyi kullanıcıya bildir.

## Çalışma kuralları (PLAN.md §2'den)

1. **Döngü:** Her milestone'da discover → plan → write → verify. Kod yazmadan önce kısa bir plan yaz ve dosya listesini göster.
2. **Milestone sınırı:** Bir milestone'un kabul kriterleri sağlanmadan sonrakine geçme. Her milestone sonunda dur, özet ver ve onay bekle.
3. **Clean Architecture zorunlu.** Bağımlılık yönü: `Api → Application → Domain`, `Infrastructure* → Application/Domain`. Domain hiçbir projeye ve hiçbir NuGet paketine bağımlı değildir.
4. **SonarQube kalitesi:** `Nullable` enable, `TreatWarningsAsErrors=true`, `AnalysisLevel=latest-recommended`, `.editorconfig` kuralları. Bilişsel karmaşıklığı düşük metotlar, magic number yok, `async` metotlarda `CancellationToken`.
5. **Test:** Her milestone kendi testleriyle gelir. RDF/Turtle/R2RML/SHACL çıktıları **Verify** snapshot testleriyle sabitlenir. Coverage `coverlet` ile toplanır.
6. **LLM sınırı:** LLM asla Turtle, SQL DDL veya kod üretmez; yalnızca JSON şemaya uyan öneriler döner. Veri değerleri ve kolon yorumları promptta "veri" olarak etiketlenir.
7. **Açık kararlar** (PLAN.md §10) karşına çıkarsa varsayılanı uygula ve özet mesajında belirt; geri dönüşü zor bir kararsa dur ve sor.
8. Kod, identifier'lar, commit mesajları ve UI metinleri **İngilizce**. UI metinleri resource dosyasından gelir (i18n hazır).
9. Yeni paket eklemeden önce gerekçesini yaz. Bu plandaki paketler dışında bir şey eklemen gerekiyorsa sor.

## Kullanıcı tercihleri

### Commit ve push
- Her milestone sonunda, kullanıcı milestone'u **onayladıktan sonra** tek bir commit at. Bunun dışında commit yapma.
- Commit mesajı İngilizce.
- Kullanıcı açıkça söylemeden **push yapma**. Remote'u kullanıcı yönetir.
- Her milestone raporundan önce temiz bir clone'da build ve testleri çalıştır.
- Commit'lenmemiş veri üzerinde `git checkout` / `git restore` kullanma; gerekiyorsa önce yedek al.

### Paket ve sürüm politikası
- Tüm NuGet paket sürümleri [Directory.Packages.props](Directory.Packages.props)'ta sabitlenir (central package management, transitive pinning açık). `.csproj` içinde sürüm yazılmaz.
- .NET SDK sürümü [global.json](global.json) ile kilitlidir (`rollForward: latestPatch`).
- npm bağımlılıkları tam sürümle yazılır (`web/.npmrc`: `save-exact=true`) ve `package-lock.json` commit'lenir.
- PLAN.md'de adı geçmeyen her paket için önce gerekçe yaz ve kullanıcı onayı al.
- SonarAnalyzer.CSharp tüm projelerde etkindir. Kural seviyeleri `.editorconfig` dosyalarından yönetilir. Generated dosyalar (`obj/**`, `*.g.cs`, `*.generated.cs`, `*.designer.cs`) analiz dışıdır. Test projelerine özgü gevşetmeler yalnızca [tests/.editorconfig](tests/.editorconfig)'de durur.
- Verify 32.0.1'e sabit (son MIT sürümü). 33+ OSMF lisanslı; yükseltme yapma. Uyumsuzluk çıkarsa dur ve sor; alternatif kendi snapshot yardımcımız.

## Komutlar

```bash
dotnet build TablesToMeaning.slnx                     # uyarılar hata sayılır
dotnet test --solution TablesToMeaning.slnx --coverlet --coverlet-output-format cobertura
dotnet run --project src/TablesToMeaning.AppHost      # Aspire: Api + Vite dev server
dotnet run --project tools/TablesToMeaning.SampleBuilder -- verify-samples   # örnek DB checksum'ları
dotnet run --project tools/TablesToMeaning.SampleBuilder -- evaluate-queries # ablation tablosu (yalnızca dosya okur)
scripts/precompute-queries.sh                            # gerçek LLM, ücretli: yalnızca kullanıcı çalıştırır
python3 tools/ci/coverage-gate.py --min 92.8 TestResults/coverage.cobertura*.xml # .NET coverage alt sınırı (CI ile aynı)
cd web && npm ci && npm run lint && npm test && npm run build
docker compose up --build                                # http://localhost:8080
```

Testler Microsoft.Testing.Platform ile çalışır (`global.json` → `test.runner`). Coverage için `coverlet.MTP`, web'de `@vitest/coverage-v8` kullanılır.

## Snapshot ve örnek veri kuralları

- Verify snapshot'ları `tests/TablesToMeaning.Infrastructure.Tests/Snapshots/*.verified.*` (RDF/Turtle/R2RML/SHACL) ve `tests/TablesToMeaning.Api.IntegrationTests/Snapshots/*.verified.*` (MCP araç şemaları) altında commit'lenir. Yeni veya değişen snapshot'ı yalnızca `*.received.*` içeriğini inceledikten sonra, bilinçli olarak `.verified` adına taşıyarak kabul et; otomatik kabul yok.
- Örnek veritabanları (`samples/*/db.sqlite`) ve vendored kaynaklar checksum'la sabitlidir. Değiştirmek için SampleBuilder komutunu `--update-checksum` ile çalıştır ve nedenini özet mesajında belirt. `samples/**/source/**` dosyalarına elle dokunma.
