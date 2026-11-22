# Faz 10 — Ticaret mekaniği (istek 8)

## Amaç
Oyuncu kaynaklarını pazarda alıp satabilsin, ticaret kolonilerine kervan göndererek fiyat farkından para kazansın, köylerle alışveriş yapsın. Ticaret ekonomiyi tamamlasın ama savaşın yerini almasın. Bloklar ticareti farklı yaşasın.

## Neden bu sırada
Para birimi (7), köyler ve koloniler (9), bloklara özgü binalar (8: Demiryolu Deposu, Borsa, Liman) hazır.

## Tasarım
**Katmanlar**
1. **Pazar (Borsa / Pazar Meydanı):** kaynak A → kaynak B takası. Fiyat arz-talebe göre oynar (basit, sınırlı, zamanla dengeye döner). Doğu: **planlı kur** (sabit oranlar, komisyon yok, ama günlük kota); Batı: **dalgalı serbest piyasa** (kota yok, fiyat oynak, düşük komisyon).
2. **Ticaret yolları:** Koloniler (faz 9) kendi fiyat listesi ve stoğuyla nötr ortak. Oyuncu depo/liman binasından **kervan** (Doğu: kamyon ve demiryolu istasyonları üzerinden tren; Batı: konvoy) gönderir: yük (kaynak, miktar) → koloniye → geri; kâr = fiyat farkı × yük × mesafe katsayısı. Kervanlar yolda **saldırıya açık**; düşman birlikleri soyabilir (savaşla etkileşim).
3. **Köyler:** küçük ölçekli alım-satım ve haraç.
4. **Para birimi** altıncı kaynak: başlıca kullanım pazar alışverişi, köy ikna etme, bazı teknolojiler ve görev ödülleri.

**Dengesizliği önleyen ayarlar:** işlem komisyonu, koloni stoğunun azalıp yenilenmesi (aynı yolu spamlama azalan getiri), kervan maliyeti ve riski, nüfus ve bina gereksinimi. Tüm sayılar `GameData/trade.json`'da.

## Kapsam
`GameData/trade.json` (koloni türleri, pazar kur tabloları, kervan birimleri), `Sim/Trade/MarketSim` (saf), `MarketState` (NetworkBehaviour), yeni komutlar, pazar arayüzü, AI araçları ve eylemleri, bot, RAG.

## Plan
1. `trade.json` + saf `MarketSim`: deterministik fiyat modeli (taban fiyat × f(stok/talep), sınırlı, zamanla ortalamaya dönüş), koloni stok/yenilenme, kervan kâr hesabı. Birim testleri (fiyat sınırları, kâr formülü, spam düşüşü).
2. **Ağ:** `MarketState` (host yetkili) fiyatları `NetworkArray` ile çoğaltır; yeni `CommandKind`: `MarketTrade` (al/sat), `StartRoute` (kervan, koloni, yük). `CommandProcessor` doğrulaması: sahiplik, para/stok, koloniye erişim (keşfedilmiş mi), kervan kapasitesi, rota uzunluğu, nüfus.
3. **Kervan birimi:** mevcut `UnitEntity` hareketi üzerine "taşıma" durumu (rota, yük, dönüş), saldırıya uğrayınca yük kaybı; modelleri `modelgen`.
4. **Arayüz:** pazar paneli (fiyatlar ve eğilim okları, alış/satış miktarı), harita üzerinde rota çizgisi, gelir günlüğü; hepsi faz 1 yardımcılarıyla.
5. **AI:** araçlar `get_market_prices`, `get_trade_routes` (yalnızca görülen/keşfedilmiş koloniler ve kendi rotaları; fiyatlar herkese açık), plan eylemleri `TRADE` (kaynak, yön, miktar) ve `START_ROUTE`; şema veriden üretildiği için `build_contract`'ı çalıştır; `GameActionValidator` ve ön kontrol kuralları, sahte sağlayıcı, RAG ticaret kuralları, değerlendirme sorusu ("kömür satmalı mıyım?", "hangi koloniye göndermeliyim?").
6. **Bot:** fazla kaynağı pazarda sat, Normal ve Zor'da bir kervan yolu işlet.
7. Dokümanlar: ticaret kuralları, AI araç tablosu güncellemesi (`docs/mcp-tools.md`).

## Kabul kriterleri
- Pazarda al-sat çalışıyor; fiyat testleri ve komisyon yeşil; aynı işlem spam'i kârsızlaşıyor.
- Kervan koloniye gidip dönüyor, kâr ekleniyor; yolda saldırıya uğrarsa yük kaybı.
- AI ticaret sorularını araçlarla yanıtlıyor; `TRADE` planı onay ve doğrulamadan geçiyor; geçersiz ticaret planı reddediliyor (test).
- Bot ticaret yapıyor.

## Riskler
- En büyük risk denge: ticaret kazandıran tek strateji olmamalı; parametreler veriden, `simtests` ile makul aralıklar.
- Kervan yol bulması uzun mesafede maliyetli: faz 9'daki yol bulma ölçeklemesine bağlı.

## Oynama kontrol listesi
Pazarda kaynak sat/al, fiyatın değiştiğini izle; kolonide kervan işlet; kervanı düşmanla kes; AI'a ticaret soruları sor ve planı onayla; bir ticaret planını boşken (para yok) onaylayıp validator reddini gör.

## PROMPT
```text
Zvezda reposunda (https://github.com/baturdincer/Zvezda) çalışıyorsun. Önce docs/roadmap/00-ortak-kurallar.md ve docs/roadmap/10-ticaret.md dosyalarını oku ve uygula. Dalın: phase-10-ticaret. Faz 1, 3, 7, 8 ve 9 tamamlanmış olmalı.

Görev: ticaret mekaniğini ekle. (1) GameData/trade.json (koloni türleri, pazar kur tabloları, kervan birimleri) ve saf Sim/Trade/MarketSim: arz-talebe göre sınırlı ve ortalamaya dönen deterministik fiyat, koloni stok ve yenilenmesi, kervan kâr formülü, azalan getiri (aynı yolu spamlamayı kârsızlaştır). Doğu planlı sabit kur ve günlük kota, Batı dalgalı serbest piyasa ve düşük komisyon. (2) MarketState (host yetkili, NetworkArray fiyatlar), yeni komutlar MarketTrade ve StartRoute, CommandProcessor doğrulaması (sahiplik, stok/para, koloni keşfedilmiş mi, kapasite, nüfus). (3) Kervan: UnitEntity üzerine taşıma durumu, yolda saldırıya açık (yük kaybı); modeller tools/modelgen. (4) Arayüz: pazar paneli (fiyat ve eğilim), rota çizgisi, gelir günlüğü (faz 1 yardımcılarıyla). (5) AI: get_market_prices ve get_trade_routes araçları (yalnızca keşfedilmiş koloniler, kendi rotaları), plan eylemleri TRADE ve START_ROUTE (python -m agent.build_contract), GameActionValidator ve ön kontrol, sahte sağlayıcı, RAG ticaret kuralları, değerlendirme sorusu. (6) Bot: fazlalığı pazarda sat, Normal/Zor'da bir kervan yolu işlet.

simtests: fiyat sınırları, kâr formülü, spam düşüşü, komisyon. Güvenlik değişmezlerini koru (süzme, kimlik argümansız araç, onay + doğrulama). Rapor: yapılanlar, doğrulanmayanlar, Unity'de bana düşen adımlar.
```
