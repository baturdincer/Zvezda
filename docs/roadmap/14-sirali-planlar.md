# Faz 14 - İki aşamalı planlar ve açık emirler

(Kullanıcı isteğiyle, oynarken görülen iki sorun üzerine.)

## Sorunlar
1. **İkinci adım reddediliyordu.** Komutan "Kolkhoz inşa et, sonra işçileri tahıla ata" gibi iki adımlı bir plan önerince doğrulayıcı ikinci adımı reddediyordu: *"No finished Kolkhoz or Farm with a free workplace produces grain"*. Bina daha yok, ama insan da bunu sırayla yapardı. Gerçek koşuda 6 reddin 3'ü buydu (E02, E05, F05).
2. **Açık emir yok sayılıyordu.** Oyuncu "asker bas" diye ısrar etse de komutan, erken oyun evresindeki öğüde ("ekonomi kur, saldırma") uyup reddediyordu. Evre öğüttür, emir değil.

## Yapılanlar
1. **Plan sırayla okunur.** Önceki bir `BUILD`'in kuracağı bina, sonraki eylemler için "var sayılır": `TRAIN_UNIT` (üretim binası), `RESEARCH` (araştırma binası), `BUILD` (`requiresBuilding`), `ASSIGN_WORKERS` (tahıl gibi üretilen kaynak, **kendi bloğun** üreticisi). Böyle bir eylem yasaldır ve `waits_for` taşır: bina bitince çalışır. Ters sıra (önce atama, sonra inşa) hâlâ reddedilir. Maliyet ve nüfus aynı bütçeden **şimdiden** ayrılır; reddedilen bir `BUILD` "planlanmış" sayılmaz.
2. **Python:** `ai/common/rules.py` (`validate_actions`: `waits_for`), `submit_action_plan` sonucundaki `legal_now[].waits_for`.
3. **C# (saf):** `Sim/PlanSequence.cs` (`PlannedWorld`: kurallara "bu binalar da var" diyen sarmalayıcı; `PlanSequence.WaitsFor`). `tools/simtests/PlanSequenceTests.cs` (7 test).
4. **C# (Unity):** `GameActionValidator` planı sırayla doğrular (`PlannedWorld` üzerinden `GameRules.CheckTrain/CheckBuild/CheckResearch`'ün yeni aşırı yüklemeleri); `ValidationResult.WaitsFor`. Onayda bekleyen eylem `AI/AiDeferredActions.cs` kuyruğuna girer; her karede panel `Tick` çağırır: bina bitince eylem **yeniden doğrulanıp** aynı yoldan (`GameCommand` → `RPC_Command` → host) gönderilir. Bina hiç kurulmazsa (20 sn içinde inşaat alanı yoksa) ya da 15 dk geçerse eylem düşer ve nedeni yazılır.
5. **Panel:** bekleyen adım için "WAITING - runs when the Kolkhoz is finished", sonra "SENT TO HOST (the Kolkhoz is finished)" ya da "REJECTED BY VALIDATOR (after the Kolkhoz): ...". Onay satırı artık dürüst: "APPROVED - 1 sent ..., 1 waiting for a building, 0 refused" ya da hiçbiri geçmediyse "APPROVED, but no action passed the validator - nothing was sent." (eskiden hep yeşil "APPROVED" yazıyordu).
6. **Açık emir.** Sistem istemi ve evre ilkeleri: "evre öğüttür, emir değil; oyuncu açıkça bir şey isterse yasalsa aynen öner, endişeni mesajda söyle". Yumuşak maskenin geri gönderme ipucu da aynısını der.
7. **İstem.** "Plan sırayla okunur: önce BUILD, sonra ona ihtiyacı olan adım; ters sıra reddedilir." `submit_action_plan` açıklaması aynı.
8. **Değerlendirme:** `required_actions` etiketi (`TRAIN_UNIT:red_guard`, `BUILD:kolkhoz`, `ASSIGN_WORKERS:grain`), yeni özet satırı, F07 ("Train 3 Red Guards now.", açık emir) ve F08 ("Set up grain production for my idle workers.", iki adım), yeni fikstür `early_with_office`. Sahte sağlayıcı ikisini de yapar. Altın dosya (`balance_snapshot.json`) bilerek güncellendi: `design_bureau` artık `heavy_foundry`'den sonra "bina eksik" yerine yalnızca "kaynak yetersiz" ile reddediliyor.

9. **Blok listesi (oyunda görülen hata).** Doğu oyuncusuna "Build Farm / Build Suburban Housing / Build Barracks" (Batı binaları) önerildi, üç satır reddedildi. Kök neden: model oyuncunun bloğunda hangi bina ve birimlerin olduğunu bilmiyordu (`get_base_status` yalnızca *var olanları* gösterir) ve en iyi bildiği adları yazıyordu. Düzeltme iki katmanlı: (a) sistem istemi bloğa özel bir **liste** taşıyor (`prompts.roster`: `building_type` ve `unit_type` kimlikleri, ~250 token; blok başına sabit olduğu için önbellekli önekin içinde kalır), (b) bir plan öbür bloğun şeyini adlandırıyorsa `submit_action_plan` onu **bir kez** bloğun kendi listesiyle geri gönderir (`_BLOC_SENT`); ikinci gönderim olduğu gibi kabul edilir. İstemdeki örnek de blok-nötr yapıldı (bir "kolkhoz" örneği Batı oyuncusuna Doğu binasını öğretirdi).

## Yapılmayanlar / sınırlar (dürüst)
- Bu oturum Unity'yi çalıştıramıyor: C# için `tools/typecheck` (0 hata) ve saf mantık için xunit var; `AiDeferredActions` ve panel **Unity'de çalıştırılmadı** (bkz. `docs/playtest/14-sirali-planlar.md`).
- Boş çalışma yeri denetimi: ilk adım bir tahıl binasıysa ve zaten bir tane varsa ama çalışma yeri doluysa, ikinci bir planlı bina bunu çözmez (`WaitsFor` o durumda null döner, normal kural reddeder).
- Zincir tek yönlü: yalnızca **bina** bağımlılıkları sıralanır. "Önce teknolojiyi araştır, sonra ona bağlı birimi bas" gibi teknoloji bağımlılıkları hâlâ reddedilir.
- Gerçek modelde ölçülmedi: etkiyi görmek için `python run_eval.py --provider openai --out openai42` (E02, E05, F05, F07, F08).
