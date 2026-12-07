# Tables to Meaning

[English](README.md) · Türkçe

**Kendi veritabanından bir ontoloji kur ve bir AI ajanının onu nasıl kullandığını gör.**

Tables to Meaning, bir SQL veritabanından ontolojinin nasıl kurulduğunu ve bir AI ajanının gerçek SQL ile soru
cevaplarken onu nasıl kullandığını adım adım, yaparak öğretir.

Bir örnek veritabanı seç (ya da kendi SQLite dosyanı yükle) ve altı adımdan geç. Her adımda önce sen karar verirsin;
sonra sistemin ne önerdiğini ve nedenini görürsün: çalışan kural, kanıtı ve bir AI modeli işin içindeyse onun güveni ve
gerekçesi. Sonunda düz bir dille soru sorarsın ve aynı sorunun ontolojiyle ve ontolojisiz cevaplandığını görürsün.

**Canlı demo:** https://tables-to-meaning-production.up.railway.app (arayüz tarayıcın Türkçeyse Türkçe açılır)

![Sentetik havayolu örneğinde 5. adım: soru, ajanın sorgusunun ontoloji grafında kullandığı yol, SQL ve sonucu](docs/images/guided-flow.png)

## Altı adım

| # | Adım | Sen karar verirsin | Öğrenirsin |
|---|---|---|---|
| 1 | Tabloları sınıflandır | Bu tablo bir kavram mı, iki kavram arasında bir bağlantı mı, yoksa bir değer listesi mi? | Sınıflar ve ilişkiler |
| 2 | Kavramları adlandır | `InvoiceLine` aslında nedir? Etiket, açıklama, eş anlamlılar | İş sözlüğü |
| 3 | İlişkileri tanımla | Ad, yön, özellikler (geçişli, ters, fonksiyonel) | Nesne özellikleri, çıkarım |
| 4 | Metrikleri tanımla | "Gelir" tam olarak nasıl hesaplanır? Tanımı onayla | Anlam katmanı (semantic layer), onaylı tanımlar |
| 5 | Soru sor | Ajan ontolojiyle cevaplar; aynı soru ontolojisiz de sorulur | Ontolojinin değeri |
| 6 | Boz ve gör | Bilerek yanlış bir tanımı onayla ve cevabın değiştiğini izle | İnsan onayının neden önemli olduğu |

**Otomatik mod** 1–4. adımları tek tıkla tamamlar: bir örneği keşfederken rehberin cevaplarıyla (böylece hazır
cevaplar ontolojinle eşleşir), kendi veritabanınla kurarken önerilerle. 3. adımdan sonra uygulama verinden bir bilgi
grafı kurar: bir R2RML eşlemesi, üretilen üçlüler, "Neden?" diye sorabileceğin kural tabanlı çıkarımlar ve bir SHACL
kalite raporu.

Her adımın arkasında ne olduğunu merak ediyorsan: [Nasıl çalışır: teknik](docs/how-it-works.tr.md). Uygulamada da her
adımın rehberinde bir **Perde arkası** bölümü var.

## İki yol

- **Keşfet:** açıklamalı bir rehberle gelen üç veritabanı: Northwind, Chinook ve şifreli kolon adları (`FLT_NO`,
  `DEP_STN`) olan, hiç yabancı anahtar tanımlamamış sentetik bir havayolu veritabanı. Keşfet hiç model çağırmaz: AI
  önerileri ve hazır soruların cevapları önceden hesaplandı ve senin oturumunda yeniden oynatılır.
- **Kur:** kendi SQLite dosyanla (en fazla 20 MB, 100 tablo ve 2 milyon satır). Aynı adımlar, rehber notları yerine
  kuralların gerekçeleriyle. Sonucu Turtle, RDF/XML (OWL) ya da JSON-LD olarak, R2RML eşlemesi ve SHACL şekilleriyle
  birlikte dışa aktar; temel IRI'yi ve köken açıklamalarının kalıp kalmayacağını seç. OWL çıktıları ROBOT'un OWL 2 DL
  profil denetiminden geçer ve Protégé'de açılır ([nasıl denetlendiği](docs/operations.md#export-check), İngilizce).

## Diller

Arayüz İngilizce ve Türkçedir: tarayıcının dilini izler, başlıktaki seçim de tercihini hatırlar. Örneklerin rehber
notları ve hazır soruları şimdilik İngilizce.

<a id="kurulum"></a>

## Kurulum

Her sürüm, Intel/AMD ve Apple Silicon/ARM bilgisayarlar için bir Docker imajı olarak yayımlanır:
`ghcr.io/turkyilmazomer/tables-to-meaning`. Yalnızca denemek istiyorsan [canlı demo](https://tables-to-meaning-production.up.railway.app)
kurulum gerektirmez.

```bash
docker run --rm -p 8080:8080 ghcr.io/turkyilmazomer/tables-to-meaning:1
# http://localhost:8080 adresini aç
```

`:1` en yeni 1.x sürümüdür; tek bir sürüme sabitlemek için `:1.0.0`, en yenisi için `:latest` kullan. Oturumlar
konteynerin içinde tutulur ve konteyner durunca kaybolur; saklamak için `-v ttm-sessions:/data -e Sessions__Root=/data/sessions`
ekle.

### Adım adım, geliştirici araçları olmadan

1. **Docker Desktop'ı kur:** [docker.com/products/docker-desktop](https://www.docker.com/products/docker-desktop/)
   (kişisel kullanım için ücretsiz) adresinden indir ve başlat. Motorun çalıştığını söyleyene kadar bekle.
2. **Bir terminal aç.** Mac'te: Cmd+Boşluk'a bas, *Terminal* yaz, Enter'a bas. Windows'ta: Başlat menüsünü aç,
   *PowerShell* yaz, Enter'a bas.
3. **Bu satırı yapıştır** ve Enter'a bas. İlk seferde yaklaşık 130 MB indirir.

   ```bash
   docker run --rm -p 8080:8080 ghcr.io/turkyilmazomer/tables-to-meaning:1
   ```

4. Terminalde `Now listening on: http://[::]:8080` yazınca tarayıcında **http://localhost:8080** adresini aç.
5. **Bir örnek seç** ve adımları izle. Hazır sorular API anahtarı gerektirmez. Kendi soruların için 5. adımda bir
   Claude API anahtarı yapıştır; anahtar o tarayıcı sekmesinde kalır ve hiç saklanmaz.
6. **Durdurmak için** terminale dön ve Ctrl+C'ye bas. Daha sonra **güncellemek için**
   `docker pull ghcr.io/turkyilmazomer/tables-to-meaning:1` çalıştır ve yeniden başlat.

8080 portu doluysa ilk sayıyı değiştir: `-p 9090:8080`, sonra http://localhost:9090 adresini aç.

### Kaynak koddan çalıştır

Docker Compose ile (imajı bu depodan derler):

```bash
docker compose up --build
# http://localhost:8080 adresini aç
```

Geliştirme için (.NET 10 SDK ve Node 22):

```bash
dotnet run --project src/TablesToMeaning.AppHost     # API + Vite geliştirme sunucusu, Aspire paneliyle
```

Örnekler için API anahtarı gerekmez: hazır sorular anahtarsız çalışır. Kendi veritabanında AI önerileri almak ya da
kendi sorularını sormak için [docs/llm-providers.md](docs/llm-providers.md) (İngilizce) sayfasına bak (Claude, Ollama
üzerinden yerel bir model ya da OpenAI uyumlu herhangi bir uç nokta). Tarayıcıda kendi anahtarını da kullanabilirsin:
her istekle gönderilir, hiç saklanmaz ve loglanmaz.

<a id="claudeunla-sor"></a>

## Claude'unla sor (MCP)

Kendi AI ajanını uygulamaya bir MCP sunucusu olarak bağla ve sorularını orada sor: ajan ontolojiyi uygulamanın
araçlarıyla okur, tek bir SELECT yazar, sorguyu uygulamanın SQL koruması çalıştırır. Hiçbir yere API anahtarı girilmez;
düşünme maliyeti ajanının kendi hesabından gider. Her sorgu uygulamada canlı görünür.

**Adres:** `https://tables-to-meaning-production.up.railway.app/mcp` (kendi Docker kurulumunda: `http://localhost:8080/mcp`).

| İstemci | Nasıl eklenir |
|---|---|
| **claude.ai** ve **Claude Desktop** | Ayarlar → Connectors → **Add custom connector**, ad *Tables to Meaning*, yukarıdaki adres, kimlik doğrulama yok. Tüm planlarda var (Free: tek özel bağlayıcı); Team ve Enterprise'da önce bir Owner kuruluşa ekler ([Anthropic'in rehberi](https://support.claude.com/en/articles/11175166-get-started-with-custom-connectors-using-remote-mcp), İngilizce). Bu bağlayıcılar sunucuya Anthropic'in bulutundan bağlanır; bu yüzden `localhost` değil, herkese açık adres gerekir. |
| **VS Code** | Tek tık: uygulamada *VS Code'a kur* (5. adım, *Kendi ajanınla sor*). Ya da: komut paleti → *MCP: Add Server…* → HTTP, ya da `mcp.json` dosyasına: `{"servers": {"tables-to-meaning": {"type": "http", "url": "https://tables-to-meaning-production.up.railway.app/mcp"}}}`. Copilot Chat'in agent modunda sor; orada bir Claude modeli seçebilirsin. |
| **Cursor** | Tek tık: uygulamada *Cursor'a kur* (5. adım). Ya da: Settings → MCP → *Add new MCP server*, ya da `~/.cursor/mcp.json` dosyasına: `{"mcpServers": {"tables-to-meaning": {"url": "https://tables-to-meaning-production.up.railway.app/mcp"}}}`. |
| **Claude Code** | `claude mcp add --transport http tables-to-meaning https://tables-to-meaning-production.up.railway.app/mcp` |

**Bir örnekle dene** (kod gerekmez): *"Tables to Meaning ile chinook örneğini aç ve en çok gelir getiren üç türü söyle."*
Ajan `open_sample`, `get_ontology`, `find_paths` ve `run_query` araçlarını çağırır ve sana sorgularını, ontoloji
grafında kullandığı yolla birlikte canlı izleyebileceğin bir bağlantı verir.

**Kendi ontolojin ya da veritabanın:** uygulamada 1–4. adımları tamamla, sonra 5. adımda *Kendi ajanınla sor* altında bir
bağlantı kodu oluştur ve ajanına *"Tables to Meaning oturumumu bu kodla aç: …"* de. Sorguları çalıştıkça 5. adımda görünür.
Kod yalnızca o oturuma okuma erişimi verir, bir kez gösterilir, oturumla biter ve iptal edilebilir.

Araçlar yalnızca okur: kararlarını değiştiren araç yok ve her sorgu korumadan salt okunur geçer (tek ifade, 2 saniye,
500 satır; ajana en fazla 50 satır gider). Ayrıntılar, sınırlar ve her aracın ne döndürdüğü:
[docs/mcp.tr.md](docs/mcp.tr.md).

## Bir AI modeline ne gider, ne gitmez

- Model asla RDF, SQL DDL ya da kod yazmaz. Bir şemaya göre doğrulanan JSON öneriler döner; her çıktıyı sunucu
  kendisi üretir.
- Bir şey gönderilmeden önce uygulama neyin gönderileceğini gösterir. Yalnızca şema modu hiç örnek değer göndermez.
- Üretilen SQL, veritabanının salt okunur bir kopyasında bir korumadan geçerek çalışır: yalnızca okuma, tek ifade,
  2 saniye zaman aşımı, 500 satır.
- Yüklenen veritabanları oturumlarının klasöründe kalır ve 24 saat sonra silinir. Oturumlar arasında hiçbir şey
  paylaşılmaz.
- Sunucu yalnızca anonim günlük sayılar tutar (örnek başına oturum, ajan sohbetleri ve sorguları, ajan istemcisinin türü);
  adres, kimlik, soru ya da veri tutmaz ([ayrıntılar](docs/operations.md#usage-counts), İngilizce).

## Ontoloji işe yarıyor mu?

Üç örnekte Claude Sonnet 5.5 ile ölçüldü; her soru bir kez ontolojiyle, bir kez yalnızca şemayla cevaplandı. Temiz
şemalarda (Chinook, Northwind) iki koşul 20 sorunun hepsinde aynı sonucu verdi. Şifreli havayolu şemasında ontoloji üç
soruyu kazandı, hiçbirini kaybetmedi: üçü de dakiklikle ilgili; "zamanında" bir iş kuralıdır (15 dakikadan az gecikme)
ve bunu yalnızca onaylı metrik söyler. Ontolojinin kapsamadığı üç sorunun hepsini ontolojili koşul reddetti; yalnızca
şema koşulu her biri için bir sorgu yazdı. Tek çalıştırmalık tüm sonuçlar ve çalıştırmadan önce yazılan tahminler
[docs/query-evaluation.md](docs/query-evaluation.md) (İngilizce) sayfasında.

## Microsoft'un Ontology Playground'undan farkı

[Microsoft'un Ontology Playground'u](https://microsoft.github.io/Ontology-Playground/), ontolojiler ve Microsoft Fabric
IQ için statik bir öğrenme aracıdır: hazır ontolojiler ya da şablonlardan oluşan bir katalogla başlarsın, onları görsel
bir tasarımcıda düzenlersin ve doğal dildeki soruların ontolojinin varlıklarına ve ilişkilerine nasıl eşlendiğini
görürsün. Ontoloji modellemenin kendisini öğrenmek için iyi bir yerdir; iki araç birbirini tamamlar.

Bu proje ise veriden başlar:

- **Ontolojiyi kendi veritabanından çıkarır.** Tablolar, kolonlar, yabancı anahtarlar ve profili çıkarılan değerler,
  her önerinin kanıtıyla birlikte kavramlara, niteliklere ve ilişkilere dönüşür; her birine sen karar verirsin.
- **Gerçek SQL yazan bir ajan gösterir.** Sorular, veritabanında salt okunur bir korumadan geçerek çalışan sorgularla
  cevaplanır; iz, her sorgunun hangi ontoloji öğelerini ve yollarını kullandığını gösterir.
- **Ontolojinin ne zaman fark yarattığını ölçer.** Her soru yalnızca şemayla da cevaplanır; sonuçlar altın sorgularla
  ve çalıştırmadan önce yazılan tahminlerle karşılaştırılır.

## Dokümantasyon

| Doküman | Konu |
|---|---|
| [docs/mcp.tr.md](docs/mcp.tr.md) | Kendi ajanınla sor: MCP araçları, güvenlik ve sınırlar |
| [docs/how-it-works.tr.md](docs/how-it-works.tr.md) | Her adımın arkasında ne olduğu, diyagramlarla |
| [docs/architecture.md](docs/architecture.md) | Kodun nasıl düzenlendiği ve bir oturumun içinden nasıl aktığı (İngilizce) |
| [docs/operations.md](docs/operations.md) | Ayarlar, barındırma (Docker, Railway), ontoloji IRI'leri, yük ve dışa aktarma denetimleri (İngilizce) |
| [docs/llm-providers.md](docs/llm-providers.md) | Model sağlayıcıları, neyin gönderildiği, örnek önerilerinin önceden hesaplanması (İngilizce) |
| [docs/knowledge-graph.md](docs/knowledge-graph.md) | Metrikler, eşleme, çıkarım kuralları, SHACL (İngilizce) |
| [docs/querying.md](docs/querying.md) | Sorular, ontolojili / ontolojisiz karşılaştırma, Boz ve gör, kotalar (İngilizce) |
| [docs/evaluation.md](docs/evaluation.md) | AI önerilerinin nasıl değerlendirildiği (İngilizce) |
| [docs/query-evaluation.md](docs/query-evaluation.md) | Sorgu karşılaştırmasının sonuçları (İngilizce) |
| [samples/README.md](samples/README.md) | Örnek veritabanları, kaynakları ve lisansları (İngilizce) |

## Kullanılanlar

.NET 10 ve ASP.NET Core, [dotNetRdf](https://dotnetrdf.org/) (RDF, SPARQL, SHACL), Microsoft.Data.Sqlite, React,
Vite, TypeScript ve ELK yerleşimleriyle [Cytoscape.js](https://js.cytoscape.org/).

## Katkı

[CONTRIBUTING.md](CONTRIBUTING.md) (İngilizce) sayfasına bak.

## Lisans

[Apache Lisansı 2.0](LICENSE). Gelen örnek veritabanları kendi lisanslarını korur (Northwind ve Chinook için MIT);
bkz. [samples/README.md](samples/README.md).
