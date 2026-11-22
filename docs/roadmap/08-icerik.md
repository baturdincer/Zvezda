# Faz 8 — Bloklara özgü bina, birlik ve tasarımlar (istek 4 ve 10)

## Amaç
Her bloğun kendine özgü bina ve birlik sınıfları, farklı üretim yapısı ve farklı görsel dili olur. Toplam çeşitlilik bugünkü 6 birim / 4 bina'dan belirgin biçimde artar. Hedef (ayarlanabilir): blok başına ≥ 10 birim ve ≥ 10 bina, bunların yarısından fazlası bloğa özgü.

## Neden bu sırada
Çerçeve (faz 3-4) ve altı kaynak (faz 7) hazır. Görev ağaçları (11) ve ticaret (10) bu içeriğe bağlanacak. XL olduğu için **önce tasarım belgesi onaylanır**, sonra uygulanır.

## Tasarım ilkeleri
- **Asimetri:** Doğu: planlı ekonomi, ucuz ve kalabalık ordu, demiryolu lojistiği, tek geniş üretim binası, ağır zırh ve topçu. Batı: serbest piyasa, pahalı ve kaliteli birlikler, ticaret geliri, onarım ve iyileştirme, ayrı üretim binaları, esnek hareket.
- **Karşı sistem:** zırh sınıfları (piyade, anti-tank piyade, hafif araç, orta tank, ağır tank, topçu, bina) ve çarpan matrisi tek tabloda; her birimin en az bir güçlü ve bir zayıf olduğu sınıf var.
- **Yeni mekanikler tek tek, küçük:** onarım, iyileştirme, destek aurası, ele geçirme, yıkım. Hepsi yeni `CommandKind` ve host doğrulaması; AI eylem türlerini şimdilik değiştirme (şema veriden üretiliyor).

## Başlangıç önerisi (onayına sunuluyor — faz başında `docs/design/rosters.md`'ye çevrilir)

**Doğu Bloğu** — birimler: Trudovik (işçi), Kızıl Muhafız (piyade), Bronebóyshchik (anti-tank), **İstihkâmcı (Sapper)** (onarım + yıkım, binalara bonus), **Komiser** (yakındaki birliklere hasar/moral aurası), T-34 (orta tank), **SU-100** (tank avcısı, yüksek menzil, dönmeyen taret), **IS-2** (ağır tank, Beş Yıllık Plan sonrası), Katyuşa (roket topçusu), Keşif Motosikleti. Binalar: Meclis (merkez), Kommunalka (konut), **Kolektif Çiftlik** (tahıl), Ağır Fabrika (tüm araçlar), **Askerlik Şubesi** (piyade), Tasarım Bürosu (teknoloji), **Demiryolu Deposu** (depo + ticaret trenleri), **Parti Komitesi** (görev ağacı merkezi, vergi), **Radyo Kulesi** (görüş), **Tahkim Edilmiş Top Mevzii** (savunma).

**Batı Bloğu** — birimler: İşçi (Laborer), GI Tüfekçisi, Bazuka Timi (anti-tank), **Mühendis** (onarım, ele geçirme), **Sıhhiyeci** (iyileştirme), M4 Sherman (orta tank), **M18 Hellcat** (hızlı tank avcısı), **M26 Pershing** (ağır tank), M7 Priest (topçu), **Jip** (keşif). Binalar: Belediye/Capitol (merkez), Banliyö Konutu (konut), Çiftlik (tahıl), **Motor Havuzu** (araçlar), **Kışla** (piyade), Araştırma Laboratuvarı (teknoloji), **Borsa** (ticaret ve para birimi geliri), **Ticaret Limanı/İstasyonu** (kolonilere konvoy), **Basın Ofisi/Kongre** (görev ağacı merkezi), **Radar İstasyonu** (görüş), **Sığınak** (savunma).

## Alt fazlar

**8a — Tasarım kapısı ve ortak sistemler**
1. `docs/design/rosters.md`: yukarıdaki öneriyi tabloya çevir (maliyet 6 kaynakta, can, hasar, menzil, hız, nüfus, rol, zırh sınıfı, güçlü/zayıf, hangi binadan, hangi teknoloji). Karşı matrisi. **Kullanıcı onayı gelmeden uygulamaya geçme.**
2. Ortak mekanikler: `Repair`, `Heal`, `Aura`, `Capture`, `Demolish` komutları; `CommandProcessor` doğrulaması, saf mantık `simtests` ile.
3. Birimlerin ve binaların blok bazlı gösterimi: inşa menüsü ve üretim düğmeleri oyuncunun bloğuna göre filtrelenir (faz 1'in kaydırma/ızgara yardımcılarıyla).

**8b — Doğu içeriği:** JSON verisi, `tools/modelgen` modelleri (brütalist beton, zeytin yeşili, kırmızı vurgular), önizleme sayfası, RAG parçaları, bot yapı sırası (faz 5), sahte sağlayıcı rolleri, değerlendirme soruları.

**8c — Batı içeriği:** aynısı; görsel dil: açık renkli sıva ve cam, lacivert-haki-beyaz, düzgün çizgiler.

## Kabul kriterleri
- Onaylı roster tablosu ile JSON birebir aynı (otomatik test).
- Her blok ≥ 10 birim, ≥ 10 bina; zırh karşı matrisi tutarlı; `validate_gamedata` yeşil.
- Her yeni modelin `preview.png`'de görünür ve normal yönlü (mevcut model testi).
- Bot (faz 5) her iki blokta rollerden yola çıkıp ordu kuruyor (`simtests` ve yapı sırası dosyaları).
- AI şeması, RAG, değerlendirme seti yeni içeriği kapsıyor; 71+ test yeşil.

## Riskler
- Kapsam büyük: alt fazlar ayrı oturumlar ve ayrı dallar (`phase-08a-…`).
- Denge, oynayarak oturur; faz 12'de bot-bot oyunlarıyla istatistik toplanır.
- Modeller yine primitif tabanlı düşük poligon; daha gerçekçi model gerekirse dış varlık paketi gerekir.

## Oynama kontrol listesi
Her blokla bir maç: tüm binaları kur, tüm birimleri üret; onarım/iyileştirme/aura/ele geçirme çalışıyor mu; karşı birimler beklenen sonucu veriyor mu; arayüz tüm düğmeleri taşmadan gösteriyor mu.

## PROMPT — 8a (tasarım kapısı)
```text
Zvezda reposunda (https://github.com/baturdincer/Zvezda) çalışıyorsun. Önce docs/roadmap/00-ortak-kurallar.md ve docs/roadmap/08-icerik.md dosyalarını oku. Dalın: phase-08a-roster-tasarimi. Faz 3, 4, 7 tamamlanmış olmalı.

Görev: SADECE tasarım ve ortak sistemler; içerik üretme. (1) docs/design/rosters.md: iki blok için (Doğu: planlı ekonomi, ucuz ve kalabalık, demiryolu lojistiği; Batı: serbest piyasa, pahalı ve kaliteli, ticaret, onarım/iyileştirme) en az 10 birim ve 10 bina; maliyet (6 kaynak), can, hasar, menzil, hız, nüfus, rol, zırh sınıfı, güçlü/zayıf olduğu sınıflar, üretildiği bina, gereken teknoloji; zırh sınıfı karşı çarpan matrisi; her bloğun ayırt edici mekaniği. docs/roadmap/08-icerik.md'deki öneri listesini başlangıç al, dengeyi gerekçelendir. (2) Ortak mekanikleri uygula: Repair, Heal, Aura, Capture, Demolish komutları, CommandProcessor doğrulaması ve saf mantık testleri (simtests). (3) İnşa menüsü ve üretim düğmelerinin oyuncunun bloğuna göre süzülmesi (kaydırma/ızgara yardımcılarıyla).

Tabloyu bitirince DUR ve kullanıcıdan onay iste; onaydan önce JSON/model üretme. Rapor: tasarım tablosunun özeti, açık sorular, yapılan sistemler, doğrulanmayanlar.
```

## PROMPT — 8b / 8c (blok içeriği; <BLOK> yerine east veya west yaz)
```text
Zvezda reposunda (https://github.com/baturdincer/Zvezda) çalışıyorsun. Önce docs/roadmap/00-ortak-kurallar.md, docs/roadmap/08-icerik.md ve onaylanmış docs/design/rosters.md dosyalarını oku. Dalın: phase-08<b|c>-<BLOK>-icerik. Faz 8a tamamlanmış ve rosters.md onaylı olmalı; değilse dur ve söyle.

Görev: <BLOK> bloğunun içeriğini rosters.md'ye BİREBİR uygula. (1) GameData JSON'ları (birim, bina, teknoloji; roller, etiketler, zırh sınıfları, karşı çarpanlar). (2) tools/modelgen: her yeni birim ve bina için bloğun görsel diliyle ayırt edilebilir silüette düşük poligon model (Doğu: brütalist beton, zeytin yeşili, kırmızı; Batı: açık sıva ve cam, lacivert-haki-beyaz), önizleme sayfası, normal yönü testi. (3) RAG bilgi tabanı (veriden üretilen parçalar + stratejik notlar), AI sözleşmesini yeniden üret (python -m agent.build_contract), sahte sağlayıcı rolleri, değerlendirme setine en az 4 yeni soru. (4) Bot yapı sırası ve ordu bileşimi (GameData/bots/<BLOK>_*.json). (5) Arayüz: yeni düğmeler taşmadan görünsün.

Otomatik test: JSON roster tablosuyla uyumlu, validate_gamedata yeşil, bot her rolle ordu kuruyor. Rapor: yapılanlar, doğrulanmayanlar, Unity'de bana düşen adımlar.
```
