# Faz 5 — Tek oyunculu mod ve bot (istek 2)

> **Durum: uygulandı** (dal `phase-05-tek-oyunculu`, Unity'de denenmedi; `GameMode.Single` SDK'da doğrulanmadı). Ayrıntı: docs/game-data.md (bot), kullanıcı kontrol listesi: docs/playtest/05-tek-oyunculu.md.

## Amaç
İnternet ve ikinci pencere olmadan, bilgisayara karşı oynanabilir bir maç: ana menü, blok ve zorluk seçimi, adil oynayan bir bot, zafer/yenilgi ve menüye dönüş. AI komutan tek oyunculuda da çalışır.

## Neden bu sırada
Faz 4 blok kavramını getirdi, faz 3 roller ve saf test altyapısını. Bot rol tabanlı yazılırsa faz 7-11'in içeriği botu bozmaz. Ana menü kabuğu burada kuruluyor; lobi (faz 6) oraya oturacak. Tek başına oynayabilmek sonraki bütün fazların elle test edilmesini de kolaylaştırır.

## Tasarım
- **Mod:** Fusion `GameMode.Single` (ağ ve Photon gerektirmeden aynı host-yetkili kod yolu; SDK'da doğrulanacak). Bot için `PlayerAgent` girdi yetkisi olmadan doğar; botun komutları `CommandProcessor.Execute`'e doğrudan gider (RPC yok, ama **aynı doğrulama**).
- **Adalet:** bot haritayı bilmez. Bildiği her şey `World.IsVisibleTo(botIndex, konum)` ile kendi birimlerinin gördükleri. Hile çarpanı yok (isteğe bağlı "el kolaylığı" ayarı varsayılan kapalı).
- **Karar çekirdeği saf C#** (`Sim/Bot/*`), `IWorldView` arayüzü üzerinden çalışır → `simtests`'te sahte dünyayla test edilir.
- **Veri odaklı kişilik:** `GameData/bots/{blok}_{zorluk}.json`: işçi hedefleri (kaynak başına), yapı sırası (rollerle: housing, production, tech), ordu bileşimi (rol oranları), saldırı eşiği/zamanı, savunma/çekilme kuralları, keşif.

## Plan
1. **Ana menü** (faz 1'in ölçekleme yardımcılarıyla): Tek Oyunculu / Çok Oyunculu / Çıkış. Tek oyunculu ekranı: blok, rakip blok, zorluk (Kolay/Normal/Zor), harita tohumu.
2. **Başlatma:** `ZvezdaNetwork.StartSingle(...)`: Single modu, insan oyuncu + bot oyuncu doğar; ağ gerektirmez.
3. **Bot modülleri:** `EconomyManager` (kaynak başına işçi hedefi, boşta işçileri ata, depo yakınlığı), `BuildManager` (konut nüfus sınırına yaklaşınca, üretim ve teknoloji binaları; yer seçimi `GridMap.FindBuildSpot`), `ProductionManager` (görülen düşmanın zırh sınıfına göre karşı birlik; rol oranları), `ResearchManager`, `MilitaryManager` (toplanma noktası, savunma, eşik dolunca saldırı dalgası, kayıp oranı yüksekse çekilme), `Scouting` (keşif birimi bölgeleri gezer).
4. **İnsansı hız:** karar aralığı 0,5-1 sn, zorluğa göre saniyede azami komut sayısı. Zor: hızlı açılış, karşı birlik seçimi, taciz.
5. **Tek oyuncu deneyimi:** teslim ol düğmesi, bitince menüye dön, AI komutan açık (bot LLM kullanmaz).
6. **Testler:** `simtests`: "nüfus sınırına 2 kala konut", "boşta işçiyi en az stoklu kaynağa ata", "eşik dolunca saldır", "kayıp oranı yüksekse çekil", "görmediği düşmanı bilmiyor". Ayrıca bot kararlarının her zaman `GameRules` doğrulamasından geçtiğini gösteren test.

## Kabul kriterleri
- Normal bot: ~3 dk'da ≥ 12 işçi, ilk üretim binası, ~6-9 dk'da 15-20 birimle saldırı; boşta durmuyor.
- Bot haritayı görmüyor (testle kanıt).
- Tek oyuncuda zafer ve yenilgi ekranları çalışıyor, menüye dönülüyor.
- `dotnet test` ve `dotnet build` yeşil.

## Riskler
- `GameMode.Single`, gerçek SDK'da beklenen gibi çalışmayabilir (Photon bağlantısı vs.). Unity'de denenmedi olarak raporla; yedek: yerel Host modu.
- Bot performansı (birim sayısı arttıkça `World.Units` taramaları): karar döngüsü düşük sıklıkta, taramalar önbellekli.
- Duraklatma: Fusion simülasyonunu durdurmak SDK'ya bağlı; bu fazın kapsamına alma.

## Oynama kontrol listesi
Menüden tek oyunculu başlat; botun işçi ve yapı kurduğunu, savunduğunu, saldırdığını izle; Kolay/Normal/Zor farkını hisset; AI komutana soru sor; kaybet ve kazan; menüye dön ve yeni maç başlat.

## PROMPT
```text
Zvezda reposunda (https://github.com/baturdincer/Zvezda) çalışıyorsun. Önce docs/roadmap/00-ortak-kurallar.md ve docs/roadmap/05-tek-oyunculu.md dosyalarını oku ve uygula. Dalın: phase-05-tek-oyunculu. Faz 1, 3 ve 4 tamamlanmış olmalı; değilse dur ve söyle.

Görev: tek oyunculu modu ve rakip botu yap. (1) Faz 1'in ölçekleme yardımcılarıyla ana menü (Tek Oyunculu / Çok Oyunculu / Çıkış) ve tek oyunculu ekranı (blok, rakip blok, zorluk, tohum). (2) Fusion GameMode.Single ile ağsız başlatma; bot PlayerAgent girdi yetkisi olmadan doğsun, komutları CommandProcessor.Execute'e doğrudan gitsin (aynı doğrulama, ayrı hile yolu yok). (3) Bot karar çekirdeği saf C# (Sim/Bot, IWorldView arayüzü) ve rol tabanlı: Economy, Build, Production (görülen düşmanın zırh sınıfına karşı birlik), Research, Military (toplanma, savunma, eşikle saldırı dalgası, çekilme), Scouting. Kişilik GameData/bots/{blok}_{zorluk}.json'dan. Bot ADİL oynamalı: bildiği her şey World.IsVisibleTo ile kendi birimlerinin gördüğü; hile çarpanı yok. İnsansı hız: karar aralığı, zorluğa göre komut sınırı. (4) Teslim ol, zafer/yenilgi, menüye dönüş; AI komutan tek oyunculuda çalışsın, bot LLM kullanmasın.

simtests'e sahte dünyayla testler yaz (konut zamanı, boşta işçi ataması, saldırı eşiği, çekilme, görmediğini bilmeme, her bot komutunun GameRules'tan geçmesi). GameMode.Single'ı SDK'da doğrulayamazsan varsayma, raporla. Rapor: yapılanlar, doğrulanmayanlar, Unity'de bana düşen adımlar.
```
