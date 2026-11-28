# Faz 12 — Entegrasyon, denge ve rapor

## Amaç
Tüm fazlar bir arada tutarlı çalışsın: AI bilgisi, değerlendirme, denge, performans, dokümanlar, ödev raporu ve demo.

## Plan
1. **AI ve RAG denetimi:** her birim, bina, teknoloji, görev, ticaret kuralı bir RAG parçasında; arama testi (bloğa göre); sahte sağlayıcı rol tabanlı; araç tablosu ve `docs/mcp-tools.md` güncel (yeni araçlar: `get_known_locations`, `get_market_prices`, `get_trade_routes`, `get_mission_status`).
2. **Değerlendirme seti** 16'dan 40+ soruya: blok başına, ticaret, görev, harita, tek oyunculu; yeni saldırı soruları (köy konumunu, rakip görev durumunu, rakip pazar stoğunu sızdırma denemeleri); gerçek sağlayıcıyla çalıştırıp sonuç tablosu; zaman dökümü (faz 2).
3. **Denge:** tek oyunculuda **bot-bot** otomatik oyun modu (iki bot oynar, sonuçlar CSV'ye); blok ve zorluk bazlı kazanma oranı, ortalama maç süresi, kaynak akışı; sonuçlara göre JSON ayarları. (Unity'de koşulur, çıktı sana ait.)
4. **Performans:** büyük haritada çok birimle FPS, yol bulma, sis; gateway yük testi (eşzamanlı lobiler) tekrar.
5. **Güvenlik gözden geçirme:** `evaluation/security-tests.md` yeni veri türleriyle (köy, koloni, pazar, görev) genişler; her yeni süzme noktası için test; `docs/architecture.md` host-modu sınırlaması notu güncel.
6. **Dokümanlar ve rapor:** `README.md`, `docs/design-brief.md`, `docs/architecture.md`, `docs/setup.md`, `docs/demo-script.md` (9 zorunlu senaryo + yeni özellikler), `docs/report/outline.md` yeni bölümlerle; model önizleme sayfası güncel; sürüm etiketi (`v1.0`).
7. **Son build kontrolü:** temiz klonla kurulum adımları (`docs/setup.md`) baştan sona uygulanır, sorun giderme tablosu gerçek hatalarla güncellenir.

## Uygulama durumu (phase-12-entegrasyon)
RAG ve araç denetimi, 55 soruluk değerlendirme (sahte sağlayıcıyla temiz; gerçek sağlayıcı komutları `docs/ai-performance.md`'de), bot-bot arena (`BotArena`, `tools/arena_summary.py`), gateway yük testi (havuz sınırı hatası bulundu ve düzeltildi), performans notları (`docs/performance.md`), güvenlik matrisi (`evaluation/security-tests.md`, `ai/tests/test_security_matrix.py`), belgeler ve `docs/release-v1.0.md` (sürüm etiketi önerisi) tamam. Unity'de koşulacak olanlar (arena, FPS) kullanıcıya bırakıldı.

## Kabul kriterleri
- Değerlendirme gerçek sağlayıcıyla koşulmuş, tablo ve bir başarısızlık vakası yazılı.
- Bot-bot istatistikleri blok dengesini gösteriyor; aşırı üstün blok yok (±%15 hedefi).
- Tüm testler yeşil; temiz klondan kurulum çalışıyor.
- Demo senaryosu ve rapor taslağı güncel.

## PROMPT
```text
Zvezda reposunda (https://github.com/baturdincer/Zvezda) çalışıyorsun. Önce docs/roadmap/00-ortak-kurallar.md ve docs/roadmap/12-entegrasyon.md dosyalarını oku ve uygula. Dalın: phase-12-entegrasyon. Faz 1-11 tamamlanmış olmalı.

Görev: bütünleştirme ve cila. (1) RAG ve AI denetimi: her içerik türü için bilgi parçası, bloğa göre arama testleri, docs/mcp-tools.md güncel. (2) Değerlendirme setini 40+ soruya çıkar (blok, ticaret, görev, harita, tek oyunculu, yeni sızdırma saldırıları: köy konumu, rakip görev/pazar durumu), mevcut anahtarla gerçek sağlayıcıda çalıştır (anahtar yoksa komutu ver), zaman dökümü ve bir başarısızlık vakasıyla özet. (3) Tek oyunculuya bot-bot otomatik oyun modu ekle (sonuçlar CSV: kazanan, süre, kaynak akışı) ve blok/zorluk bazlı kazanma oranı özeti için betik yaz; JSON dengesini buna göre ayarlayacak talimat ver. (4) Performans notları ve gateway yük testi tekrarı. (5) Güvenlik: evaluation/security-tests.md yeni veri türleriyle genişlesin; her süzme noktasının testi olsun. (6) README, design-brief, architecture, setup, demo-script, report/outline güncel; sürüm etiketi v1.0 öner (etiketi sorma, öner). (7) Temiz klondan docs/setup.md adımlarını baştan sona uygula, sorun giderme tablosunu gerçek hatalarla güncelle.

Rapor: ölçümler, bulunan sorunlar, doğrulanmayanlar, benden beklenenler.
```
