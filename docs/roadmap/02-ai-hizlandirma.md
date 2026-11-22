# Faz 2 — AI akışını hızlandırma (istek 1)

> **Durum: uygulandı** (dal `phase-02-ai-hizlandirma`). Ölçümler: docs/ai-performance.md, kullanıcı kontrol listesi: docs/playtest/02-ai.md.

## Amaç
Soru sorulunca ilk görsel geri bildirim yarım saniyenin altında; bileşik bir soruda cevap ve plan için hedef medyan yaklaşık 6 saniye, yalnızca bilgi sorusunda yaklaşık 3 saniye. (Hedefler; ölçüme göre güncellenir.)

## Neden ikinci
Python tarafı Unity'den bağımsız olduğu için Unity fazlarıyla paralel yürüyebilir. Sonraki bütün fazların AI testleri hızlanır. Kalıcı MCP süreci, eşzamanlı lobiler (faz 6) için de ön koşul.

## Ölçülen durum
- Çevrimdışı sağlayıcıyla (LLM yok) bir soru **~0,95 s**: araç çağrıları 5-10 ms, geri kalan her soruda MCP sürecinin yeniden başlaması (Python içe aktarma, indeks yükleme).
- Ekran görüntündeki gerçek çalışma: **13,8 s, 4 adım, 5 çağrı, 9,5k+0,3k token** (gpt-4.1-mini): adım 1 üç okuma, adım 2 `estimate_plan_cost`, adım 3 `submit_action_plan`, adım 4 nihai cevap. Süre ağırlıkla art arda gelen model turları (adım başına ~3 s).
- `openai_compat_provider` her çağrıda `httpx.post` ile yeni bağlantı açıyor (her adımda TLS el sıkışması).

## Plan (etkisine göre)
1. **Ölçüm önce.** `AgentResult`'a zaman dökümü: `spawn_ms`, adım başına `llm_ms`, `tool_ms`, toplam. Değerlendirme özetine "zaman dağılımı" tablosu. Sahte sağlayıcıyla sabit yük, gerçek sağlayıcıyla (anahtar varsa) taban çizgi; yoksa ölçümü kullanıcının tek komutla alacağı hale getir.
2. **Kalıcı MCP süreci** (`SessionServerPool`). Bir süreç = bir oturum (kimlik bağlaması aynen korunur); ilk soruda ya da `/session/start` sırasında arka planda açılır, boşta 5 dk kalırsa kapanır, azami N süreç (ör. 16), ölürse yeniden başlar, gateway kapanırken temiz kapanır. **Tuzak:** `ZVEZDA_REQUEST_ID` şu an süreç açılırken ortam değişkeniyle veriliyor ve `submit_action_plan` önerileri bu kimlikle saklıyor. Süreç yeniden kullanılınca istek kimliği her çağrıda **depodan** okunmalı (gateway, soru başında oturum için "geçerli istek"i yazar); modelin bunu belirleyememesi güvenlik gereği.
3. **Model turu sayısını azalt.** (a) `submit_action_plan(plan, message)` **sonlandırıcı araç** olur: plan kabul edilince döngü biter, `answer` = `message`; ayrı bir "nihai cevap" turu yok. Plan gerekmeyen sorular metin cevabıyla biter. (b) `submit_action_plan` zaten ön kontrol ve maliyet döndürüyor: `estimate_plan_cost` çağrısı isteğe bağlı olur (istem + araç açıklaması). (c) İstemde "bağımsız araçları aynı turda çağır". Hedef: bileşik soruda 2 model turu. Güvenlik ve şema denetimleri aynen kalır.
4. **Akış (streaming) ve canlı ilerleme.** Gateway'de `/commander/ask/stream` (NDJSON ya da SSE): `step`, `tool_call` (ad, durum, ms), `plan`, `answer_delta`, `done`. Sağlayıcılar akışlı: OpenAI `stream: true` (tool_calls delta birleştirme), Claude `messages.stream`. Unity: `UnityWebRequest` + `DownloadHandlerScript` ile satır ayrıştırma; panel araç günlüğünü canlı doldurur, cevap yazılırken görünür; **İPTAL** düğmesi (istemci keser, sunucu işi bırakır). Eski `/commander/ask` uyumluluk için kalır.
5. **Kalıcı HTTP bağlantısı.** OpenAI sağlayıcısında tek `httpx.Client` (keep-alive). Anthropic istemcisi zaten kalıcı.
6. **Token diyeti.** Araç açıklamalarını ve sistem istemini kısalt; araç sonuçlarında boş/null alanları at; listeleri sınırla; önek kararlı kalsın (önbellek: OpenAI otomatik, Claude için `cache_control`). Önce/sonra token sayısı ölç.
7. **Isınma.** Oyun açılışında gateway zaten başlıyor; `/session/start` MCP sürecini ve RAG dizinini de ısıtsın.
8. Testler: sahte akışlı sunucuyla sağlayıcı testleri; havuz testleri (yeniden kullanım, TTL, ölen süreç, oturum izolasyonu, istek kimliği sızmıyor); sonlandırıcı araç testi; mevcut 71 test yeşil.

## Kabul kriterleri
- Aynı sahte yükte sabit gecikme (süreç açma) ≥ %80 düşer; zaman dökümü raporda.
- Bileşik soruda model turu 4 → 2; tüm eski güvenlik testleri yeşil (istek kimliği, oturum izolasyonu, kimlik argümanı reddi).
- Unity panelinde ilk geri bildirim < 0,5 s (ağ dışı); araç günlüğü canlı akıyor.

## Riskler
- Akışlı araç çağrısı delta birleştirme sağlayıcıya özgü; her biri için ayrı test. Windows'ta `UnityWebRequest` ile parça parça okuma `DownloadHandlerScript` gerektirir (Unity'de denenmedi olarak raporla).
- Sonlandırıcı araç, modelin hiçbir zaman "açıklama yapmadan plan" göndermesine izin vermemeli: `message` zorunlu.

## PROMPT
```text
Zvezda reposunda (https://github.com/baturdincer/Zvezda) çalışıyorsun. Önce docs/roadmap/00-ortak-kurallar.md ve docs/roadmap/02-ai-hizlandirma.md dosyalarını oku ve uygula. Dalın: phase-02-ai-hizlandirma. Yalnızca ai/, evaluation/ ve Unity'de AI paneliyle gateway istemcisi dosyalarına dokun.

Görev: AI komutanın akışını hızlandır, sırayla ve ÖNCE ÖLÇEREK. (1) AgentResult'a spawn/llm/tool zaman dökümü ve değerlendirme özetine tablo ekle; önce taban çizgiyi kaydet. (2) MCP sunucusunu her soruda yeniden başlatmak yerine oturum başına kalıcı süreç havuzu yap (SessionServerPool: boşta TTL, azami süreç sayısı, ölen süreci yeniden başlatma, temiz kapanış). Kimlik bağlaması aynı kalmalı: bir süreç = bir oturum. DİKKAT: ZVEZDA_REQUEST_ID şu an ortam değişkeni; süreç yeniden kullanılınca istek kimliği her araç çağrısında depodan okunmalı ve modelin etkileyebileceği bir argüman olmamalı. (3) Model turlarını azalt: submit_action_plan(plan, message) sonlandırıcı araç olsun (kabul edilince döngü biter, cevap = message), estimate_plan_cost isteğe bağlı kalsın, istem bağımsız araçların aynı turda çağrılmasını söylesin. (4) Akış: /commander/ask/stream (canlı araç günlüğü + cevap parçaları), OpenAI ve Claude sağlayıcılarında streaming, Unity panelinde canlı gösterim ve İPTAL. (5) OpenAI sağlayıcıda kalıcı httpx.Client. (6) Token diyeti (kısa araç açıklamaları, boş alanları at, kararlı önek). (7) /session/start MCP sürecini ve RAG dizinini ısıtsın.

Güvenlik testlerinin hepsi (oturum izolasyonu, kimlik argümanı reddi, plan şeması, prompt injection) yeşil kalmalı; havuz için yeni testler yaz. Hedef: sabit gecikme >=%80 düşsün, bileşik soruda 2 model turu, ilk görsel geri bildirim <0,5 s. Ölçümleri raporla; gerçek LLM ile ölçemediysen kullanıcının tek komutla alacağı betiği ver. Rapor: ölçümler, doğrulanmayanlar (Unity tarafı), benden beklenenler.
```
