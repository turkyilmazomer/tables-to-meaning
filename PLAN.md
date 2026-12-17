# Tables to Meaning — Uygulama Planı (Claude Code için)

> Bu dosyayı repo köküne koy. Claude Code'a ilk mesaj olarak şunu ver:
> **"PLAN.md'yi baştan sona oku. 'Çalışma kuralları' bölümüne uy. M0 ile başla; M0 bitince dur ve onayımı bekle."**

---

## 1. Ürün özeti

Tables to Meaning, bir SQL veritabanından **ontolojinin nasıl kurulduğunu ve bir AI ajanı tarafından nasıl kullanıldığını** adım adım, yaparak öğreten açık kaynak bir web uygulamasıdır.

Kullanıcı iki yoldan birini seçer:

1. **Explore (örneklerden öğren):** Northwind, Chinook ve sentetik havacılık veritabanları için hazır, açıklamalı bir "walkthrough" vardır. Kullanıcı her adımda hangi kararın neden verildiğini görür.
2. **Build (kendininkini kur):** Kullanıcı kendi SQLite dosyasını yükler ve aynı adımları rehberli olarak kendi verisinde yapar. Sonunda ontolojiyi dışa aktarır.

### Rehberli akışın altı adımı

Her iki yol da aynı altı adımdan geçer. Her adımda önce kullanıcı karar verir, sonra sistemin (deterministik + LLM) önerisini ve gerekçesini görür.

| # | Adım | Kullanıcının kararı | Öğretilen kavram |
|---|------|--------------------|------------------|
| 1 | Classify tables | Bu tablo bir kavram mı (class), iki kavram arasındaki ilişki mi (link table), bir değer listesi mi (enum)? | Class vs relationship |
| 2 | Name concepts | `InvoiceLine` gerçekte ne? Etiket, açıklama, eşanlamlılar | İş dili, etiketleme |
| 3 | Define relationships | İlişkinin adı, yönü, karakteristiği (transitive, inverse, functional) | Object property, reasoning |
| 4 | Define metrics | "Revenue" tam olarak nasıl hesaplanır? Tanımı onayla | Semantic layer, certified definition |
| 5 | Ask questions | Ajan soruyu ontolojiyle cevaplar; aynı soru ontolojisiz de sorulur (ablation) | Ontolojinin değeri |
| 6 | Break it | Kullanıcı bilerek yanlış bir tanım onaylar, cevabın bozulduğunu görür | Neden insan onayı gerekir |

Ayrıca **Auto mode**: adım 1–4'ü tek tıkla kurar (rehberli akışın kısayolu). Explore'da walkthrough'un cevaplarını, Build'de önerileri uygular (M6'da değişti: hazır cevaplar walkthrough ontolojisiyle hazırlandığı için Explore'da öneriler onları "stale" gösteriyordu).

### Kapsam dışı (MVP)
SQL dump yükleme, canlı DB bağlantısı, kullanıcı hesapları, tam ontoloji editörü, OWL DL reasoning, AdventureWorks/WWI, NL→SPARQL (v0.2). (MCP M10'a, Ossie export M12'ye, NVIDIA Auto Ontology karşılaştırması M11 ve M12'ye alındı.)

---

## 2. Çalışma kuralları (Claude Code için)

1. **Döngü:** Her milestone'da discover → plan → write → verify. Kod yazmadan önce kısa bir plan yaz ve dosya listesini göster.
2. **Milestone sınırı:** Bir milestone'un kabul kriterleri sağlanmadan sonrakine geçme. Her milestone sonunda dur, özet ver ve onay bekle.
3. **Clean Architecture zorunlu.** Bağımlılık yönü: `Api → Application → Domain`, `Infrastructure* → Application/Domain`. Domain hiçbir projeye ve hiçbir NuGet paketine bağımlı değildir.
4. **SonarQube kalitesi:** `Nullable` enable, `TreatWarningsAsErrors=true`, `AnalysisLevel=latest-recommended`, `.editorconfig` kuralları. Bilişsel karmaşıklığı düşük metotlar, magic number yok, `async` metotlarda `CancellationToken`.
5. **Test:** Her milestone kendi testleriyle gelir. RDF/Turtle/R2RML/SHACL çıktıları **Verify** snapshot testleriyle sabitlenir. Coverage `coverlet` ile toplanır.
6. **LLM sınırı:** LLM asla Turtle, SQL DDL veya kod üretmez; yalnızca JSON şemaya uyan öneriler döner. Veri değerleri ve kolon yorumları promptta "veri" olarak etiketlenir.
7. **Açık kararlar** (bölüm 10) karşına çıkarsa varsayılanı uygula ve özet mesajında belirt; geri dönüşü zor bir kararsa dur ve sor.
8. Kod, identifier'lar, commit mesajları ve UI metinleri **İngilizce**. UI metinleri resource dosyasından gelir (i18n hazır).
9. Yeni paket eklemeden önce gerekçesini yaz. Bu plandaki paketler dışında bir şey eklemen gerekiyorsa sor.

---

## 3. Teknoloji yığını

| Alan | Seçim |
|------|-------|
| Runtime | .NET 10, ASP.NET Core minimal API |
| Orkestrasyon (dev) | .NET Aspire (AppHost + ServiceDefaults) |
| RDF, SPARQL, serializer'lar | `dotNetRdf` 3.5.x |
| SHACL | `dotNetRdf.Shacl` 3.5.x |
| SQLite | `Microsoft.Data.Sqlite` + `SQLitePCLRaw` (authorizer ve progress handler için) |
| LLM | `Microsoft.Extensions.AI` (`IChatClient`), OpenAI uyumlu sağlayıcı + Ollama |
| Gerçek zamanlı | Server-Sent Events |
| Frontend | React + Vite + TypeScript + Cytoscape.js (+ `cytoscape-elk`) |
| Test | xUnit, Verify, FluentAssertions yerine `Shouldly` (lisans sorunu yok), coverlet |
| Paketleme | Docker (multi-stage), `docker-compose.yml` |
| Hosted demo | Railway |

**.NET'te hazır olmayan ve kendimiz yazacağımız üç bileşen:**
- **Materializer:** Kendi ürettiğimiz R2RML'i uygulayan basit materyalizasyon (tablo → class, kolon → data property, FK → object property).
- **Rule reasoner:** OWL 2 RL alt kümesi. Motor C# ile, dizinlenmiş bellek içi üçlüler üzerinde çalışır (dotNetRdf'in bellek içi SPARQL motoru Chinook'ta 10 dakikayı aştı). Her kuralın okunabilir SPARQL tanımı `Rules/{id}.rq` dosyasında durur, "Why?" panelinde gösterilir; bir eşdeğerlik testi her kuralın küçük graflarda C# motoru ile SPARQL sürümünde aynı sonucu verdiğini doğrular. Her çıkarılan üçlü kural adı + öncül üçlüleri ile saklanır.
- **SQL guard:** SQL parse etmek yerine SQLite authorizer (yalnızca SELECT/READ + izinli tablolar + `WITH RECURSIVE`) + progress handler (zaman aşımı) + satır limiti; guard bağlantısında küçük page cache ve diskte geçici veri, böylece sonsuz özyineleme zaman aşımına kadar belleği büyütemez.

---

## 4. Çözüm yapısı

```text
tables-to-meaning/
├─ src/
│  ├─ TablesToMeaning.Domain/                # Saf model, iş kuralları
│  ├─ TablesToMeaning.Application/           # Use case'ler, pipeline, rehberli akış, port arayüzleri
│  ├─ TablesToMeaning.Infrastructure/        # SQLite, LLM, session dosya deposu, SQL guard
│  ├─ TablesToMeaning.Infrastructure.Semantics/  # dotNetRDF: mapping, R2RML, SHACL, reasoner, export
│  ├─ TablesToMeaning.Api/                   # Endpoint'ler, SSE, rate limit, statik web
│  ├─ TablesToMeaning.AppHost/               # Aspire
│  └─ TablesToMeaning.ServiceDefaults/
├─ web/                                         # React + Vite + TS
├─ samples/
│  ├─ northwind/  (db.sqlite, walkthrough.json, questions.json, precomputed/)
│  ├─ chinook/    (aynı yapı)
│  └─ aero/       (aynı yapı; db seed aracıyla üretilir)
├─ tools/
│  └─ TablesToMeaning.SampleBuilder/         # Aero DB seed + precomputed çıktı üretimi (CLI)
├─ tests/
│  ├─ TablesToMeaning.Domain.Tests/
│  ├─ TablesToMeaning.Application.Tests/
│  ├─ TablesToMeaning.Infrastructure.Tests/
│  └─ TablesToMeaning.Api.IntegrationTests/
├─ Directory.Build.props   # Nullable, TreatWarningsAsErrors, analyzers
├─ Directory.Packages.props # Central package management
├─ .editorconfig
├─ docker-compose.yml
└─ PLAN.md
```

### Domain'deki temel tipler

```csharp
// Şema
public sealed record SchemaModel(IReadOnlyList<TableInfo> Tables, IReadOnlyList<ForeignKeyInfo> ForeignKeys);
public sealed record ColumnProfile(string Column, double NullRatio, long DistinctCount, IReadOnlyList<string> TopValues, ValuePattern Pattern);

// Ontoloji
public sealed record OntologyModel(string BaseIri, IReadOnlyList<OntClass> Classes,
    IReadOnlyList<OntObjectProperty> ObjectProperties, IReadOnlyList<OntDataProperty> DataProperties,
    IReadOnlyList<OntMetric> Metrics);
public enum TableRole { Concept, LinkTable, Enumeration }
public enum PropertyCharacteristic { Transitive, Symmetric, Functional, InverseFunctional }
public sealed record OntMetric(string Id, string Label, string Description, string SqlExpression, IReadOnlyList<string> UsesPropertyIds, Provenance Provenance);

// Provenance
public enum ProvenanceKind { DirectMapping, Inferred, LlmSuggested, UserAccepted, UserEdited }
public sealed record Provenance(ProvenanceKind Kind, double? Confidence, IReadOnlyList<Evidence> Evidence, string? Rationale);

// Öneri ve rehberli akış
public sealed record Suggestion(string Id, GuidedStepKind Step, string TargetId, string ProposedValue, Provenance Provenance);
public enum GuidedStepKind { ClassifyTables, NameConcepts, DefineRelationships, DefineMetrics, AskQuestions, BreakIt }
public sealed record Decision(string TargetId, GuidedStepKind Step, string UserValue, bool MatchedSuggestion);

// Sorgu
public sealed record QueryTrace(string Question, IReadOnlyList<ConceptLink> LinkedConcepts,
    IReadOnlyList<OntologyPath> Paths, string GeneratedSql, IReadOnlyList<GuardDecision> GuardDecisions,
    QueryResult Result, int RepairAttempts);
```

### Application'daki portlar (Infrastructure uygular)

`ISchemaReader`, `IProfiler`, `IForeignKeyInferrer`, `ISuggestionEngine` (deterministik + LLM birleşik), `ILlmClient` sarmalayıcısı, `IOntologyProjector` (OntologyModel → RDF), `IMappingGenerator` (R2RML), `IShapeGenerator` (SHACL), `IMaterializer`, `IReasoner`, `IShaclValidator`, `IQueryPlanner`, `ISqlGuardedExecutor`, `IExporter`, `ISessionStore`, `IWalkthroughRepository`.

---

## 5. Walkthrough formatı (Explore yolu)

Her örnek veritabanı için `samples/{db}/walkthrough.json` rehberli akışın "doğru" kararlarını ve açıklamalarını taşır. Explore modunda kullanıcı kararını verir, sonra bu açıklamayı görür.

```json
{
  "database": "chinook",
  "steps": [
    {
      "step": "ClassifyTables",
      "items": [
        { "target": "InvoiceLine", "expected": "Concept",
          "explanation": "InvoiceLine has its own attributes (UnitPrice, Quantity), so it is a concept, not just a link between Invoice and Track." },
        { "target": "PlaylistTrack", "expected": "LinkTable",
          "explanation": "PlaylistTrack has only two foreign keys and no attributes: it is the many-to-many relationship 'Playlist contains Track'." }
      ]
    },
    {
      "step": "DefineRelationships",
      "items": [
        { "target": "Employee.ReportsTo", "expected": { "name": "reportsTo", "characteristics": ["Transitive"] },
          "explanation": "If A reports to B and B reports to C, A indirectly reports to C. Marking it transitive lets the reasoner infer the whole chain." }
      ]
    }
  ]
}
```

Walkthrough içerikleri M2'de taslak olarak yazılır; ben (Ömer) gözden geçireceğim.

---

## 6. Milestone'lar

### M0 — İskelet ve standartlar
- Solution ve projeler (bölüm 4), `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`.
- Aspire AppHost: Api + web (Vite dev server).
- React shell: üç panel düzeni (sol: adım/pipeline, orta: graph alanı, sağ: detay), alt sorgu çubuğu (boş).
- `/health` endpoint, Dockerfile (multi-stage, web build dahil), `docker-compose.yml`.
- GitHub Actions: build + test + coverage raporu.
- **Kabul:** `dotnet test` yeşil; `docker compose up` ile boş arayüz açılıyor; analyzer uyarısı yok.

### M1 — Şema, profil ve Direct Mapping (Explore'un temeli)
- `samples/northwind` ve `samples/chinook` SQLite dosyalarını ekle (kaynak ve lisansı README'ye yaz; bulamazsan sor).
- Ingest: `Mode=ReadOnly`, `immutable=1`, `PRAGMA integrity_check`, limitler (20 MB, 100 tablo; M6'da 2.000.000 satır eklendi).
- `ISchemaReader` (sqlite_schema, pragma_table_info, pragma_foreign_key_list, pragma_index_list).
- `IProfiler`: null oranı, ayrık sayı, min/max, top 5 değer, değer deseni (email, date, ISO country, 3-letter code, numeric id).
- `IForeignKeyInferrer`: isim eşleşmesi + değer kapsama (≥ %95). Çıkarılan FK'ler `Inferred`.
- Direct Mapping → `OntologyModel` (her tablo bir Concept, her FK bir object property).
- `IOntologyProjector` → Turtle (Verify snapshot).
- Session: 128 bit rastgele ID, session başına klasör, 24 saat TTL temizleyen `IHostedService`.
- SSE: `stage.started / stage.artifact / stage.completed`.
- UI: örnek seçimi, Cytoscape + ELK graph, düğüme tıklayınca kaynak tablo + kolon profilleri.
- **Kabul:** Northwind ve Chinook graph olarak görünüyor; FK'siz bir test DB'sinde ilişkiler çıkarılıyor; Turtle snapshot'ları sabit.

### M2 — Rehberli akış: adım 1–3 (deterministik öneriler)
- Domain: `TableRole`, `Suggestion`, `Decision`, rehberli session durumu (hangi adımda, hangi kararlar).
- Deterministik öneri kuralları:
  - Classify: yalnızca 2 FK'den oluşan PK → LinkTable; az satırlı, tek metin kolonlu, çok referans alan tablo → Enumeration; diğerleri Concept.
  - Name: PascalCase/snake_case'i insan okunur etikete çevir, çoğulu tekile indir.
  - Relationships: self-referencing FK → Transitive adayı.
- Use case'ler: `StartGuidedSession`, `GetStepItems`, `SubmitDecision`, `RevealSuggestion`, `CompleteStep`.
- `walkthrough.json` formatı + Chinook ve Northwind için 1–3. adım taslak içerikleri.
- UI: adım çubuğu (1–6), her öğe için "kararını ver → önerimizi gör → açıklamayı oku" kartı; graph her kararla güncellenir; karar sayacı ("8/11 öneriyle aynı").
- **Kabul:** Chinook'ta 1–3. adımlar uçtan uca yapılabiliyor; kullanıcı kararları ontolojiyi ve graph'ı değiştiriyor; Application testleri karar akışını kapsıyor.

### M3 — LLM önerileri ve Auto mode
- `ILlmClient` (`IChatClient` üstünde), sağlayıcı ayarları `appsettings` + ortam değişkeni; BYO key desteği (yalnızca istek süresince bellekte).
- Tablo tablo, FK sırasıyla ilerleyen öneri üretimi; JSON şema ile structured output; her öneri `evidence`, `confidence`, `rationale` taşır.
- Doğrula + onar döngüsü: öneri modele uygulanır, yapısal kontrol başarısızsa en fazla 2 tur geri gönderilir.
- Kendine referans veren ilişkiler (ReportsTo, ParentId, ManagerId vb.) için aynı tablonun PK'sına karşı değer kapsama testiyle çıkarım kuralı.
- Deterministik ve LLM önerilerini birleştiren `ISuggestionEngine` (çakışmada ikisini de göster).
- "LLM'e gönderilecekler" önizlemesi + "schema-only" modu (örnek değer gönderme).
- Auto mode: tüm önerileri kabul ederek akışı tek tıkla tamamlar.
- `tools/SampleBuilder`: aero DB seed (≈10 tablo, şifreli kolon adları `FLT_NO`, `DEP_STN`, `ACT_REG`, FK tanımı yok, gerçek havayolu adları, UI'da "Synthetic data" bandı) + örneklerin LLM çıktılarını `precomputed/` altına yazan komut.
- **Kabul:** Aero DB'de şifreli kolonlar kanıtlı önerilerle anlamlı kavramlara dönüşüyor; precomputed çıktılarla örnekler LLM çağrısı yapmadan çalışıyor; LLM istemcisi testlerde fake ile değiştirilebiliyor.

### M4 — Adım 4, mapping, reasoning ve SHACL
- Adım 4: metrik tanımlama. Öneriler (ör. Chinook Revenue = `SUM(InvoiceLine.UnitPrice * InvoiceLine.Quantity)`) + kullanıcı onayı; metrik ifadesi SQL guard'dan geçirilerek doğrulanır.
- `IMappingGenerator` (R2RML Turtle), `IShapeGenerator` (NOT NULL, UNIQUE, FK, profil aralıklarından SHACL).
- `IMaterializer`: limit 200.000 üçlü (aşılırsa kullanıcıya bildir). 200.000 üçlü limiti reasoning ile çıkarılan üçlüler dahil kontrol edilir.
- `IReasoner`: kurallar `rdfs:subClassOf`, `rdfs:subPropertyOf`, `rdfs:domain`, `rdfs:range`, `owl:inverseOf`, `owl:TransitiveProperty`, `owl:SymmetricProperty`, `owl:hasValue` ile tanımlı sınıflar. Sabit noktaya kadar çalışır; çıkarımlar ayrı tutulur, kural + öncüllerle. Motor C#; kuralların SPARQL tanımları `.rq` dosyalarında, eşdeğerlik testiyle (bkz. bölüm 3).
- `IShaclValidator` → kalite paneli (ihlal + ilgili satırlar).
- UI: çıkarılan kenarlar kesik çizgi; tıklayınca "Why?" paneli; pipeline zaman çizelgesinde aşama artefaktları (Turtle, R2RML, SHACL raporu) görüntülenebilir.
- **Kabul:** Chinook'ta `reportsTo` transitive işaretlenince dolaylı raporlama zinciri çıkarılıyor ve "Why?" açıklaması doğru kuralı gösteriyor; Northwind için SHACL raporu üretiliyor; R2RML/SHACL snapshot testleri sabit.

### M5 — Adım 5–6: sorgulama, ablation, Break it
- Kavram bağlama (LLM + etiket/eşanlamlı listesi), yol planlama (ontoloji grafiğinde en kısa yollar, deterministik), NL→SQL (promptta yalnızca ilgili kavramlar, mapping'ler, metrikler ve yollar).
- Metrik makroları: model SQL'de `{{metric:id}}` yazar; sunucu sertifikalı ifadeyi sorgunun takma adlarıyla yerleştirir. Metrik değişince sorgu modelsiz yeniden açılır.
- Explore LLM çağırmaz: `questions.json`'daki hazır soruların izleri (ontolojili ve yalnızca DDL) `precomputed/queries.json`'da; SQL oturum veritabanında guard'dan yeniden çalışır. İzin dayandığı ontoloji öğeleri parmak iziyle karşılaştırılır (aynı → güncel, yalnızca metrik farklı → yeniden açılır, başka fark → "walkthrough ontolojisiyle hazırlandı" notu).
- Serbest metin yalnızca BYO key ile; `QueryQuota:Enabled=false` varsayılan. Açılırsa IP başına günde 3, toplam 30 soru (bellek içi, IP'ler günlük anahtarla HMAC'lenir).
- `ISqlGuardedExecutor`: ayrı read-only bağlantı, authorizer, 2 sn zaman aşımı, 500 satır, en fazla 2 onarım turu. `WITH RECURSIVE` izinli; sonsuz özyinelemenin zaman aşımıyla durduğu ve bellek kullanımının sınırlı kaldığı testle doğrulanır.
- SQL guard: tek komutta birden fazla ifade asla kabul edilmez; bunu doğrulayan test zorunlu.
- Kapsam kontrolü: ontoloji soruyu kapsamıyorsa SQL üretme, eksik kavramı söyle.
- Ablation: aynı soru yalnızca DDL ile; iki SQL diff + iki sonuç; `questions.json`'daki altın SQL ile doğruluk işareti. Ölçüm: maliyet için yalnızca Sonnet 5.5, soru ve koşul başına tek çalıştırma (tahmini ~$2,2); rapor tek tekrarlı ölçümün daha az kesin olduğunu belirtir; `docs/query-evaluation.md` kayıtlı izlerden üretilir ve farkın iş tanımlarına erişimin değerini gösterdiğini açıkça yazar.
- Break it: kullanıcı bir metriği/ilişkiyi bilerek değiştirir, aynı soru yeniden çalışır, fark vurgulanır.
- Break it, tamamlanmış bir adımdaki kararı değiştirmeyi destekler; OntologyBuilder sonraki adımları yeniden hesaplar ve etkilenen kararlar işaretlenir (review / updated / dropped / added). İki katman: adım 6'da kopya üzerinde what-if ("Keep" ile kalıcı), adım 1–4'te doğrudan düzenleme.
- UI: sorgu izi animasyonu (sorudaki kavramlar → graph'ta yol → SQL → sonuç).
- `questions.json` her örnek için 5–8 soru + altın SQL; bunlar aynı zamanda entegrasyon testi.
- **Kabul:** Üç örnekte ablation ölçüm tablosu üretiliyor (ontolojili/ontolojisiz doğruluk). Fark ölçülür, ön tahminlerle karşılaştırılır ve dürüstçe raporlanır. Kapsam dışı soruların reddedilmesi kritere girmez; ayrı bulgu olarak raporlanır. (İlk ölçümden sonra değişti: önceki kriter "en az iki örnekte ölçülebilir fark" idi; ilk ölçümde soruların iş tanımını kendileri içerdiği görüldü, tanımı içermeyen ikinci tur sorular ön tahminleriyle eklendi.)

### M6 — Build yolu, export, güvenlik, yayın
- Kullanıcı SQLite yükleme (Build yolu) — aynı rehberli akış, walkthrough açıklamaları yerine yalnızca öneri gerekçeleri.
- Export: Turtle, RDF/XML (OWL), JSON-LD, R2RML, SHACL; base IRI seçimi; provenance annotation'larını dahil et/etme.
- Güvenlik sertleştirme: rate limiter, IP başına günlük LLM kotası (M5'te kapalı varsayılanla eklendi; BYO key yoksa), container non-root + read-only filesystem (session klasörü ve SQLite geçici dizini hariç), loglarda key/veri yok.
- Railway proxy'si arkasında X-Forwarded-For sahteciliğine karşı ForwardedHeaders ayarı doğrulanır.
- Eşit uzunluktaki belirsiz yolların hepsinin join'i prompta yazılır; varsa diğer prompt değişiklikleriyle birlikte tek bir yeniden ölçüm yapılır.
- README (EN), mimari doküman, katkı rehberi, Apache-2.0 lisansı.
- Kural gerekçeleri ve kanıt metinleri sunucuda metin olarak değil, kural kodu + parametre olarak dönsün; metinler i18n dosyasından üretilsin.
- Kararlar walkthrough ile aynıysa bilgi grafı önceden hesaplanıp cache'ten gelir; Railway'de eşzamanlı kullanıcılar için CPU yükü ölçülür.
- Railway deploy.
- **Kabul:** Public demo URL'inde Explore ve Build yolları çalışıyor; export dosyaları başka bir araçta (ör. Protégé) açılabiliyor.

### M7 — Kullanılabilirlik (yayından sonra, kullanıcı geri bildirimiyle)
Sıra: yönlendirme → graf tasarımı → API anahtarı alanı → Türkçe → (düşük öncelik) cache kopyalama.
- **7.1 Yönlendirme:** başlangıç ekranında "ne yapar" ve 3 adımlı yol; Explore/Build farkı; her adımın başında "şimdi ne yapmalısın" satırı; sıradaki eylem vurgulanır; terimlere üzerine gelince açılan tanımlar; grafın ilk hâlinde açıklama. Modal tur yok; yönlendirme kapatılabilir ve tercih hatırlanır.
- **7.2 Graf tasarımı:** önce görsel taslak (önce/sonra) ve onay. Role göre renk + şekil, okunur etiket + kaynak tablo, eğri kenarlar ve etiket arka planı (çakışma yok), sakin çıkarım stili, komşu vurgusu, açık/koyu temada kontrast.
- **7.3 API anahtarı alanı:** alan kalır; arkasında açıklama: anahtar yalnızca bu istekle gider, saklanmaz ve loglanmaz; harcama limitli ayrı anahtar önerilir; Anthropic Console bağlantısı. Parola alanı, temizle düğmesi; tarayıcı depolamasına yazılmadığı test edilir. Sunucu kotası kapalı kalır.
- **7.4 Türkçe:** `tr.json` ile tam arayüz çevirisi ve dil seçici. Varsayılan: tarayıcı dili Türkçeyse Türkçe, değilse İngilizce; kullanıcının seçimi hatırlanır ve tarayıcı dilinin önüne geçer. Kullanıcıya görünen sunucu hataları (yükleme reddi, guard hataları, kota/limit, oturum süresi dolması) kod + parametre olarak döner, metinler i18n'den gelir. Eşlik testi UI metinlerini, kural gerekçelerini ve hata kodlarını kapsar. Walkthrough açıklamaları ve hazır sorular şimdilik İngilizce; Türkçe seçildiğinde bu bölümlerin başında "Örnek açıklamaları şimdilik İngilizce" notu çıkar. Türkçe metinler ayrı dosya olarak kullanıcıyla birlikte gözden geçirilir.
- **7.5 (düşük öncelik):** 30 eşzamanlı Chinook kullanıcısında cache geri yüklemesi ~15 sn (diske ~300 MB eşzamanlı kopya); dosya paylaşımıyla iyileştirme, önce ölçüm.
- **Kabul:** ilk kez gelen biri her ekranda ne yapacağını sayfadan okuyabiliyor (her ekranın ekran görüntüsü); graf etiketleri üç örnekte çakışmıyor; arayüz Türkçe ve İngilizce eksiksiz; temiz kopyada build ve testler yeşil.
- **Durum (7 Aralık 2026):** 7.1–7.4 yapıldı. 7.5 ertelendi: dosya paylaşımı (sembolik bağlantı) cache girdisi silindiğinde eski oturumları bozar; gerçekçi demo trafiğinde (birkaç eşzamanlı kullanıcı) geri yükleme 0,1–1 sn. Türkçe metinler kullanıcıyla birlikte gözden geçirilecek.

### M8 — Mobil ve anlaşılırlık (tamamlandı, v1.0.0)
- Telefon ve tablet düzeni (Adımlar / Graf / Ayrıntılar sekmeleri); masaüstünde katlanır araç bölümleri ve Otomatik mod kartı.
- Graf görünümleri "Ontoloji / Veri" (açıklamalı; Veri görünümü önce 30 satır çizer); anahtar etiketi "Kendi soruların için gerekli; hazır sorular anahtarsız çalışır"; hazır sorular vurgulu.
- Her adımda "Perde arkası" ve `docs/how-it-works(.tr).md`; Türkçe README; kurulum rehberi; sürüm etiketinde GHCR imajı (amd64 + arm64) ve GitHub Release. v1.0.0 yayımlandı.

### M9 — Sade tasarım (tamamlandı)
- Adımlar başlıkta yatay şerit; sol panelde yalnızca adımın görevi, ilerleme ve öğe kartları; sağda yalnızca karar ya da katlanmış yardım; soru çubuğu yalnızca 5. adımda.
- Başlangıç ekranı tam genişlik; Chinook "İlk kez mi? Buradan başla" notuyla ilk sırada. (Planlanan basit "Kütüphane" örneği kullanıcı kararıyla yapılmadı.)

### M10 — Kendi AI asistanınla sor (MCP) (tamamlandı)
Kullanıcı kendi MCP istemcisini (claude.ai, Claude Desktop, VS Code, Cursor, Claude Code) `/mcp` adresine bağlar; ajan ontolojiyi araçlarla okur, tek bir SELECT yazar, sorguyu sunucunun SQL koruması çalıştırır. Sunucuda model ve anahtar yok.
- **Girişler:** `open_sample("chinook"|"northwind"|"aero")` oturum kodu istemez (walkthrough ontolojisi, sunucu açılışında bir kez kurulur, paylaşımlı ve salt okunur). `open_session(connectionCode)` yalnızca kullanıcının kendi ontolojisi/yüklemesi için; kod oturum kimliği değildir, 5. adımda üretilir, salt okunur, iptal edilebilir, oturumla biter, yalnızca SHA-256 özeti saklanır.
- **Araçlar** (hepsi salt okunur; açıklamaları çağrı sırasını söyler: open → get_ontology → find_paths → run_query): `open_sample`, `open_session`, `get_ontology`, `find_paths`, `get_values`, `run_query` (≤50 satır, hücre ≤200 karakter, metrik yer tutucuları sunucuda açılır).
- **Canlı görünüm:** oturumda 5. adımda "Claude'dan gelen sorular" (SSE); örneklerde salt okunur `/watch/{id}` sayfası.
- **Oran sınırları:** MCP oturumu (`Mcp-Session-Id`) ve bağlam başına; genel üst sınırlar (toplam run_query/dk, toplam açık bağlam); IP başına sınır yalnızca çok yüksek bir güvenlik ağı (claude.ai bağlayıcıları aynı birkaç IP'den gelir).
- **Origin:** başlık yoksa kabul (sunucudan sunucuya istekler); varsa ve izin listesinde değilse 403.
- **Paket:** `ModelContextProtocol.AspNetCore` 2.4.1 (Apache-2.0), yalnızca Api'de.
- **Kapsam dışı:** MCP ile ontolojisiz karşılaştırma, yazma araçları, OAuth, MCP resources/prompts.
- **Kabul:** canlı adreste claude.ai'den kod girmeden bir Chinook sorusu doğru cevaplanır ve izleme sayfasında görünür (araç sırası raporlanır); bağlantı koduyla sorulan soru 5. adımda anında görünür, iptal edilen kod reddedilir; çıktılarda ve loglarda kod/oturum kimliği yok; aynı IP'den iki MCP oturumu birbirinin kotasını tüketmez; Origin kuralı testli; temiz kopyada build ve testler yeşil.

### M10.1 — Tanıtım sayfası ve "Kendi AI asistanınla sor" kutusu (tamamlandı)
- **Adresler:** `/` tanıtım sayfası (eski `/#session=…` bağlantıları uygulamayı açar), `/app` uygulama, `/example` salt okunur Chinook örneği (`GET /api/example/{sampleId}`: rehber ontolojisi ve hazır izli en fazla 4 soru; model ya da sorgu çalışmaz), `/watch/{id}` izleme sayfası.
- **Tanıtım sayfası:** ne yaptığı, üç adım, MCP akışı (adresi ekle → 3. adımdan sonra kod üret → hazır mesajı yapıştır), resmî dokümanlardan doğrulanmış kısa asistan listesi (Claude, ChatGPT, Gemini, Mistral Le Chat, Copilot Studio, VS Code/Cursor/Claude Code); ayrıntı ve kaynaklar README ve `docs/mcp(.tr).md`'de. Doğrulanamayanlar listede yok.
- **Kutu:** 3. adım tamamlanınca adımlar panelinin üstünde (telefonda da): adres ve kopyala, claude.ai'de tek satırlık ekleme yolu, README bağlantısı, tek tıkla kod ve arayüz dilinde asistandan bağımsız hazır mesaj ("Tables to Meaning'e şu bağlantı koduyla bağlan: <kod>. Sonra bu veritabanı hakkında şu soruyu yanıtla: …"), *Mesajı kopyala*, oturumla (24 saat) biten kod ve *İptal et*. `open_session` artık 1–4 yerine 1–3. adımları ister.
- **Ontoloji IRI'leri:** `https://ontology.omerturkyilmaz.com/` ve sözlük `https://ontology.omerturkyilmaz.com/vocab#`; canlı adres https://ontology.omerturkyilmaz.com (Railway özel alan adı; Railway adresi de çalışır).

### M10.2 — UX/UI iyileştirmesi (UX1–UX6, tamamlandı)
Denetim ve tasarım önerisi onaylandıktan sonra altı aşamada; mimari, Cytoscape/ELK, REST/SSE sözleşmeleri ve i18n aynı, yeni paket yok.
- **UX1:** açık kalan Why? kartının cevabı ve Boz ve gör sonucunu gizlemesi, "{number}" yer tutucusu, öneriden doldurulan cevabın kullanıcı kararı gibi görünmesi ve koyu temada birincil düğme kontrastı düzeltildi; tasarım değişkenleri (tek `light-dark()` seti, yazı ölçeği, yarıçaplar) ve Sistem/Açık/Koyu seçici.
- **UX2:** 52 px başlık ve adım şeridi; bitişik üç sütun; sol panelde sabit adım başlığı ve "Adımı tamamla" alt bilgisi; Araçlar (bilgi grafı, dışa aktar, AI) sağ panelde açılır; asistan tek satırlık şerit.
- **UX3:** karar denetçisi sabit sırada (kaynak, karar, kaynağına göre öneri kartları, ontolojide neye dönüştüğü, etkisi); AI güveni "modelin kendi bildirdiği" olarak; Why? öncül → kural → sonuç zinciri ve veri grafında vurgu.
- **UX4:** graf araç çubuğu (kavram arama, yakınlaştırma, sığdırma, düzeni sıfırlama), göstergede ilişki filtreleri, seçimde hale, klavyeyle gezilen Taslak görünümü.
- **UX5:** cevap bir zaman çizelgesi (kavramlar, yol, SQL ve koruma, sonuç), karşılaştırmada "ontolojinin kattıkları" (yalnızca izden), yan yana görünüm; tek soru çubuğu; Boz ve gör'de değişikliği tutmak onay ister.
- **UX6:** tanıtım sayfası ürün görüntüsü, iki başlangıç yolu (örnek / kendi SQLite), altı adım şeridi ve ikincil MCP bölümüyle; `/app?sample=<id>` örneği doğrudan açar; telefonda başlık menüsü ve SVG sekme simgeleri.
- **Not:** "Reports-to is not a chain" senaryosunda sonuç değişmez; hazır "sonra" izi gerçek bir modelle üretildi ve model zincir kapalıyken de özyinelemeli sorgu yazdı. Hazır veriyi yenilemek ücretli model çalıştırması ister (kullanıcı çalıştırır).

### M10.3 — Görsel tasarım yenilemesi (tasarım sistemi)
Davranış, API, MCP ve ontoloji mantığı aynı; yeni paket ve font dosyası yok (sistem sans + mono yığını).
- **Renk:** nötr gri skala (kırık beyaz zemin, beyaz yüzey, kömür metin), tek vurgu derin indigo, veri ve değer listeleri için sınırlı teal; durum renkleri düşük doygunlukta ve yalnızca anlam taşıdığında. Koyu tema ayrı ayarlanmış değerlerle. Gradient, blur ve renkli gölge yok.
- **Token'lar:** `App.css` başındaki tek set: renkler, yazı ölçeği (`--fs-*`, `--fs-display`), 4 px boşluk ölçeği, kontrol yükseklikleri (28/32/40), yarıçaplar (3/4/6/8), süre ve eğri.
- **Bileşenler:** buton (birincil, ikincil, ghost, danger; hover/active/disabled/busy), segmented kontrol (görünüm, mod, dil, tema), chip, rozet, kaynak etiketi, karar çipi, alanlar, boş ve hata durumu tek bölümde.
- **Çalışma alanı:** 48 px başlık ve logo işareti; adım şeridinde renkli dolgu yerine nötr onay ve indigo alt çizgi; sağ panelde iç içe kartlar düz bölümlere (öneriler, kolonlar, hazır sorular) döndü; sonuç tablosu ve SQL bloğu mono ve hizalı.
- **Graf:** beyaz kavram kartı + indigo ince çizgi, teal değer listesi etiketi, mono ilişki etiketleri, daha küçük yazı; davranış aynı.
- **Örnek içerikleri Türkçe:** rehber notları, adım girişleri, hazır sorular, Boz ve gör senaryoları ve örnek açıklamaları Türkçe arayüzde Türkçe (`web/src/i18n/samples.tr.json`, İngilizce metne göre anahtarlı; örnek dosyaları tek kaynak, bir test her metnin karşılığını denetler). API değişmedi. Modelin kendi metinleri (AI gerekçeleri, modele giden soru) İngilizce kalır ve öyle olduğu belirtilir.
- **Tanıtım sayfası:** "Bir veritabanından ontolojiye." başlığı, numaralı editoryal bölümler (başlangıç, süreç, AI ile), eşit ağırlıkta iki başlangıç yolu, MCP deneyimin bir parçası olarak; ürün ve README görüntüleri yeniden üretildi.

- **Tek başlangıç noktası:** `/app`'in kendi başlangıç ekranı (örnek seçici, yükleme kartı, "Nasıl çalışır") kaldırıldı; `/app` yalnızca bir oturumla açılır (adresteki oturum, `?sample=` ya da başlangıç sayfasında seçilen dosya), yoksa başlangıç sayfasına döner. Dosya yükleme ve örnek lisansları başlangıç sayfasında; süresi dolan oturum `/?expired=1` ile orada bildirilir; "Örneği değiştir" başlangıç sayfasına götürür.
- **Hazır cevapta soru:** Türkçe arayüzde soru Türkçe gösterilir; hazır cevabın üretildiği İngilizce metin (kavram işaretleriyle) açılır bir ayrıntıda kalır.

### M10.4 — İçerik düzeltmeleri ve yalnızca MCP ile kendi soru
- **Uygulama içinde API anahtarı yok:** soru çubuğu, anahtar alanı, Boz ve gör'deki anahtar isteği ve AI önerisi üretiminde kendi anahtarla çalıştırma kaldırıldı. Kendi soru yalnızca kullanıcının AI asistanıyla (MCP); 5. adımda "Asistanını bağla" asistan panelini açar. AI önerisi üretimi yalnızca sunucuda bir sağlayıcı ayarlıysa çalışır. API, betikler için `X-Llm-Api-Key` başlığını kabul etmeye devam eder (dokümanda belirtildi).
- **Ölçülen fark:** hazır sorular listesi, son ölçümde yalnızca ontolojili cevabın doğru olduğu soruları işaretler (`web/src/guided/ontologyDifference.ts`; bir test listeyi `docs/query-evaluation.md` ile aynı tutar). Fark çıkmayan örneklerde Aero'ya yönlendiren bir not var; landing Aero'yu farkın görüldüğü örnek olarak anar.
- **Boz ve gör:** sonuç değişmediğinde nedenini açıklayan metin (modelin tanımı kendi sorgusuyla telafi etmesi dahil). `questions.json` ön-kayıt SHA'sı yüzünden değiştirilmedi.
- **Ontoloji mantığı:** değer listesine giden ilişkilerin SHACL şekli değerin o listede olduğunu (`skos:inScheme`) da denetler; snapshot farkı incelenip kabul edildi, kalite raporu değişmedi.
- **IRI'ler:** yalnızca uygulama sayfaları (`/`, `/app`, `/example`, `/watch/*`) SPA'yı döndürür; ontoloji IRI'leri ve bilinmeyen yollar 404, `/vocab` `docs/vocabulary.md`'ye yönlenir (`Ontology:VocabularyUrl`). `ttm:` sözlüğü belgelendi.
- **Metinler:** İngilizcede tek terim "value list"; geçişli ve fonksiyonel tanımları uygulamanın tasarımıyla uyumlu (ayrı zincir özelliği, OWL'da fonksiyonelin denetim olmaması); grain tanımı; terim örnekleri örneklerin adlarıyla; doluluk oranı notunda iki ondalık; Türkçede "uçuş ayağı"; kural kodları tablosu dokümanda ve arayüzden bağlantılı; README'ler güncel.

### M10.5 — Örnek sayfası, telefon menüsü ve asistan bağlantısı
- Örnek ve izleme sayfası çalışma alanının çerçevesine geçti (tam genişlik başlık, bitişik sütunlar); telefonda başlık iki satır, graf 380 px; logo ve ad anasayfaya döner.
- Telefondaki başlık menüsü dışarı dokununca ve Escape ile kapanır (`useDismiss`).
- Asistan bağlantısı asistan başına sekmeli (`AssistantConnect`): Claude, ChatGPT, kod editörleri (tek tık kurulum, mcp.json, Claude Code komutu), diğerleri (Gemini, Mistral, Copilot Studio); her biri adımlar, kopyalanacak adres ve resmî rehber bağlantısıyla. Anasayfada ve uygulama içi panelde aynı bileşen; anasayfada örnekle denemek için hazır bir istem var.

### M10.6 — Ontolojiyi MCP ile kurmak
- Kurmaya izin veren bağlantı kodu (*Asistan karar da verebilsin*, 3. adımdan önce varsayılan): asistan `get_build_status`, `get_step`, `submit_decision`, `check_metric`, `complete_step` ile 1–4. adımlardan geçer. Kararlar kullanıcı cevaplarıyla aynı doğrulamadan geçer, `ttm:AgentDecided` kökeniyle kaydedilir ve puanlanmaz; asistan kural önerisini görür, rehber notlarını görmez.
- Uygulama her kararı canlı gösterir (ajan akışında `decision` olayı); karar kartı "Asistanın kararı" der. Asistan paneli 1. adımdan itibaren açılır.
- Yeni kod eskisinin açtığı bağlamları hemen kapatır. Kurma çağrılarının bağlam başına kendi hız penceresi var (150/dk).
- Araç şeması snapshot'ı incelenip kabul edildi; uçtan uca entegrasyon testi Chinook'u MCP ile baştan sona kurar.
- Analiz düzeltmeleri ayrı commit'te: favicon, paylaşım önizlemesi, HTML 404, kısaltılmış hazır soru listesi, Türkçe kataloğun gecikmeli yüklenmesi, ölü stiller.

### M10.7 — Ana sayfa yeniden tasarımı
- Başlığın hemen altında üç örnek (Chinook, Northwind, Aero) büyük kartlar halinde: solda konuyu anlatan fotoğraf (plak duvarı, konteyner limanı, uçak; Unsplash lisansı, fotoğrafçılar lisans satırında), sağda açıklama, özet etiketleri ve "Örneği aç". Kart `/app?sample={id}` açar (`web/public/landing/samples/{id}.webp`, 4:3).
- Hero'daki üç buton kaldırıldı; tamamlanmış örnek bağlantısı örneklerin yanında.
- Numaralı mono etiketler ve ince çizgiler yerine tam genişlik bantlar: örnekler (beyaz), kendi veritabanın (açık ton), altı adım (dolu numaralı kartlar), AI ile (her iki temada koyu lacivert bant). Sayfanın kendi daha yüksek kontrastlı paleti var; ikincil metinler koyulaştırıldı, başlıklar büyütüldü.
- Altı adım örnek kartlarıyla aynı tarzda: üstte adıma özel renkli alan (simge ve büyük numara), altta başlık ve açıklama. Çalışma alanı ekran görüntüsü ve üst bardaki "Başla" butonu kaldırıldı.
- Başlık "Tablolarına anlam kazandır." / "Give your tables meaning."; paylaşım görseli (`og.png`) aynı tarzda yeniden üretildi. 6. adımın Türkçe adı "Boz ve gör" yerine "Bir kararı değiştir" (kısa hali "Kararı değiştir"); belgeler de güncellendi.

### M10.8 — Denetim düzeltmeleri
- 6. adımda değişikliği tutarken bir istek başarısız olursa hata artık yakalanıyor: kartta gösteriliyor, onay penceresi açık kalıyor ve düğmeler işlem süresince kilitli. Başarılı kayıttan sonra "Değişiklik kaydedildi" bildirimi çıkıyor (`useQueries.keepBreak`, testli). Asistanın kararlarıyla tetiklenen arka plan yenilemesinin hatası da yakalanıyor.
- Asistan paneli: 3. adımdan önce giriş cümlesi artık "Ontolojin hazır" demiyor, asistanın ontolojiyi kurabileceğini söylüyor; asistanın sorgu sonuçlarını (sorgu başına en fazla 50 satır) gördüğü ve yüklenen veritabanında bu verilerin asistan hesabına gittiği yazıyor (docs/mcp bunu zaten iddia ediyordu). Dar panelde son sekmenin kesilmesi giderildi.
- MCP belgeleri kurma araçlarıyla uyumlu hâle getirildi: araçların hepsinin salt okunur olduğu, kodun yalnızca okuma izni verdiği ve ChatGPT Pro'da her şeyin çalıştığı ifadeleri düzeltildi (README, docs/mcp, docs/architecture, arayüz metni).
- Logo iki temada da aynı (lacivert zemin, beyaz noktalar; favicon gibi); başlangıç sayfasının başlığında 24px ve kalın adla. Örnek sayfasındaki "Uygulamayı aç" yerine ne yaptığını söyleyen birincil düğme: "Bu örneği kendin dene" (izleme sayfasında "Uygulamayı kendin dene").
- Başlangıç sayfasındaki asistan bölümü yeniden yazıldı: MCP'nin ne olduğu, bir sorunun 4 adımda nasıl cevaplandığı (sen sorarsın → ontolojini okur → tek bir SELECT yazar → nasıl bulduğunu görürsün), neler yapabildiği (soru cevaplar, ontolojiyi seninle kurar) ve numaralı başlangıç adımları. Eski "önce 3. adımı bitir" adımı kalktı.
- Railway'in ürettiği adres ana alan adına yönleniyor: `HostRedirect` ayarındaki ana makinelere gelen sayfa ziyaretleri (GET, HEAD) yol ve sorguyla birlikte kalıcı (301) yönlendirilir. `/mcp` ve sağlık uç noktaları yönlendirilmez (eski adresle kurulmuş asistanlar ve platformun sağlık kontrolleri bozulmasın). Varsayılan kapalı; testli.
- Türkçe metinler: kişisel veri uyarısı "…yüklemekten kaçının" oldu, "altın cevap" yerine "referans cevap", "yanıt" yerine "cevap", "Taslak" yerine "Liste" görünümü, çoğul sorularda "hangileri/kimler", "çoka çok" yerine "çoktan çoğa", yer tutucuya bitişik yanlış ek ("%{share}'si") ve düz tırnaklar düzeltildi. Kullanılmayan 15 çeviri anahtarı silindi.

### Hesaplar ve MCP OAuth (taslak, main'de değil)
E-posta bağlantısıyla hesap, hesapta 3 ontoloji × 20 MB, Resend bildirimi (A) ve MCP için OAuth (B) çalışması `wip/accounts` dalında yedekli; main'e alınmadı. Kararlar: volume (root olarak başla, setpriv ile yetki düşür), DNS proxy kapalı, günlük 90 e-posta, OpenIddict 7.10.1 + EF Core Sqlite 10.0.15 (B için onaylı), redirect URI'de yalnızca birebir eşleşme, yönetici sayfası yok.

### M11 — NVIDIA Auto Ontology karşılaştırması
Aynı örneklerde Auto Ontology'nin anlam katmanını bizim OWL ontolojimizle yan yana göstermek ve sorgu sonuçlarını karşılaştırmak. Araştırma ve plan (API anahtarları, maliyet) M10'dan sonra.
- **Durum (17 Aralık 2026):** dosya biçimi düzeyindeki karşılaştırma M12'de yapıldı. Kalan: Auto Ontology'nin aynı veritabanından kendi ürettiği modeli almak ve cevapları ölçmek. Bu, NVIDIA API anahtarı ve servislerini (Docker) ister; kullanıcı çalıştırır. Deneme koşulları üretilen içeriğin yayımlanmasını kısıtlıyor olabilir: yayımlamadan önce okunmalı.

### M12 — V2: ilk izlenim ve katmanlar (tamamlandı)
Amaç: ziyaretçi ontolojinin neden gerekli olduğunu ilk ekranda görsün; tanımlarını başka araçlara taşıyabilsin.
- **Ana sayfa açılışı (`AnswerDuel`):** tek soru, tek model, iki cevap (Aero a1: %71,6 ve %80,2). Ziyaretçi önce birini seçer, sonra sayıların nereden geldiğini görür ve "geç sayılma" sınırını sürükleyerek cevabın tanımla değiştiğini izler. Sayılar pakette (`web/src/landing/onTime.json`), bir test veritabanıyla eşler. Ölçümün sınırı aynı kutuda: 31 sorunun 3'ünde fark. Sentetik veride gerçek havayolu adı verilerek sıralama yapılmaz.
- **Katmanlar (`/layers`, `GET /api/layers/{sampleId}`):** örnek, ham SQL şeması, OWL, Apache Ossie, NVIDIA Auto Ontology (Ossie dosyasını içe aktardıktan sonra kalan) ve Wren AI MDL olarak yan yana. Her öğe için korunuyor / kısmen / kayıp; gerekçe kodla gelir, dosyadaki yeri işaretlenir, seçim adreste durur.
- **Dışa aktarma:** 3. adımdan sonra `artifact=ossie` (YAML, 0.3.0.dev0) ve `artifact=wren` (MDL JSON). `Domain/Interchange` kurar, `Infrastructure.Semantics` yazar; yeni paket yok (YAML yazıcısı bizim).
- **Doğrulama:** Ossie dosyaları resmî JSON şemasından, Wren dosyaları kendi şemasından geçer; 9 onaylı metrik Wren CLI ile DuckDB'de aynı değeri verir. Ayrıntı ve denenmeyenler: [docs/layers.md](docs/layers.md).
- **Yükleme:** ana sayfa artık çalışma alanının kodunu indirmez (ilk paket 143 → 119 KB gzip).
- **Uygulanan varsayılanlar:** Ossie sürümü 0.3 taslağı (NVIDIA'nın okuduğu tek sürüm; yayımlanınca `OssieModel.Version` güncellenir). Wren bu sürümü sessizce eksik okuduğu için ona ayrı MDL dosyası.
- **2.0.0 öncesi düzeltme (17 Aralık 2026):** sayfa içe aktarıcının kaynağıyla yeniden karşılaştırıldı. NVIDIA'nın birleştirmelerinin adı ve açıklaması yok; ilişkiler orada "kısmen" (`unnamedJoin`). Bağlantı tablosunun cümlesi Ossie'de `description` alanına taşındı, çünkü NVIDIA `ai_context` okumuyor. Tablo adı kavram adını tekil/çoğul ve boşluk farkıyla yazıyorsa (`Customers`, `InvoiceLine`) şema "okunur ad" sayılır. Tutulan birleştirme kaynaktaki gibi en çok kolonlu, eşitlikte ilk olan.

---

## 7. API (M6 sonunda gerçekleşen)

Tüm yollar `/api` altında. Oran sınırları: oturum oluşturma 5/dk, sorgu ve Break it 20/dk (istemci adresi başına).

| Method | Path | Açıklama |
|--------|------|----------|
| GET | `/api/samples` | Örnek veritabanları |
| POST | `/api/sessions` | `{ sampleId }` → session (202) |
| POST | `/api/sessions/upload` | multipart `file` (SQLite) → session + tahmini üçlü sayısı, `willTruncate` (202); limit aşımı 400/413 |
| GET | `/api/sessions/{id}` | Session özeti: pipeline durumu, adımlar |
| GET | `/api/sessions/{id}/events` | SSE pipeline olayları |
| GET | `/api/sessions/{id}/schema` | Şema + profil |
| GET | `/api/sessions/{id}/ontology` | OntologyModel (graph için JSON) |
| GET | `/api/sessions/{id}/steps/{step}` | Adım öğeleri |
| POST | `/api/sessions/{id}/steps/{step}/decisions` | Karar gönder |
| POST | `/api/sessions/{id}/steps/{step}/suggestions/{targetId}` | Öneriyi göster |
| POST | `/api/sessions/{id}/steps/{step}/complete` | Adımı tamamla |
| GET | `/api/sessions/{id}/llm`, `/llm/preview` · POST `/llm/suggestions` | AI durumu, gönderilecekler önizlemesi, AI önerileri |
| POST | `/api/sessions/{id}/auto` | Auto mode |
| POST | `/api/sessions/{id}/metrics/check`, `/metrics` | Metrik doğrula / ekle |
| GET | `/api/sessions/{id}/knowledge-graph` | Bilgi grafı durumu ve aşamaları |
| GET | `/api/sessions/{id}/inferences/{tripleId}/why` | Çıkarım açıklaması |
| GET | `/api/sessions/{id}/instances/{classId}` | Örnek düğümler |
| GET | `/api/sessions/{id}/artifacts/{name}` | Turtle, R2RML, SHACL raporu |
| GET | `/api/sessions/{id}/quality` | SHACL raporu |
| GET | `/api/sessions/{id}/questions` | Hazır sorular, senaryolar |
| POST | `/api/sessions/{id}/query` | `{ questionId \| question, ablation }` → iz |
| POST | `/api/sessions/{id}/break` | Break it |
| POST | `/api/sessions/{id}/steps/{step}/marks/{targetId}/dismiss` | İşaretli kararı olduğu gibi tut |
| GET | `/api/sessions/{id}/export?artifact=ontology\|mapping\|shapes\|ossie\|wren&format=turtle\|rdfXml\|jsonLd&baseIri=&provenance=` | Export |
| GET | `/api/layers/{sampleId}` | Örnek, bütün katmanlarda (oturumsuz) |

---

## 8. Güvenlik kontrol listesi

- [x] Yüklenen dosya read-only + immutable açılır, integrity check yapılır; sanal tablolar reddedilir. (`SqliteDatabaseIngestorTests`, `UploadEndpointTests`)
- [x] Boyut (20 MB), tablo (100), satır (2.000.000), üçlü (200.000) limitleri; üçlü tahmini limiti aşarsa yükleme anında uyarı. (`SqliteDatabaseIngestorTests`, `UploadEndpointTests`, `KnowledgeGraphServiceTests`)
- [x] SQL yalnızca authorizer + timeout + row limit ile çalışır; tek ifade; özyineleme bellek sınırı. (`SqlGuardTests`)
- [x] Session'lar arası paylaşılan veri yok (yalnızca örneklerin bilgi grafı cache'i, dosya kopyasıyla); 24 saat TTL. (`FileSessionStoreTests`, `FileKnowledgeGraphCacheTests`, `KnowledgeGraphServiceTests`: yüklemeler cache'lenmez)
- [x] BYO key loglanmaz, diske yazılmaz. (`SecurityTests.Logs_never_contain_a_key_the_user_brings`)
- [x] Prompt'ta veri blokları etiketli; LLM çıktısı yalnızca şema doğrulamasından geçerse kabul. (M3/M5 testleri)
- [x] Rate limiting ve kota; istemci adresi yalnızca güvenilen proxy'den (Railway: `X-Real-IP`, deploy sonrası sahtecilik kontrolü). (`SecurityTests`, [docs/operations.md](docs/operations.md#hosting-on-railway))
- [x] Güvenlik başlıkları: CSP (`unsafe-inline` yok; Cytoscape'in tek stil etiketi hash'le), frame-ancestors none, nosniff, no-referrer. (`SecurityTests`)
- [x] Container non-root; Compose'da read-only kök, cap_drop ALL, no-new-privileges (Railway'de bu `docker run` seçenekleri yok; yalnızca non-root geçerli). ([docs/operations.md](docs/operations.md))

---

## 9. Tanım: bitti (her milestone için)

- Kabul kriterleri sağlandı.
- Testler yeşil, analyzer uyarısı yok.
- Yeni public API'ler XML doc ile belgelendi.
- Milestone özeti: ne yapıldı, ne ertelendi, hangi açık karara hangi varsayılan uygulandı.

---

## 10. Açık kararlar (varsayılanlarla)

| Karar | Varsayılan |
|-------|------------|
| Hedef kitle / UI dili | İngilizce ve Türkçe arayüz (tarayıcı diline göre, başlıktan değiştirilebilir); örnek içerikleri de Türkçe. |
| Varsayılan LLM sağlayıcısı | Sunucuda varsayılan `Llm:Provider=None` (model çağrılmaz); Claude, Ollama ve OpenAI uyumlu uç noktalar ayarla açılır ([docs/llm-providers.md](docs/llm-providers.md)). Örneklerin önceden hesaplanmış çıktısı Claude ile üretildi. |
| Enum tablolar | OWL alt sınıf yerine SKOS concept scheme |
| Materyalizasyon limiti | 200.000 üçlü |
| Base IRI / domain | İlk varsayılan `https://example.org/tables-to-meaning/` idi; proje alan adı alındı: `https://ontology.omerturkyilmaz.com/` (`Ontology__BaseIri` ile değişir). Sözlük: `ttm:` = `https://ontology.omerturkyilmaz.com/vocab#`, kurulumdan bağımsız sabit ([docs/operations.md](docs/operations.md)). |
| Proje adı | M6 taraması (7 Aralık 2026): Microsoft'un aynı adlı açık kaynak projesi var (microsoft.github.io/Ontology-Playground, MIT). Alan farklı: o, Fabric IQ için statik bir öğrenme aracı (katalog, şablonlar, görsel editör; NL sorgu ontoloji varlıklarına eşlenir, SQL'den ontoloji çıkarmaz). README'de fark yazıldı, araç tamamlayıcı kaynak olarak anıldı. Aynı ad karışıklık yaratacağı için ad değişecek; adayların taraması sonrası kullanıcı seçecek, Railway ad seçilince. **Seçilen ad (7 Aralık 2026): Tables to Meaning**, alt başlık "Build an ontology from your own database and see how an AI agent uses it.", slug `tables-to-meaning`. Aday taraması: DataToOntology ve Tables to Meaning çakışmasız; Groundwork, Schema Lens, OntoForge, Ontoloom, SchemaSense, Tablewise çakışmalı. |
