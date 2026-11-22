# Faz 9 — Büyük harita, rastgele köyler, ticaret kolonileri (istek 7)

## Amaç
Harita 96×96'dan 192×192'ye çıkar, tohumdan üretilir (her iki oyuncuda aynı), adil dağılımlı kaynaklar, rastgele köyler ve ticaret kolonileri (nötr yerleşimler) içerir.

## Neden bu sırada
Altı kaynak (7) ve bloklar (8) hazır; köyler tahıl ve para verir, koloniler ticaretin (faz 10) ayakları. Lobi (6) harita tohumunu oda ayarı olarak taşır.

## Kod gerçekleri (bu fazı belirliyor)
- `GameDatabase.Map.mapSize = 96`, `GridMap` ızgarası ve `FogOfWar` dokusu mapSize'a bağlı; 192 için 4 kat hücre (37k): kabul edilebilir.
- A* düğüm bütçesi 6000 (`GridMap.FindPath`): 192 haritada uzun yollar için yetmez → dinamik bütçe ya da bölge tabanlı kaba yol + yerel A*.
- Zemin tek bir dosyadan (`ground.bytes`) yükleniyor, 96 sabit; rastgele harita için zemin **çalışma zamanında tohumdan** üretilmeli (tüm istemcilerde aynı).
- Bölgeler 3×3 sabit kimlik (`northwest_oilfield` …); AI şeması bunları enum olarak kullanıyor (faz 3'ten sonra veriden). 192 için 5×5 bölge, adlar `zones.json`'dan.
- `MapDef.spawns` iki oyuncu için elle yazılı.

## Tasarım
- **Üreteç saf C#** (`Sim/Map`): `Generate(seed, size, players)` → bölgeler, doğma noktaları, yatak konumları, köyler, koloniler, engeller. Deterministik (kendi PRNG'si; `UnityEngine.Random` yok). Nokta simetrik adil yerleşim (mevcut yöntem), köyler ve koloniler **oyuncu başına eşit yakınlıkta**.
- **Nötr varlıklar:** `Village` (küçük yerleşim: birim satın al/haraçla ele geçir, periyodik tahıl ve para, nötr milis savunması), `TradeColony` (ticaret ortağı: sabit konum, kıyı/demiryolu durağı; ticaret faz 10'da). Her ikisi host tarafından doğan `NetworkObject`; konumlar tohumdan.
- **Engeller:** göller, kayalıklar, ormanlar; yollar kapanmamalı (bağlantı denetimi: bütün doğma noktaları ve köyler/koloniler birbirine erişilebilir).
- **Sis ve minimap:** harita boyutuna göre ölçeklenir.

## Plan
1. `zones.json` (25 bölge, adlı), `map.json` yerine `MapSettings` (boyut, tohum, köy/koloni sayısı) + üreteç. Eski 96 haritayı bir "küçük" ayarı olarak koru.
2. Zemin ve demiryolu çalışma zamanında üretilir (aynı tohum = aynı zemin); `tools/modelgen/terrain.py`'nin mantığı C#'a ya da veri olarak paylaşılır (bu karar yazılı: C# portu önerilir).
3. Nötr varlıklar: `Village`, `TradeColony` (modelleri `modelgen`: köy evleri/kilise-cami-siloslar karışık Sovyet ve Batı karışımı kırsal, liman/istasyon), varlık davranışı (köy haracı, milis).
4. Yol bulma ölçeklemesi, kamera sınırları, minimap, sis dokusu 192 için.
5. **AI:** `visible_neutrals` (görülen köy ve koloniler: tür, bölge, sahip), `get_visible_enemies` ile karışmayan yeni araç `get_known_locations`; plan eylemleri şimdilik aynı (yeni hedef bölgeler enum'da); RAG kuralları; süzme: yalnızca keşfedilmiş veya görülmüş konumlar.
6. **Bot:** köy ele geçirme ve keşif; zorluk ayarına bağlı.
7. **Testler (saf):** aynı tohum aynı harita; farklı tohum farklı; adalet (kaynak toplamları oyuncular arasında ±%5); bağlantı; çakışma yok; köyler ve koloniler doğma noktalarından asgari uzaklıkta.

## Kabul kriterleri
- Aynı tohumla iki pencerede aynı harita; farklı tohumla farklı.
- Adalet ve bağlantı testleri yeşil.
- 192 haritada 60 FPS'e yakın (Unity'de ölçülür), yol bulma uzun mesafede başarılı.
- AI yalnızca görülmüş köy/koloniyi biliyor (gizli konum sızmıyor; test).

## Riskler
- Rastgele harita adaleti oyun dengesi için kritik; test, görsel kontrol (bir `tools` betiğiyle harita önizlemesi PNG) ile desteklensin.
- İstemcilerde aynı zemin için kayan noktalı sapmalar yalnızca görseli etkiler; çarpışma ve engeller host'tan replike nesnelerle veya tamsayı ızgarayla belirlenmeli.

## Oynama kontrol listesi
Aynı tohumla iki pencere; harita aynı mı; köyü ele geçir ve haracı izle; kolonileri gör; bütün yollar geçilebilir mi; uzak mesafeye birlik gönder; FPS.

## PROMPT
```text
Zvezda reposunda (https://github.com/baturdincer/Zvezda) çalışıyorsun. Önce docs/roadmap/00-ortak-kurallar.md ve docs/roadmap/09-harita.md dosyalarını oku ve uygula. Dalın: phase-09-harita. Faz 1, 3, 7 ve 8 tamamlanmış olmalı.

Görev: haritayı 192x192'ye çıkar, tohumdan deterministik üret ve nötr yerleşimler ekle. (1) Saf C# harita üreteci (Sim/Map; kendi PRNG'si): bölgeler (5x5, zones.json), doğma noktaları, nokta simetrik adil kaynak yerleşimi, engeller (göl, kayalık, orman; bağlantı denetimi), rastgele KÖYLER (haraçla ele geçirme, periyodik tahıl ve para, nötr milis) ve TİCARET KOLONİLERİ (nötr, sabit konum, faz 10'da ticaret ortağı olacak). Köy ve koloniler oyuncular için eşit yakınlıkta. (2) Zemin ve demiryolu çalışma zamanında tohumdan üretilsin (iki istemcide aynı); Village ve TradeColony host'ta doğan NetworkObject; modelleri tools/modelgen'de yap. (3) Ölçekleme: A* bütçesi (şimdi 6000 düğüm sabit) veya bölge tabanlı yol bulma, sis dokusu, minimap, kamera sınırları. (4) AI: anlık görüntüye yalnızca görülmüş köy/koloniler (visible_neutrals), yeni araç get_known_locations, RAG kuralları; gizli konum sızmamalı (test). (5) Bot: keşif ve köy ele geçirme.

Saf testler: aynı tohum aynı harita, adalet (±%5), bağlantı, çakışma yok, asgari uzaklık. Harita önizleme PNG üreten bir tools betiği ekle. Rapor: yapılanlar, doğrulanmayanlar (FPS, çok oyunculu eşleşme), benden beklenen Unity adımları.
```
