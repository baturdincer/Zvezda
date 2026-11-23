# Faz 7 — Kaynak çeşitliliği (istek 10, kaynak kısmı)

> **Durum: uygulandı** (dal `phase-07-kaynaklar`, Unity'de denenmedi). Ayrıntı: docs/design/economy.md (üretilir), docs/game-data.md (Altı kaynak), kullanıcı kontrol listesi: docs/playtest/07-kaynaklar.md.

## Amaç
Kaynaklar 3'ten 6'ya çıkar. Her birinin farklı bir toplama yolu, farklı bir kullanım yeri ve oyunda bir anlamı olur; ekonomi daha derin ama hâlâ okunabilir kalır.

## Neden bu sırada
Faz 3 kaynakları listeye çevirdi, faz 1 arayüzü genişlemeye hazırladı. Birimler ve binalar (faz 8) altı kaynağın üzerine tasarlanacağı için kaynaklar önce kesinleşmeli; sonradan kaynak eklemek bütün maliyetleri yeniden yazmaktır.

## Önerilen kaynak listesi (onayına sunuluyor)

| Kaynak | Nasıl elde edilir | Ne için |
|---|---|---|
| Çelik | madenlerden işçiyle (mevcut) | bina, zırhlı birlik |
| Kömür | ocaklardan işçiyle (mevcut) | işçi ve piyade, enerji gerektiren binalar |
| Petrol | petrol kuyularından (mevcut) | araçlar, ileri teknoloji |
| **Tahıl** | **tarla/çiftlik binası** (sürekli üretim, işçi atanır) ve köyler | işçi ve piyade maliyeti, ordu bakımı; köylerle ticaret |
| **Nadir metaller** | seyrek ve uzak madenlerden; ticaretle | ileri zırh, roket ve teknoloji, bloğa özgü üst düzey birlikler |
| **Para birimi** (Ruble / Dolar) | doğrudan toplanmaz: **ticaret**, vergi ve köy haracı | pazar alışverişi, köyleri ikna etme, bazı teknolojiler |

Para birimi bloğa göre adlanır (Doğu: Ruble, Batı: Dolar). Ticaret faz 10'da gelir; bu fazda para birimi başlangıç stoğu, vergi binası ve köylerden (faz 9'da) gelecek; şimdilik yalnızca altyapısı ve gösterimi hazır olur.

## Kapsam
`GameData/resources.json`, `map.json` (yeni yatak türleri), `units/buildings/technologies.json` (maliyet dengesi), toplama ve depo mantığı (`UnitEntity.TickGather`, `ResourceNode`), tarla/çiftlik binası (üretim mantığı), `tools/modelgen` (yeni yatak modelleri), üst çubuk, AI sözleşmesi, RAG.

## Plan
1. `resources.json`: 3 yeni kaynak (kimlik, ad, renk, başlangıç, toplama türü: `gather` / `produce` / `trade_only`).
2. **Toplama türleri:** `gather` (yatak + işçi), `produce` (bina başına saniyelik üretim, işçi sayısına bağlı; tarla), `trade_only` (para birimi: işçi toplayamaz). Depo kuralı: yeni **Depo** binası (bloğa özgü ad faz 8'de) toplama mesafesini kısaltır.
3. **Yataklar:** tahıl tarlası (yenilenebilir, sonsuz ama yavaş), nadir metal damarı (az, uzak). `modelgen`: tarla, nadir metal yatağı modelleri; harita verisine yerleştirme (simetrik, adil; asıl büyük harita faz 9'da).
4. **Denge:** tüm birim/bina/teknoloji maliyetleri altı kaynağa göre yeniden yazılır (tek tablo: `docs/design/economy.md` — her birim hangi kaynakları kullanıyor, hiçbir birim 6'sını birden istemiyor, 10 dk'lık maçta her kaynağın akışı). Hedefler: ilk 3 dk'da çelik, kömür, tahıl; petrol 3-5. dk; nadir metal 8. dk sonrası.
5. **Arayüz:** üst çubuk altı kaynak (faz 1 sığdırma), tooltip'te gelir/dakika; seçim panelinde maliyet satırı 6 kaynaklı.
6. **AI:** anlık görüntü zaten genel (faz 3); araçlara `income_per_min` ve "kaynak darboğazı" ipucu eklenebilir (yeni araç değil, `get_player_resources` genişler); RAG parçaları yeni kaynakları anlatır; sahte sağlayıcı ve değerlendirme: 2 yeni ekonomi sorusu ("tahılım bitiyor, ne yapmalıyım?").
7. Birim testleri: kaynak akış simülasyonu (`simtests`, saf: gelir hesabı, depo etkisi), maliyet çakışması testi (hiçbir birim 6 kaynağın hepsini istemez).

## Kabul kriterleri
- Altı kaynak oyunda toplanabiliyor/üretiliyor (para birimi hariç, o faz 10'da kazanılır) ve üst çubukta sığıyor.
- Denge tablosu yazılı; saf akış testleri yeşil.
- AI yeni kaynakları biliyor (RAG kaynak kimlikleriyle), değerlendirme sorusu geçiyor.

## Riskler / kararlar
- Para birimini şimdilik "kazanılamayan" bırakmak garip olabilir: başlangıçta küçük bir stok ve vergi binası ver, ya da tamamen faz 10'a ertele (öneri: stok + vergi).
- Altı kaynak, yeni oyuncular için karmaşık olabilir: ilk dakikalarda yalnızca ilk üçü gerekli olacak şekilde tasarla.

## Oynama kontrol listesi
Tahıl çiftliği kur, işçi ata, akışı izle; nadir metale uzanan keşif; tüm kaynaklar üst çubukta okunuyor mu; bir birimin maliyeti 6 kaynaklı satıra sığıyor mu.

## PROMPT
```text
Zvezda reposunda (https://github.com/baturdincer/Zvezda) çalışıyorsun. Önce docs/roadmap/00-ortak-kurallar.md ve docs/roadmap/07-kaynaklar.md dosyalarını oku ve uygula. Dalın: phase-07-kaynaklar. Faz 1 ve 3 tamamlanmış olmalı.

Görev: kaynakları 3'ten 6'ya çıkar: mevcut çelik, kömür, petrol + tahıl (tarla/çiftlik binası ve köylerden), nadir metaller (az ve uzak madenler), para birimi (Ruble/Dolar; toplanmaz, ticaret ve vergiyle; ticaret faz 10'da). resources.json'a toplama türü ekle (gather / produce / trade_only), üretim mantığı (tarla: bina başına saniyelik üretim, işçi sayısına bağlı), depo kuralı, yeni yatak modelleri (tools/modelgen), harita verisine simetrik yerleştirme, tüm birim/bina/teknoloji maliyetlerinin altı kaynağa göre dengelenmesi (docs/design/economy.md: hiçbir birim 6 kaynağı birden istemesin, 10 dk'lık maçta akış hedefleri), üst çubuk ve maliyet satırlarının 6 kaynakla taşmadan çalışması. AI: get_player_resources gelir/dakika ve darboğaz ipucu versin, RAG yeni kaynakları anlatsın, sahte sağlayıcı ve değerlendirme setine 2 yeni ekonomi sorusu ekle. simtests: kaynak akışı ve depo etkisi, maliyet çakışması testleri.

Para birimini şimdilik nasıl kazandırdığını (başlangıç stoğu + vergi) raporla. Rapor: yapılanlar, doğrulanmayanlar, benden beklenen Unity adımları.
```
