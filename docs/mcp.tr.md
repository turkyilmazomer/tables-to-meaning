# Kendi AI asistanınla sor (MCP)

Türkçe · [English](mcp.md)

Uygulama aynı zamanda `/mcp` adresinde bir MCP sunucusudur (Streamable HTTP). Kullanıcı kendi AI asistanını (Claude,
ChatGPT, Gemini, Mistral Le Chat, Copilot Studio, VS Code, Cursor, Claude Code ya da herhangi bir MCP istemcisi) bağlar ve
sorusunu orada sorar. Ajan ontolojiyi
araçlarla okur, tek bir SELECT yazar; sunucu sorguyu diğer her şeyde kullanılan aynı SQL korumasından geçirerek çalıştırır.
Sunucu bu yolda hiç model çağırmaz ve anahtar tutmaz. Adres: `https://ontology.omerturkyilmaz.com/mcp`.

## Asistanlar ve kurulum

Her asistanın kurulumu, desteklediği planlar ve resmî kaynaklar: [README.tr.md](../README.tr.md#kendi-ai-asistaninla-sor).
Kısaca (resmî dokümanlar, 7 Aralık 2026'da kontrol edildi):

| Asistan | Adresle uzak MCP | Planlar |
|---|---|---|
| Claude | Özel bağlayıcı | Tüm planlar (Free: bir tane); Team/Enterprise: Owner ekler |
| ChatGPT | Geliştirici modu | Business, Enterprise, Edu; Pro yalnızca okuma ve getirmeyle |
| Gemini uygulaması | Bağlı uygulamalar, MCP adresiyle özel uygulama | Kişisel hesap, 18+, ABD; kimlik doğrulamasız destek belirtilmemiş |
| Mistral Le Chat | Özel MCP bağlayıcısı, kimlik doğrulama *None* olabilir | Tüm planlar, yönetici ekler |
| Microsoft Copilot Studio | Ajanda MCP aracı, kimlik doğrulama *None* olabilir | Kurumsal lisans |
| VS Code, Cursor, Claude Code | Yerel ayar | Hepsi |

3. adım tamamlanınca adımlar panelinin üstünde **Kendi AI asistanınla sor** satırı çıkar ve paneli sağda açar: adresi ve claude.ai'de nasıl
ekleneceğini tek satırla gösterir, tek tıkla bağlantı kodu üretir ve arayüz dilinde, hiçbir asistanın adını anmayan hazır
bir mesajı kopyalamaya sunar: *"Tables to Meaning'e şu bağlantı koduyla bağlan: {kod}. Sonra bu veritabanı hakkında şu
soruyu yanıtla: "*. VS Code (`vscode:mcp/install?…`, sunucunun JSON'u) ve Cursor
(`cursor://anysphere.cursor-deeplink/mcp/install?…`, base64 ayarı) için tek tık kurulum bağlantıları da var. Tanıtım
sayfası akışı anlatır ve yukarıdaki asistanları listeler.

## Araçlar

Her araç salt okunurdur (`readOnlyHint: true`, `destructiveHint: false`, `openWorldHint: false`). Açıklamalar ajana her
aracı ne zaman ve hangi sırayla çağıracağını söyler; sunucunun talimatları sırayı tekrarlar ve her sonuç bir `next`
ipucuyla biter.

| Sıra | Araç | Girdi | Çıktı |
|---|---|---|---|
| 1 | `open_sample` | `sample`: `chinook` \| `northwind` \| `aero` | `context`, `title`, `description`, kavram, ilişki ve metrik sayıları, `watchUrl`, `next` |
| 1 (yerine) | `open_session` | `connectionCode` | aynısı; `watchUrl` yerine `appNote` |
| 2 | `get_ontology` | `context` | `concepts` (kimlik, ad, diğer adlar, açıklama, tablo, `valueList`, `Table.Column` ve tipiyle nitelikler), `relationships` (nereden, nereye, SQL birleştirmesi, en fazla bir, geçişli, ters yön adı), `metrics` (ayrıntı düzeyi, biçim, `{{metric:id}}` yer tutucusu, onaylı ifade), `notes` |
| 3 | `find_paths` | `context`, `from`, `to` (en fazla 5) | her hedef için: bağlı mı, eşit uzunlukta kaç yol var, `ambiguous`, her adımın birleştirmesiyle en fazla 4 yol |
| isteğe bağlı | `get_values` | `context`, `element` | bir değer listesinin en fazla 20 değeri ya da bir niteliğin en sık değerleri (profilden) |
| 4 | `run_query` | `context`, `question` (≤300), `sql` (tek SELECT, ≤4000), `concepts` (kimlikler, ≤20) | `ran`, `columns`, en fazla 50 `rows` (değer başına ≤200 karakter), `rowCount`, `truncated`, `expandedSql` ya da `error {code, message}`; `unknownConcepts` |

`open_sample` kod istemez: örnekler rehber ontolojileriyle açılır. Bu ontoloji gizli bir oturumdan bir kez kurulur (bilgi
grafı ısındırması açılışta teslim eder) ve salt okunur paylaşılır; sorgular örneğin kendi veritabanını okur. `open_session`
yalnızca kullanıcının kendi ontolojisi ya da yüklemesi içindir; oturumun 1–3. adımları tamamlamış olması gerekir (ilişkileriyle bir ontoloji; metrikler isteğe bağlı).

Metrik yer tutucusunu sunucu, uygulamanın kendi sorularındaki gibi onaylı ifadeyle açar
([querying.md](querying.md#metric-macros), İngilizce). Başarısız bir sorgu, korumanın koduyla (`guard.action`,
`guard.invalid`, `guard.timeout`…) `error` olarak döner; ajan düzeltip aynı soruyla `run_query`'yi yeniden çağırır,
uygulama denemeleri tek bir sorunun altında gösterir.

## Kullanıcı ne görür

- **Örnekler:** `watchUrl` (`/watch/{id}`) salt okunur bir sayfa açar: ontoloji grafı, ajanın soruları ve seçilen soru için
  uygulamadakiyle aynı iz (kavramlar, graftaki yol, SQL ve sonuç). İzleme kimliği rastgeledir, bağlam kimliğinden ayrıdır
  ve bağlamla birlikte (24 saat) biter.
- **Kendi oturumu:** sorular çalıştıkça 5. adımda görünür (sunucu gönderimli olaylar, SSE), *asistanın sordu* diye işaretlenir
  ve cevap kartında açılır. Oturumun geçmişine eklenir; Boz ve gör de onları kullanabilir.

## Bağlantı kodları

- 3. adım tamamlanınca çıkan *Kendi AI asistanınla sor* kutusunda (*Bağlantı kodu oluştur*) üretilir: 16 rastgele bayt (22 karakter), bir kez gösterilir, yalnızca sayfanın
  belleğinde tutulur. Sunucu yalnızca SHA-256 özetini saklar: oturumların yanında `agent-codes/{özet}.json` ve oturumda özet.
- Kod oturum kimliği değildir: oturumu tarayıcıda açamaz ya da bir kararı değiştiremez, yalnızca araçlarla okur.
- Yeni kod oluşturmak eskisini iptal eder; *İptal et* onu hemen bitirir ve o oturumun açık bağlamları bundan sonra
  `agent.codeInvalid` döner. Kod oturumuyla (24 saat) biter.
- Hiçbir araç çıktısı, bağlantı ya da log kodu veya oturum kimliğini içermez (bir entegrasyon testi çıktıları ve logları
  denetler).

## Araçlar ne döndürür, ne asla döndürmez

| Döner | Asla dönmez |
|---|---|
| Ontoloji bilgisi: adlar, açıklamalar, tablolar, kolonlar, birleştirmeler, metrik tanımları, rehber notları | Başka oturumların verisi |
| Değer listelerinin değerleri ve bir kolonun en sık 5 değeri (profilden) | Oturum kimliği ya da kod |
| Bir sorgunun en fazla 50 satırı, her değer 200 karakterde kesilir | Dosya yolları, sunucu ayarları, anahtarlar, yığın izleri |

Yüklenen bir veritabanında bu, kullanıcının kendi verisinin kendi asistan hesabına gitmesi demektir; kutu bunu
söyler. Veritabanı değerleri talimat gibi görünen metin içerebilir; araç açıklamaları değerlerin veri olduğunu söyler ve
araçlar yalnızca o bağlamın verisini okuduğu için zarar sınırlıdır.

## Sınırlar

claude.ai bağlayıcıları sunucuya birkaç Anthropic adresinden bağlanır; adres başına bir sınır bütün claude.ai
kullanıcılarına tek bir kota paylaştırırdı. Bu yüzden sınırlar MCP oturumu ve bağlam başınadır, sunucu genelinde üst
sınırlar vardır; adres başına sınır yalnızca yüksek bir güvenlik ağıdır.

| Sınır | Varsayılan | Ayar |
|---|---|---|
| MCP oturumu başına dakikada araç çağrısı | 120 | `Mcp:CallsPerSessionPerMinute` |
| MCP oturumu başına dakikada açılan bağlam | 10 | `Mcp:OpensPerSessionPerMinute` |
| MCP oturumu başına dakikada sorgu | 30 | `Mcp:QueriesPerSessionPerMinute` |
| Bağlam başına dakikada araç çağrısı | 60 | `Mcp:CallsPerContextPerMinute` |
| Bağlam başına dakikada sorgu | 15 | `Mcp:QueriesPerContextPerMinute` |
| Sunucu genelinde dakikada açılan bağlam | 120 | `Mcp:GlobalOpensPerMinute` |
| Sunucu genelinde dakikada sorgu | 600 | `Mcp:GlobalQueriesPerMinute` |
| Sunucu genelinde açık bağlam | 500 | `Mcp:MaxContexts` |
| Adres başına dakikada `/mcp` isteği (güvenlik ağı) | 3000 | `Mcp:RequestsPerAddressPerMinute` |

MCP oturumu `Mcp-Session-Id` başlığıdır. 2026-07-28 ve sonraki protokol sürümlerini kullanan istemcilerde MCP oturumu
yoktur (o sürüm oturumları kaldırdı); onlar için birim, her sohbetin açtığı bağlamdır ve sunucu genelindeki üst sınırlar
yine geçerlidir. Reddedilen çağrı `agent.rate` (üst sınırda `agent.busy`) döner ve kotadan düşmez. Bir entegrasyon testi,
aynı adresten gelen iki MCP oturumunun birbirinin kotasını tüketmediğini gösterir.

## Origin

`Origin` başlığı olmayan istek kabul edilir (claude.ai bağlayıcıları gibi sunucudan sunucuya çağrılar ve masaüstü
istemcileri). `Origin` başlığı olan istek `Mcp:AllowedOrigins` listesinde olmalıdır (varsayılan `https://claude.ai`,
`https://claude.com`); değilse 403 alır. Böylece bir web sayfası araçları ziyaretçinin tarayıcısından kullanamaz.

## Kullanım sayıları

Bağlam açılması, istemcinin türü ve her sorgunun sonucu gün bazında anonim olarak sayılır; bkz.
[operations.md](operations.md#usage-counts) (İngilizce). Bir kişiyi ya da sohbeti tanıtan hiçbir şey tutulmaz.

## Ayarlar

Sınırların yanında: `Mcp:Enabled` (false, `/mcp` adresini kaldırır ve yeni kod üretimini reddeder), `Mcp:ContextLifetime`
(varsayılan 24 saat), `Mcp:PublicBaseUrl` (izleme bağlantılarında kullanılan adres; boşsa isteğin geldiği adres).

## Elle denemek

```bash
curl -s -X POST http://localhost:8080/mcp \
  -H 'Content-Type: application/json' -H 'Accept: application/json, text/event-stream' \
  -H 'MCP-Protocol-Version: 2025-11-25' \
  --data '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{},"clientInfo":{"name":"curl","version":"1"}}}'
```

Yanıt `Mcp-Session-Id` taşır; onu `notifications/initialized`, `tools/list` ve `tools/call` isteklerinde gönder.

## Kodda nerede

| Kısım | Yer |
|---|---|
| Taşıma katmanı olmadan araçlar, sınırlar, bağlamlar, canlı akış | `src/TablesToMeaning.Application/Agent` |
| Örnek dünyaları, bağlantı kodları | `src/TablesToMeaning.Infrastructure/Sessions/SampleAgentWorlds.cs`, `FileAgentConnectionStore.cs` |
| MCP uç noktası, araç açıklamaları, Origin denetimi | `src/TablesToMeaning.Api/Mcp` |
| Kodlar, canlı cevaplar, izleme sayfası API'si | `src/TablesToMeaning.Api/Endpoints/AgentEndpoints.cs` |
| Asistan kutusu, tanıtım sayfası, izleme sayfası ve örnek | `web/src/components/AssistantPanel.tsx`, `LandingPage.tsx`, `WatchView.tsx` |
