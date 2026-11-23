# Faz 4 — Doğu ve Batı blokları (istek 3)

> **Durum: uygulandı** (dal `phase-04-bloklar`, Unity'de denenmedi). Ayrıntı: docs/game-data.md (Bloklar), kullanıcı kontrol listesi: docs/playtest/04-bloklar.md.

## Amaç
Takımlar "Kırmızı / Mavi" değil **Doğu Bloğu / Batı Bloğu**. Her oyuncu maça başlarken bir blok seçer; blok kimliği (ad, renkler, amblem, başlangıç, arayüz teması) veriden gelir. Bu faz bloğa özgü *içeriği* (birim, bina) getirmez; onu faz 8 yapar. Burada çerçeve ve görsel kimlik kuruluyor.

## Neden bu sırada
Faz 3'ün veri çerçevesi hazır. Bot (5), lobi (6), içerik (8) ve görev ağaçları (11) "oyuncunun bloğu" kavramına ihtiyaç duyuyor.

## Kapsam
`GameData/factions.json` (yeni), `PlayerAgent`, `Visuals`, `WorldSpawner`, `GameUI`, `AiCommanderPanel`, `ZvezdaNetwork`, `tools/modelgen`, AI istemi ve RAG, dokümanlar.

## Plan
1. **`factions.json`**: `east` ("Eastern Bloc", kısa "EAST", sıfat "Eastern"), `west` ("Western Bloc", "WEST"). Alanlar: palet (birincil, ikincil, vurgu), amblem, başkent bina kimliği, işçi birim kimliği, başlangıç birlikleri/binaları, kısa tanıtım ve oynanış özeti. Şimdilik ikisi de mevcut içeriği kullanır; Doğu = bugünkü Sovyet içeriği, Batı = adları ve renkleri farklı yer tutucu yansıma (faz 8'de gerçek içerik).
2. **Ağ:** `PlayerAgent.FactionIndex` (Networked). Seçim akışı: oyuncu bloğunu kendi seçer, ev sahibi ikisinin seçimini maç başlamadan önce görür. Fusion'da bağlanırken seçimi iletmenin yolu SDK'da doğrulanacak (`ConnectionToken` ya da bağlandıktan sonra RPC); en basit güvenli çözüm: `PlayerAgent` varsayılanla doğar, `RPC_ChooseFaction` maç başlamadan çalışır ve ev sahibi ikisi de "hazır" olunca başlatır.
3. **Görsel kimlik:** `Visuals.TeamColor/TeamName` blok paletine bağlanır; aynı blok karşılaşırsa ikinci oyuncu alternatif palet. `tools/modelgen` palet parametresi alır, `{model}_{blok}.bytes` üretir (şimdilik yeniden renklendirme; gerçek farklı modeller faz 8). Arayüz teması: başlık bandı rengi, amblem, lobi başlığı.
4. **Metinler:** "Red/Blue Collective" ifadelerinin hepsi kalkar (arayüz, sonuç ekranı, loglar, dokümanlar, değerlendirme sorguları). Bunu yakalayan bir test (grep).
5. **Doğma:** `WorldSpawner` başkent bina, işçi, başlangıç birliği için `factions.json`'u kullanır.
6. **AI:** anlık görüntüye yalnızca **kendi blok kimliği** girer (rakibin bloğu görülmedikçe bilinmez: kural). Sistem istemi "Doğu Bloğu'nun planlama danışmanısın" gibi bloğa göre kurulur; RAG parçalarına `faction` alanı eklenir (ortak içerik "any"), arama oyuncunun bloğuna ve ortak içeriğe göre süzülür.
7. Menüde minimum arayüz: HOST/JOIN yanında blok seçici (tam lobi faz 6).

## Kabul kriterleri
- Oyunda "Red/Blue" yok (test). Üst çubukta blok adı ve amblemi; sonuç ekranı blok adıyla.
- Aynı blok karşı karşıya gelebiliyor ve renkler ayırt edilebiliyor.
- İki oyuncu farklı blok seçince her biri kendi paletini ve başlığını görüyor; AI cevapları blok adını kullanıyor.
- AI anlık görüntüsünde rakip blok bilgisi gizli kalıyor (test).

## Riskler
- Seçimi bağlanırken iletme yöntemi SDK'ya bağlı; varsayma, stub ve doküman güncelle.
- Model yeniden renklendirme şimdilik yer tutucu; kullanıcıya açıkça söyle.

## Oynama kontrol listesi
İki pencere: biri Doğu biri Batı; renkler ve adlar doğru mu; aynı blok iki pencere; AI paneli blok adını kullanıyor mu.

## PROMPT
```text
Zvezda reposunda (https://github.com/baturdincer/Zvezda) çalışıyorsun. Önce docs/roadmap/00-ortak-kurallar.md ve docs/roadmap/04-bloklar.md dosyalarını oku ve uygula. Dalın: phase-04-bloklar. Faz 3 (veri odaklı temel) tamamlanmış olmalı; değilse dur ve söyle.

Görev: takımları "Kırmızı/Mavi" yerine Doğu Bloğu ve Batı Bloğu yap. GameData/factions.json (ad, kısa ad, palet, amblem, başkent bina, işçi, başlangıç, tanıtım), PlayerAgent.FactionIndex (Networked) ve maçtan önce seçim akışı (RPC_ChooseFaction; Fusion'da bağlanırken iletme yolunu SDK'da doğrulayamazsan varsayma, raporla), Visuals'ın blok paletini kullanması (aynı blok karşılaşırsa alternatif palet), tools/modelgen'in palet parametresi ve {model}_{blok}.bytes çıktısı (şimdilik yeniden renklendirme), WorldSpawner'ın başlangıcı faction verisinden kurması, tüm 'Red/Blue Collective' metinlerinin kaldırılması (grep testi), arayüz teması (başlık bandı, amblem). AI: anlık görüntüye yalnızca kendi blok kimliği girsin (rakibin bloğu görülmeden bilinmesin, test yaz), sistem istemi bloğa göre kurulsun, RAG parçalarına faction alanı ekle ve aramayı oyuncunun bloğuna göre süz. Bu faz bloğa özgü birim/bina eklemez (faz 8).

Rapor: yapılanlar, doğrulanmayanlar, benden beklenen Unity adımları.
```
