# Nasıl çalışır: teknik

Türkçe · [English](how-it-works.md)

Bu sayfa uygulamanın her adımının arkasında ne olduğunu anlatır: sunucu neyi hesaplar, hangi kısımlar kural, hangi
kısımlar bir AI modeli ve her adım ne üretir. Biraz SQL bilen ama daha önce ontoloji kurmamış okurlar için yazıldı.
Kodun nasıl düzenlendiği için [architecture.md](architecture.md) (İngilizce) sayfasına bak.

## Bütün işlem hattı

```mermaid
flowchart TD
    DB[("SQLite veritabanı<br/>(örnek ya da yükleme)")] --> READ["Şemayı oku,<br/>değerlerin profilini çıkar"]
    READ --> FK["Tanımlanmamış<br/>yabancı anahtarları bul"]
    FK --> S1["1 · Tabloları sınıflandır<br/>kavram / bağlantı tablosu / değer listesi"]
    S1 --> S2["2 · Kavramları adlandır<br/>etiketler ve eş anlamlılar"]
    S2 --> S3["3 · İlişkileri tanımla<br/>yön, fonksiyonel, zincir, ters"]
    S3 --> ONT[["Ontoloji (OWL)"]]
    S3 --> KG["Bilgi grafı<br/>R2RML → üçlüler → kurallar → SHACL"]
    S3 --> S4["4 · Metrikleri onayla<br/>ayrıntı düzeyi + SQL ifadesi"]
    S4 --> ONT
    ONT --> Q["5 · Soru sor<br/>kelimeler → kavramlar → yol → SQL"]
    Q --> GUARD["SQL koruması<br/>salt okunur, 2 sn, 500 satır"]
    GUARD --> ANS["İzi ile birlikte cevap"]
    DB -. "yalnızca CREATE TABLE" .-> SO["Ontolojisiz cevap<br/>(karşılaştırma için)"]
    KG --> WHY["Veri görünümü ve “Neden?”"]
    ONT --> BRK["6 · Boz ve gör<br/>bir kararı değiştir, yeniden çalıştır"]
```

Tek cümleyle: tablolar bir **ontolojiye** (verinin ne anlama geldiği), ontoloji ve satırlar bir **bilgi grafına**
(birbirine bağlı olgular olarak veri) dönüşür; bir AI ajanı da ontolojiyi kullanarak gerçek veride çalışan **SQL**
yazar.

## Bu sayfadaki terimler

| Terim | Burada anlamı |
|---|---|
| Ontoloji | Verinin ne anlama geldiğinin tarifi: iş kavramları, adları, birbirleriyle ilişkileri ve sayıların nasıl hesaplandığı. OWL ile yazılır. |
| OWL, RDF, Turtle | OWL, ontolojiler için W3C dilidir. RDF olarak saklanır: üç parçalı olgular (özne, özellik, nesne), yani üçlüler. Turtle, RDF için okunur bir metin biçimidir. |
| R2RML | Bir SQL tablosunun satırlarının RDF üçlülerine nasıl dönüşeceğini söyleyen W3C dili. |
| SHACL | Verinin uyması gereken kurallar için W3C dili ("her uçuşun tam bir uçağı vardır"). |
| Bilgi grafı | Veritabanının satırları üçlüler olarak, artı kuralların onlardan çıkardığı üçlüler. |
| Ayrıntı düzeyi (grain) | Bir metrik için: her satırı bir kez sayılan tablo. |

<a id="step-1"></a>

## 1. adım: Tabloları sınıflandır

**Adımdan önce.** Bir veritabanı açıldığında sunucu her tablonun kolonlarını, tiplerini ve anahtarlarını okur ve her
kolonun değerlerinin profilini çıkarır: boş değer oranı, farklı değer sayısı, en sık değerler ve tarih, e-posta adresi
ya da üç harfli kod gibi desenler. Sonra **hiç tanımlanmamış yabancı anahtarları** arar: adı başka bir tablonun
anahtarıyla eşleşen (`CRW_MBR.ARL_CD` → `ARL.ARL_CD`) ve değerleri o anahtarda bulunan bir kolon. Her tahmin kanıtını
taşır (sayılarla birlikte bir gerekçe kodu); uygulama bunu gösterir.

**Adım.** Kurallar her tablo için bir rol önerir:

| Tabloda şu var | Önerilen rol | Ontolojide |
|---|---|---|
| Tam olarak iki yabancı anahtardan oluşan birincil anahtar, başka kolon yok | Bağlantı tablosu | İki kavram arasında bir ilişki (çoktan çoğa) |
| Tek bir metin kolonu, dışarı giden yabancı anahtar yok, başka tablolar ona başvuruyor | Değer listesi | Bir SKOS kavram şeması; her satır bir `skos:Concept` |
| Bunların dışında her şey | Kavram | Bir OWL sınıfı (`owl:Class`) |

Önce sen karar verirsin, sonra öneriyi ve gerekçesini görürsün. Bir örneği keşfederken rehber beklenen cevabı açıklar.

**Çıktı:** ontolojinin ilk hâli ("Perde arkası"ndan ya da Dışa aktar'dan Turtle olarak indirebilirsin).

<a id="step-2"></a>

## 2. adım: Kavramları adlandır

Her kavram bir OWL sınıfıdır. Cevabın onun etiketleri olur:

- ad → `rdfs:label` (örneğin *Flight Leg*),
- açıklama → `rdfs:comment`,
- diğer adlar → `skos:altLabel` (örneğin *sector*, *leg*).

Kural önerisi tablo adını kelimelere ayırır ve son kelimeyi tekile çevirir (`InvoiceLine` → *Invoice Line*).
`FLT_LEG` gibi şifreli adlar için sen ya da rehber gerekir. Adlar sonra önem kazanır: 5. adımda AI ajanı sorudaki
kelimeleri tam olarak bu etiketlere bağlar; eksik bir eş anlamlı, ajanın bağlayamadığı bir kelime demektir.

**Çıktı:** adları olan ontoloji.

<a id="step-3"></a>

## 3. adım: İlişkileri tanımla

Her yabancı anahtar ya da bağlantı tablosu, tanım kümesi (domain: nereden başladığı) ve değer kümesi (range: nereyi
gösterdiği) olan bir **OWL nesne özelliğine** dönüşür. İşaretlediklerin ontolojiye şunları ekler:

| İşaretlediğin | Ontolojide | Etkisi |
|---|---|---|
| `reportsTo` gibi bir ad ve bir yön | `rdfs:domain` ve `rdfs:range` ile `owl:ObjectProperty` | Ajan onu bir birleştirmede izleyebilir |
| Fonksiyonel (satır başına tek değer) | `owl:FunctionalProperty` | Bir SHACL denetimi: en fazla bir değer |
| Ters yön için bir ad | `owl:inverseOf` | Çıkarım motoru ters bağlantıları ekler |
| Zincir (geçişli) | Geçişli bir özellik | Çıkarım motoru dolaylı bağlantıları ekler (a, b'ye bağlı; b, c'ye → a, c'ye) |
| Her değer için bir sınıf (yalnızca kısa listeler) | `owl:hasValue` sınıfları | Örneğin *Aircraft (In maintenance)* |

**Adım tamamlanınca bilgi grafı** arka planda kurulur:

1. **R2RML eşlemesi.** Her kavram tablosu bir üçlü eşlemesi alır: her satır bir birey (`…/data/CrewMember/10003`),
   her kolon bir değer, her yabancı anahtar bir bağlantı olur.
2. **Üretim (materialization).** Eşleme veritabanında çalışır ve üçlüleri üretir (Aero: yaklaşık 32.000).
3. **Çıkarım.** Bir kural motoru OWL 2 RL'nin bir alt kümesini (alt özellikler, alt sınıflar, domain, range, ters,
   geçişli, simetrik, `hasValue`) yeni bir şey çıkmayana kadar çalıştırır. Her kuralın okunur bir SPARQL tanımı da vardır
   ve bir test ikisinin aynı sonucu verdiğini denetler. Çıkarılan her üçlü kuralını ve öncüllerini hatırlar.
4. **SHACL doğrulaması.** Şekiller şemadan (`NOT NULL`, tipler, yabancı anahtarlar, fonksiyonel) ve veriden (satırların
   %95'inde dolu bir kolon, değerlerin %95'inin uyduğu bir desen) gelir. Kalite raporu ihlalleri listeler.

Grafın **Veri** görünümü bu bireyleri gösterir; kesik çizgi, çıkarılmış bir bağlantıdır. "Neden?" kuralı ve öncülleri
gösterir: hangi tablo, satır ve kolon, ve 3. adımdaki hangi kararın.

**Çıktı:** ilişkileri olan ontoloji, R2RML eşlemesi ve SHACL şekilleri.

<a id="step-4"></a>

## 4. adım: Metrikleri onayla

Metrik, bir ayrıntı düzeyi olan toplu (aggregate) bir SQL ifadesidir; örneğin havayolu örneğindeki zamanında kalkış
oranı: `FLT_LEG` ayrıntı düzeyinde `100.0 * SUM(CASE WHEN FLT_LEG.DLY_MIN < 15 THEN 1 ELSE 0 END) / COUNT(*)`.

- Birleştirmeleri hiç yazmazsın. Sunucu ayrıntı düzeyi tablosundan, ifadenin kullandığı her tabloya çoka-bir ilişkileri
  izleyerek gider; aynı tabloya eşit uzunlukta iki yol ifadeyi belirsiz kılar ve ifade reddedilir.
- Oluşan sorgu SQL korumasından geçer ve tam olarak tek bir sayı döndürmelidir. **Kontrol et**, hiçbir şey
  kaydedilmeden önce bunu gösterir.
- Onaylanan metrik ontolojide ifadesi, ayrıntı düzeyi ve biçimiyle birlikte bir `ttm:Metric` olarak saklanır.

5. adımda ajan metrik için bir yer tutucu yazar (`{{metric:on-time-performance}}`), sunucu da yerine tam olarak onaylı
ifadeyi koyar. Böylece ajan "zamanında"nın ne demek olduğunu hiç tahmin etmez; havayolu örneğinde ontolojinin yalnızca
şemaya üstün geldiği yer burasıdır (bkz. [query-evaluation.md](query-evaluation.md), İngilizce).

**Çıktı:** metrikleri olan ontoloji.

<a id="step-5"></a>

## 5. adım: Soru sor

```mermaid
flowchart LR
    Q["Soru"] --> L["1 · Kelimeleri<br/>ontoloji öğelerine bağla<br/>(model, JSON)"]
    L --> C{"2 · Hepsinin<br/>karşılığı var mı?"}
    C -- hayır --> N["SQL yok:<br/>eksik kavramı söyler"]
    C -- evet --> P["3 · Ontoloji grafında<br/>en kısa yollar<br/>(model yok)"]
    P --> S["4 · Tek bir SELECT<br/>(model, JSON)"]
    S --> G["5 · SQL koruması<br/>+ en fazla 2 düzeltme"]
    G --> R["Sonuç ve iz"]
```

1. **Bağlama (model).** Model ontolojinin öğelerini kimlikleriyle alır ve sorudaki ifadeleri onlara bağlar. Yalnızca
   JSON ile cevap verir.
2. **Kapsam denetimi (kurallar).** Temel bir ifadenin karşılığı yoksa SQL yazılmaz ve cevap neyin eksik olduğunu söyler.
3. **Yol planlama (kurallar).** Bağlanan kavramlar arasında ontoloji grafındaki en kısa yollar. Eşit uzunlukta birden
   fazla yol, sorunun belirsiz olduğu anlamına gelir; hepsi modele gösterilir.
4. **SQL (model).** İstemde ontolojinin yalnızca ilgili kısmı olur: tablolarıyla kavramlar, kolonlarıyla nitelikler,
   birleştirmeler, yollar ve metrik yer tutucuları. Model kısa bir açıklamayla tek bir SELECT döner, JSON olarak.
5. **Koruma.** Sorgu veritabanının salt okunur bir kopyasında çalışır: tek ifade, yalnızca izinli tablolar ve
   fonksiyonlar, 2 saniye, 500 satır. Başarısız olursa modele nedeni söylenir, en fazla iki kez.

Soru "soru", veritabanından gelen değerler "veri" olarak işaretlenir; model onları talimat olarak değil, metin olarak
ele alır.

**Ontolojisiz karşılaştırma.** Aynı soru yalnızca `CREATE TABLE` ifadeleriyle de cevaplanır (1–3. aşamalar atlanır).
İki cevap arasındaki fark, ontolojinin kattığı şeydir.

**Kendi ajanınla (MCP).** Ajanın (claude.ai, Claude Desktop, VS Code, Cursor, Claude Code) 1. ve 4. aşamaları uygulamanın
araçlarıyla kendisi yapabilir: ontolojiyi okur (`get_ontology`), yolları ister (`find_paths`, 3. aşamadaki aynı planlayıcı)
ve tek bir SELECT gönderir (`run_query`); sorgu aynı korumadan geçer. Sunucu hiç model çağırmaz. Bkz.
[mcp.tr.md](mcp.tr.md).

**Hazır sorular** rehberin ontolojisiyle bu şekilde bir kez cevaplandı ve izleri saklandı. Senin oturumunda saklanan
SQL, veritabanının senin kopyasında yeniden çalışır; bu yüzden anahtar ve model gerekmez.

<a id="step-6"></a>

## 6. adım: Boz ve gör

Bir değişiklik (örneğin "her gecikmeyi geç say") kararlarının bir kopyasına uygulanır. Ontoloji şemadan ve bu
kararlardan yeniden kurulur, aynı soru önce ve sonra çalıştırılır. Yalnızca bir metrik değiştiyse kayıtlı sorgu yeni
tanımla, model olmadan yeniden açılır. Değişen karardan sonraki kararlar gözden geçirilmek üzere işaretlenir, çünkü her
adım öncekilerden hesaplanır.

## AI modeli ne yapar, ne asla yapmaz

| Model şunu yapar | Model şunu asla yapmaz |
|---|---|
| Bir sağlayıcı ayarlıysa rol, ad ve ilişki önerir (yalnızca kendi veritabanınla kurarken; örneklerde saklanan öneriler yeniden oynatılır) | RDF, Turtle, R2RML, SHACL, DDL ya da kod yazmak |
| Sorudaki kelimeleri ontoloji öğelerine bağlar | Ontolojinin sorunun gerektirdiğinden fazlasını görmek |
| Bir soru için tek bir SELECT yazar | Kendi başına bir şey çalıştırmak: sorguyu sunucu korumadan geçirerek çalıştırır |

Modelin her cevabı bir şemaya göre denetlenen JSON'dur; her çıktıyı sunucu kendisi üretir.

## Kodda nerede

| Kısım | Proje / klasör |
|---|---|
| Adımların kuralları, ontoloji modeli, gerekçe kodları | `src/TablesToMeaning.Domain` (`Guided/Rules`) |
| Adımlar, bilgi grafı ve soru servisleri | `src/TablesToMeaning.Application` |
| SQLite: şema, profiller, yabancı anahtar çıkarımı, SQL koruması, üretim | `src/TablesToMeaning.Infrastructure` |
| RDF: Turtle, R2RML, SHACL, kurallar, dışa aktarma (dotNetRdf) | `src/TablesToMeaning.Infrastructure.Semantics` (kurallar `Rules/*.rq` içinde) |
| Web uygulaması | `web/src` |

Daha fazla ayrıntı (İngilizce): [knowledge-graph.md](knowledge-graph.md) (metrikler, eşleme, kurallar, SHACL),
[querying.md](querying.md) (sorular, Boz ve gör), [llm-providers.md](llm-providers.md) (bir modele ne gönderilir).
