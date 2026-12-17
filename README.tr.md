# Tables to Meaning

[English](README.md) · Türkçe

**Kendi veritabanından bir ontoloji kur ve bir AI ajanının onu nasıl kullandığını gör.**

Tables to Meaning, bir SQL veritabanından ontolojinin nasıl kurulduğunu ve bir AI ajanının gerçek SQL ile soru
cevaplarken onu nasıl kullandığını adım adım, yaparak öğretir.

Bir örnek veritabanı seç (ya da kendi SQLite dosyanı yükle) ve altı adımdan geç. Her adımda önce sen karar verirsin;
sonra sistemin ne önerdiğini ve nedenini görürsün: çalışan kural, kanıtı ve bir AI modeli işin içindeyse onun güveni ve
gerekçesi. Sonunda hazır soruları seçersin ya da kendi sorunu AI asistanınla MCP üzerinden sorarsın; aynı sorunun
ontolojiyle ve ontolojisiz cevaplandığını görürsün.

**Canlı demo:** https://ontology.omerturkyilmaz.com (arayüz tarayıcın Türkçeyse Türkçe açılır)

![Sentetik havayolu örneğinde 5. adım: soru, ajanın sorgusunun ontoloji grafında kullandığı yol, SQL ve sonucu](docs/images/guided-flow.png)

## Altı adım

| # | Adım | Sen karar verirsin | Öğrenirsin |
|---|---|---|---|
| 1 | Tabloları sınıflandır | Bu tablo bir kavram mı, iki kavram arasında bir bağlantı mı, yoksa bir değer listesi mi? | Sınıflar ve ilişkiler |
| 2 | Kavramları adlandır | `InvoiceLine` aslında nedir? Etiket, açıklama, eş anlamlılar | İş sözlüğü |
| 3 | İlişkileri tanımla | Ad, yön, özellikler (geçişli, ters, fonksiyonel) | Nesne özellikleri, çıkarım |
| 4 | Metrikleri tanımla | "Gelir" tam olarak nasıl hesaplanır? Tanımı onayla | Anlam katmanı (semantic layer), onaylı tanımlar |
| 5 | Soru sor | Ajan ontolojiyle cevaplar; aynı soru ontolojisiz de sorulur | Ontolojinin değeri |
| 6 | Bir kararı değiştir | Bilerek yanlış bir tanımı onayla ve cevabın değiştiğini izle | İnsan onayının neden önemli olduğu |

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

## Katmanlar: NVIDIA Auto Ontology, Wren AI ve Apache Ossie

Ontolojin [Apache Ossie](https://ossie.apache.org/) (Apache kuluçka projesi) modeli olarak da dışa aktarılır;
[NVIDIA Auto Ontology](https://github.com/NVIDIA/auto-ontology) bu biçimi içe aktarır. [Wren AI](https://github.com/Canner/WrenAI)
için de ayrı bir model üretilir. [Katmanlar sayfası](https://ontology.omerturkyilmaz.com/layers) ham şemayı, OWL
ontolojisini ve bu dosyaları yan yana koyar; her kavramın, ilişkinin ve metriğin nerede ne kadar korunduğunu gösterir:
zincirler ve değere göre sınıflar yalnızca OWL'da, hesaplanabilen metrikler ise diğerlerinde kalır.
[Nasıl çalışır, dosyalar nasıl yüklenir](docs/layers.md) (İngilizce).

## Diller

Arayüz İngilizce ve Türkçedir: tarayıcının dilini izler, başlıktaki seçim de tercihini hatırlar. Örneklerin rehber
notları, adım girişleri, hazır soruları ve açıklamaları da Türkçe gösterilir. Modelin kendi metinleri (AI önerilerinin
gerekçeleri, hazır cevabın hazırlandığı İngilizce soru) İngilizce kalır ve uygulama bunu belirtir.

<a id="kurulum"></a>

## Kurulum

Her sürüm, Intel/AMD ve Apple Silicon/ARM bilgisayarlar için bir Docker imajı olarak yayımlanır:
`ghcr.io/turkyilmazomer/tables-to-meaning`. Yalnızca denemek istiyorsan [canlı demo](https://ontology.omerturkyilmaz.com)
kurulum gerektirmez.

```bash
docker run --rm -p 8080:8080 ghcr.io/turkyilmazomer/tables-to-meaning:2
# http://localhost:8080 adresini aç
```

`:2` en yeni 2.x sürümüdür; tek bir sürüme sabitlemek için `:2.0.0`, en yenisi için `:latest` kullan. Oturumlar
konteynerin içinde tutulur ve konteyner durunca kaybolur; saklamak için `-v ttm-sessions:/data -e Sessions__Root=/data/sessions`
ekle.

### Adım adım, geliştirici araçları olmadan

1. **Docker Desktop'ı kur:** [docker.com/products/docker-desktop](https://www.docker.com/products/docker-desktop/)
   (kişisel kullanım için ücretsiz) adresinden indir ve başlat. Motorun çalıştığını söyleyene kadar bekle.
2. **Bir terminal aç.** Mac'te: Cmd+Boşluk'a bas, *Terminal* yaz, Enter'a bas. Windows'ta: Başlat menüsünü aç,
   *PowerShell* yaz, Enter'a bas.
3. **Bu satırı yapıştır** ve Enter'a bas. İlk seferde yaklaşık 130 MB indirir.

   ```bash
   docker run --rm -p 8080:8080 ghcr.io/turkyilmazomer/tables-to-meaning:2
   ```

4. Terminalde `Now listening on: http://[::]:8080` yazınca tarayıcında **http://localhost:8080** adresini aç.
5. **Bir örnek seç** ve adımları izle. Uygulamanın hiçbir yerinde API anahtarı gerekmez. Kendi sorularını AI
   asistanınla MCP üzerinden sor ([Kendi AI asistanınla sor](#kendi-ai-asistaninla-sor)).
6. **Durdurmak için** terminale dön ve Ctrl+C'ye bas. Daha sonra **güncellemek için**
   `docker pull ghcr.io/turkyilmazomer/tables-to-meaning:2` çalıştır ve yeniden başlat.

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

Uygulama API anahtarı istemez: hazır sorular önceden hesaplandı, kendi soruların AI asistanınla MCP üzerinden gider.
Sunucunun yüklenen veritabanlarında AI önerisi üretmesi için işletmecisi bir sağlayıcı ayarlar:
[docs/llm-providers.md](docs/llm-providers.md) (İngilizce; Claude, Ollama üzerinden yerel bir model ya da OpenAI uyumlu
herhangi bir uç nokta).

<a id="kendi-ai-asistaninla-sor"></a>
<a id="claudeunla-sor"></a>

## Kendi AI asistanınla sor (MCP)

Kendi AI asistanını uygulamaya uzak bir MCP sunucusu (*bağlayıcı*) olarak bağla ve sorularını orada sor: asistan
ontolojiyi uygulamanın araçlarıyla okur, tek bir SELECT yazar, sorguyu uygulamanın SQL koruması çalıştırır. Hiçbir yere
API anahtarı girilmez, giriş de gerekmez; düşünme maliyeti asistanının kendi hesabından gider. Her sorgu uygulamada canlı
görünür.

**Adres:** `https://ontology.omerturkyilmaz.com/mcp` (kendi Docker kurulumunda: `http://localhost:8080/mcp`).

**Kendi ontolojin ya da veritabanın, üç adımda:**

1. Yukarıdaki adresi asistanına ekle (aşağıdaki tablo).
2. Uygulamada 3. adımı (ilişkiler) bitir ya da asistana kurdur (aşağıda). Adımlar panelinin üstündeki **Kendi AI
   asistanınla sor** satırı paneli sağda açar, orada *Bağlantı kodu oluştur*'a tıkla.
3. *Mesajı kopyala*'ya tıkla, asistanına yapıştır ve sonuna sorunu yaz. Mesaj şöyledir: *"Tables to Meaning'e şu bağlantı
   koduyla bağlan: … Sonra bu veritabanı hakkında şu soruyu cevapla: …"*. Asistanın sorguları çalıştıkça 5. adımda görünür.

Kod yalnızca o veritabanında geçerlidir: okur ve sorgular; 1–4. adımlarda karar vermesi yalnızca kurmaya izin verirsen
mümkündür (aşağıda). Bir kez gösterilir, oturumla (24 saat) biter ve *İptal et* ile iptal edilebilir.

**Ontolojiyi asistanın kursun:** **Kendi AI asistanınla sor** satırı 1. adımdan itibaren oradadır. Kodu *Asistan karar
da verebilsin* açıkken oluştur, hazır mesajı yapıştır; asistan kurma araçlarıyla 1–4. adımlardan geçer, sen her kararı
uygulamada canlı izler ve istediğini değiştirirsin. Asistanın kararları onun kararı olarak işaretlenir ve puanlanmaz.
Ayrıntılar: [docs/mcp.tr.md](docs/mcp.tr.md#ontolojiyi-mcp-ile-kurmak).

**Bir örnekle dene** (kod gerekmez): *"Tables to Meaning ile chinook örneğini aç ve en çok gelir getiren üç türü söyle."*
Asistan `open_sample`, `get_ontology`, `find_paths` ve `run_query` araçlarını çağırır ve sana sorgularını, ontoloji
grafında kullandığı yolla birlikte canlı izleyebileceğin bir bağlantı verir.

### Hangi asistanlar bağlanabilir

Yalnızca resmî dokümanlarında adresle uzak MCP sunucusu eklenebildiği yazan asistanlar listelendi (7 Aralık 2026'da
kontrol edildi). Sohbet asistanlarının bağlayıcıları sunucuya kendi bulutlarından bağlanır; bu yüzden `localhost` değil,
herkese açık adres gerekir.

| Asistan | Planlar | Nasıl eklenir |
|---|---|---|
| **Claude** (claude.ai, Claude Desktop ve mobil) | Tüm planlar; Free: tek özel bağlayıcı. Team ve Enterprise'da önce bir Owner kuruluşa ekler. | Ayarlar → Connectors → **Add custom connector**, ad *Tables to Meaning*, yukarıdaki adres, kimlik doğrulama yok. [Anthropic](https://support.claude.com/en/articles/11175166-get-started-with-custom-connectors-using-remote-mcp) |
| **ChatGPT** | Business, Enterprise ve Edu (tam MCP, web); Pro (yalnızca okuma ve getirme izinli özel MCP sunucuları: soru sorulabilir, asistana ontoloji kurdurulamaz). Plus ve Free listede yok. | Geliştirici modunda: Ayarlar → Plugins → yukarıdaki adresle, kimlik doğrulamasız bir MCP sunucusu ekle (*Create as a plugin*). [OpenAI yardım](https://help.openai.com/en/articles/12584461-developer-mode-and-mcp-apps-in-chatgpt), [geliştirici rehberi](https://developers.openai.com/api/docs/guides/developer-mode) |
| **Gemini uygulaması** | Kişisel Google hesabı, 18 yaş üstü, ABD'de, Gemini geçmişi açık; iş ve okul hesapları değil. | Web'de Gemini → Bağlı uygulamalar → MCP adresiyle özel uygulama ekle; sonra web ve mobil uygulamada çalışır. Google'ın sayfası kimlik doğrulamasız sunucuların desteklenip desteklenmediğini söylemiyor. [Google](https://support.google.com/gemini/answer/17209137) |
| **Mistral Le Chat** | Tüm planlar; özel bağlayıcıları yalnızca yönetici ekler (Free, Pro ve Student'ta yönetici sensin). | Connectors → yukarıdaki adresle bir MCP bağlayıcısı ekle, kimlik doğrulama *None*. [Mistral](https://docs.mistral.ai/le-chat/knowledge-integrations/connectors/mcp-connectors) |
| **Microsoft Copilot Studio** | Kurumsal lisans. | Bir ajana yukarıdaki adresle bir Model Context Protocol aracı ekle, kimlik doğrulama *None*. [Microsoft](https://learn.microsoft.com/en-us/microsoft-copilot-studio/mcp-add-existing-server-to-agent) |
| **VS Code** | Hepsi (Copilot Chat ajan modu). | Tek tık: uygulamadaki kutuda *VS Code'a kur*. Ya da: komut paleti → *MCP: Add Server…* → HTTP, ya da `mcp.json` dosyasına: `{"servers": {"tables-to-meaning": {"type": "http", "url": "https://ontology.omerturkyilmaz.com/mcp"}}}`. |
| **Cursor** | Hepsi. | Tek tık: kutuda *Cursor'a kur*. Ya da: Settings → MCP → *Add new MCP server*, ya da `~/.cursor/mcp.json` dosyasına: `{"mcpServers": {"tables-to-meaning": {"url": "https://ontology.omerturkyilmaz.com/mcp"}}}`. |
| **Claude Code** | Hepsi. | `claude mcp add --transport http tables-to-meaning https://ontology.omerturkyilmaz.com/mcp` |

Her sorgu korumadan salt okunur geçer (tek ifade, 2 saniye, 500 satır; asistana en fazla 50 satır gider). Kararları
yalnızca kurma araçları değiştirir, o da yalnızca kurmaya izin veren bir kodla. Ayrıntılar, sınırlar ve her aracın ne döndürdüğü:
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
- **Ontolojinin ne zaman fark yarattığını ölçer.** Her soru yalnızca şemayla da cevaplanır; sonuçlar referans sorgularla
  ve çalıştırmadan önce yazılan tahminlerle karşılaştırılır.

## Dokümantasyon

| Doküman | Konu |
|---|---|
| [docs/mcp.tr.md](docs/mcp.tr.md) | Kendi AI asistanınla sor: MCP araçları, güvenlik ve sınırlar |
| [docs/how-it-works.tr.md](docs/how-it-works.tr.md) | Her adımın arkasında ne olduğu, diyagramlarla |
| [docs/architecture.md](docs/architecture.md) | Kodun nasıl düzenlendiği ve bir oturumun içinden nasıl aktığı (İngilizce) |
| [docs/operations.md](docs/operations.md) | Ayarlar, barındırma (Docker, Railway), ontoloji IRI'leri, yük ve dışa aktarma denetimleri (İngilizce) |
| [docs/layers.md](docs/layers.md) | NVIDIA Auto Ontology, Wren AI ve Apache Ossie için dışa aktarma; her birinin neyi koruduğu (İngilizce) |
| [docs/llm-providers.md](docs/llm-providers.md) | Model sağlayıcıları, neyin gönderildiği, örnek önerilerinin önceden hesaplanması (İngilizce) |
| [docs/knowledge-graph.md](docs/knowledge-graph.md) | Metrikler, eşleme, çıkarım kuralları, SHACL (İngilizce) |
| [docs/querying.md](docs/querying.md) | Sorular, ontolojili / ontolojisiz karşılaştırma, bir kararı değiştirmek (6. adım), kotalar (İngilizce) |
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
