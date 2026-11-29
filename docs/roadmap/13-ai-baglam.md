# Faz 13 - AI bağlamı: oyun evresi, durum özeti ve yumuşak maske

(Yol haritasının sonradan eklenen fazı; kullanıcı isteğiyle: LLM'in bağlama uygun olmayan öneriler üretmesini azaltmak.)

## Sorun
Ham sayılar (stok, ordu sayısı) verilen bir LLM, düşman ordusu yok edilmiş olsa bile "yiyecek bol: asker bas" gibi genel öğütlere döner. Yasal eylem kontrolü "geçersiz"i yakalar, "akılsız"ı yakalamaz.

## Yapılanlar
1. `ai/common/phase.py`: anlık görüntüden saf kurallarla **evre** (`UNDER_ATTACK`, `ENEMY_ARMY_DESTROYED`, `ARMY_ADVANTAGE`, `POP_CAPPED`, `EARLY_ECONOMY`, `ECONOMY_SURPLUS`, `STEADY`), gerekçeler, ordu gücü oranı (yalnızca GÖRÜLEN düşmana karşı), son öldürmeler, odak cümlesi.
2. Fog-güvenli iki yeni alan: `enemy_kills_recent` (bu oyuncunun son 2 dakikada yok ettikleri; host sahibine bildirir) ve `seconds_since_enemy_seen` (düşman askeri en son kaç sn önce görüldü; konum yok).
3. Araç `get_game_phase` (argümansız): evre, neden, odak, `discouraged_now`, ilkeler.
4. **Yumuşak maske:** `rules.validate_actions` yasal ama o evrede anlamsız eylemlere `advice` ekler (düşman ordusu bittiyse asker, saldırı altında kervan, erken oyunda ordu hareketi). Hiçbir eylemi yasaklamaz. Plandaki TÜM eylemler akılsızsa `submit_action_plan` planı bir kez geri gönderir, ikinci gönderim kabul edilir.
5. Sistem istemine evre ilkeleri; RAG'e `strategy_phases_v1` (örnekli); sahte sağlayıcı evreye göre plan kuruyor (asker yerine baskın/konut).
6. Değerlendirme: 6 yeni soru (F01-F06) ve metrik "Phase-inappropriate plans" (`forbidden_actions`).

## Yapılmayanlar (bilerek)
Laya/kNN/damıtma (bkz. konuşma notu): ikinci bir karar yolu olur, onay + doğrulama değişmezini zorlar; gecikme sorunumuz yok. Sıcaklık: OpenAI uyumlu sağlayıcılarda `ZVEZDA_LLM_TEMPERATURE=0` ile ayarlanabilir (varsayılan: gönderilmez, bazı modeller alanı reddeder); Claude sağlayıcısına gönderilmiyor.
