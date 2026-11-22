# Faz 11 — Bloklara özgü görev ağaçları (istek 5)

## Yorum (onayına sunuluyor)
"Mission tree" EU4 tarzı görev ağacı olarak alındı: ön koşullu görevler ağacı, ölçülebilir başarı koşulu, ödül (kalıcı bonus, birlik/bina açma, kaynak). **Teknoloji ağacından ayrı:** teknoloji Tasarım Bürosu'nda kaynak harcayarak araştırılır; görev kaynak harcatmaz, başarı ister. Başka bir şey kastettiysen (ör. kampanya senaryo görevleri ya da araştırma ağacı) bu faz değişir; başlamadan söyle.

## Amaç
Her blok kendi görev ağacına sahip: maçın hedeflerini şekillendirsin, oynanışı farklılaştırsın, AI komutanın tavsiye edecek bir şeyi olsun.

## Neden en sonda
Görevler bina, birlik, köy ve ticaret kazanımlarına bağlı; hepsi hazır olmadan görev yazmak sürekli yeniden yazmaktır.

## Tasarım
- **Merkez:** Doğu'da **Parti Komitesi**, Batı'da **Basın Ofisi/Kongre** (faz 8'de binalar var) ağacı gösterir ve görev seçtirir.
- **Doğu: "Beş Yıllık Planlar"** — sıralı plan hedefleri, kota ve süre; zamanında bitirmek bonus, kaçırmak hafif ceza (planlı ekonomi). Dallar: Sanayi, Ordu, Kolektifleşme (tahıl/köyler), Dış Ticaret (kontrollü).
- **Batı: "Girişimler / Doktrinler"** — dallanan seçimler (ikisinden biri, birbirini dışlayan), süresiz; dallar: Ekonomi ve Borsa, Teknoloji, Hareketli Ordu, Diplomasi ve Ticaret.
- Her blokta yaklaşık 16-20 görev, 4 dal; bazı görevler birbirini dışlar.
- **Veri:** `GameData/missions/{blok}.json`: `id, ad, açıklama, requires[], exclusiveWith[], objective{type, target, count, timeLimit?}, reward{resources, unlock, modifier}`. Amaç türleri: `build`, `own`, `train`, `gather_total`, `capture_village`, `trade_profit`, `kill`, `hold_zone`, `survive`, `research`.
- **Saf motor** (`Sim/Missions/MissionEngine`): olay akışından ilerleme sayar (BuildingCompleted, UnitTrained, ResourceGathered, TradeProfit, VillageCaptured, UnitKilled…), durum makinesi (Kilitli / Mevcut / Aktif / Tamamlandı / Alındı / Başarısız / Dışlandı), deterministik.
- **Ağ:** durum ve ilerleme oyuncu başına `NetworkArray`; host değerlendirir; `ClaimMission` ve `ActivateMission` komutları `CommandProcessor` üzerinden.

## Plan
1. Görev şeması + `validate_gamedata` genişletilir: ağaç döngüsüz, her görev erişilebilir, dışlama kuralları tutarlı, ödül kimlikleri var.
2. `MissionEngine` ve olay veri yolu (`GameEvents` yerel olay günlüğünden ayrı, yetkili host olayları); birim testleri (betikli olay dizileriyle: görev tamamlanır, süre aşımı, dışlama, ön koşul).
3. Ağ ve komutlar; ödüllerin uygulanması (modifikatörler `GameRules`'daki teknoloji etkileri gibi hesaplanır).
4. **Arayüz:** ağaç görünümü (düğümler, ok çizgileri, kaydırma/yakınlaştırma, durum renkleri, ilerleme çubuğu), bildirimler, kısa özet kutusu (faz 1 yardımcılarıyla).
5. **İçerik:** iki bloğun ağaçları (ödül dengesi faz 12'de ince ayarlanır).
6. **AI:** `get_mission_status` (yalnızca kendi durumun), plan eylemleri `ACTIVATE_MISSION` ve `CLAIM_MISSION` (şema veriden), RAG parçaları görev verisinden üretilir, sahte sağlayıcı ve değerlendirme sorusu ("hangi görevi seçmeliyim?"). Rakibin görevleri **gizli** (yalnızca kendi ağacı).
7. **Bot:** görev öncelik listesi (kişilik dosyasında).

## Kabul kriterleri
- Her iki ağaç doğrulayıcıdan geçiyor ve simtests senaryolarında beklenen gibi ilerliyor.
- Görev alma/tamamlama iki pencerede senkron; ödül doğru uygulanıyor.
- AI görev tavsiyesi veriyor ve plan eylemleri onay + doğrulamadan geçiyor.
- Rakibin görev durumu AI'a ve istemciye sızmıyor (test).

## Riskler
- Olay sayımı doğruluğu (ör. aynı kaynak iki kez sayılması): saf testlerle.
- Ağaç arayüzü IMGUI'de kıt: çizgi çizimi için `GL`/`Handles` yerine ince dikdörtgenler; sınırlar önceden belirlenmeli.

## Oynama kontrol listesi
Parti Komitesi/Basın Ofisi'ni kur, ağacı aç; ilk görevleri yap ve ödülleri al; dışlayan seçim; süre aşımı (Doğu); AI'dan görev tavsiyesi iste; iki oyuncu farklı görevlerde.

## PROMPT
```text
Zvezda reposunda (https://github.com/baturdincer/Zvezda) çalışıyorsun. Önce docs/roadmap/00-ortak-kurallar.md ve docs/roadmap/11-gorev-agaclari.md dosyalarını oku ve uygula. Dalın: phase-11-gorev-agaclari. Faz 1, 3, 8, 9 ve 10 tamamlanmış olmalı.

Görev: her blok için kendine özgü EU4 tarzı görev ağacı (önkoşullu görevler, ölçülebilir başarı koşulu, ödül; teknoloji ağacından ayrı, kaynak harcatmaz). Doğu: 'Beş Yıllık Planlar' (sıralı, kota ve süre; zamanında bonus, kaçırınca hafif ceza; dallar Sanayi/Ordu/Kolektifleşme/Dış Ticaret). Batı: 'Girişimler/Doktrinler' (dallanan, birbirini dışlayan seçimler, süresiz; dallar Ekonomi-Borsa/Teknoloji/Hareketli Ordu/Diplomasi-Ticaret). Blok başına ~16-20 görev. (1) GameData/missions/{blok}.json şeması (id, ad, requires, exclusiveWith, objective{type,target,count,timeLimit}, reward{resources,unlock,modifier}) ve validate_gamedata genişletmesi (döngüsüz, erişilebilir, dışlama tutarlı). (2) Saf Sim/Missions/MissionEngine: host olaylarından ilerleme, durum makinesi (Kilitli/Mevcut/Aktif/Tamamlandı/Alındı/Başarısız/Dışlandı), simtests ile betikli olay dizileri. (3) Ağ: oyuncu başına NetworkArray durum/ilerleme, ClaimMission ve ActivateMission komutları (CommandProcessor), ödül modifikatörleri. (4) Arayüz: Parti Komitesi/Basın Ofisi'nde ağaç görünümü (kaydırma, yakınlaştırma, durum renkleri, ilerleme). (5) AI: get_mission_status (YALNIZCA kendi durumu), ACTIVATE_MISSION ve CLAIM_MISSION plan eylemleri (python -m agent.build_contract), RAG parçaları görev verisinden, değerlendirme sorusu; rakibin görev durumu sızmamalı (test). (6) Bot görev öncelikleri.

Rapor: yapılanlar, doğrulanmayanlar, 'mission tree' yorumumun doğru olup olmadığı varsayımı ve benden beklenen Unity adımları.
```
