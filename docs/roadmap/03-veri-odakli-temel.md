# Faz 3 — Veri odaklı temel (3, 4, 5, 10'un ön koşulu)

> **Durum: uygulandı** (dal `phase-03-veri-odakli-temel`, Unity'de denenmedi). Ayrıntı: docs/game-data.md, kullanıcı kontrol listesi: docs/playtest/03-veri.md.

## Amaç
İçerik büyümeden önce kodun sabit sınırlarını kaldırmak ve Unity'siz çalışan bir test altyapısı kurmak. **Oyunda görünür bir değişiklik olmamalı**: aynı maç, aynı denge.

## Neden bu sırada
Bugün koda gömülü sınırlar (kodda doğruladım):

| Sınır | Nerede | Etkisi |
|---|---|---|
| 3 sabit kaynak | `Cost` (steel/coal/oil), `PlayerAgent`, `GameDatabase.ResourceIds`, `Budget`, Python `models.py`/`rules.py`, `AiSafeSnapshot` | İstek 10 (altı kaynak) |
| Kuyruk paketi 4 bit/yuva | `BuildingEntity.Enqueue` | En çok 15 birim türü; iki bloğun birlikte içeriği aşar |
| Teknoloji `int` maskesi | `PlayerAgent.TechMask`, `1 << index` | En çok 31 teknoloji; iki blok + görev ödülleri aşar |
| 2 oyuncu / 2 renk | `PlayerCount = 2`, `Visuals.Teams[2]`, `MapDef.spawns` | İstek 3 ve lobi |
| Şema ve beyaz listeler elle yazılı | `action_plan.schema.json`, `models.py`, sahte sağlayıcı (kimlikle) | Her yeni içerikte elle senkron |
| Mantık yalnızca Unity'de | `GameRules`, `CommandProcessor`, bot/ticaret/görev (ileride) | Burada yalnızca tip denetimi yapılabiliyor |

## Kapsam
`Core/*`, `Buildings/BuildingEntity.cs`, `Networking/GameCommand.cs`, `AI/*` (C# tarafı), `ai/common/*`, `ai/agent/*`, `ai/rag/*`, `GameData/*.json`, yeni `Sim/` ve `tools/simtests`, `tools/validate_gamedata.py`.

## Plan
1. **Saf mantık derlemesi.** `UnityRTS/Assets/Scripts/Sim/` altında `UnityEngine` bağımlılığı olmayan sınıflar (asmdef ile ayrı derleme): `ResourceSet`, `Budget`, `GameCommand` (kodlama/çözme), `GameRules` içindeki World'e dokunmayan kontroller, `ActionPlanSchema`'nın çekirdek denetimi. `tools/simtests` (xunit, net8) bu kaynakları derleyip test eder: `dotnet test`. Unity tarafı bunların ince bir yapıştırıcısı olur.
2. **Kaynaklar liste olarak.** `GameData/resources.json` (id, ad, renk, kısa ad, başlangıç miktarı). Maliyetler `ResourceAmount[]` ({id, amount}) ya da sıralı `int[]`; JsonUtility sözlük desteklemediği için bu seçim yazılı gerekçeyle. `PlayerAgent` stoku `NetworkArray<int>` (Fusion'da `[Networked, Capacity(n)]`; sözdizimi **SDK'da doğrulanacak**, stub güncellenecek). `AiSafeSnapshot.resources` = `[{id, amount}]`. Python: `models.Resources` → whitelist'li sözlük, `rules.RES`, araçlar, RAG metinleri veriden.
3. **Sınırları genişlet.** Kuyruk: `NetworkArray<byte>`/ushort (en az 255 birim türü, 8 yuva). Teknoloji: `NetworkArray<int>` bit kümesi (≥ 128 teknoloji). `Visuals.Teams` kalkar → faz 4'te faction paleti; şimdilik N renkli liste. `MapDef.spawns` N oyuncu; `PlayerSpawner` indeksleri genel.
4. **İçerik şeması ve doğrulayıcı.** JSON Schema + `tools/validate_gamedata.py`: referans bütünlüğü (`trainedAt`, `requiresTech`, `requiresBuilding`, `trains`, `researches` var mı), döngüsüz teknoloji/bina bağımlılığı, bonus/karşı sınıfların gerçek `armorClass`'a bağlı olması, her birimin bir yerde üretilebilmesi. pytest'e bağlı.
5. **Roller.** Birimlere `role` ve `tags` (worker, line_infantry, anti_armor, armor, siege, scout, support…), binalara `category` (hq, housing, production, tech, economy, defense…). Bot (faz 5), sahte sağlayıcı ve RAG bunları kullanır, kimlik yazmaz.
6. **AI sözleşmesi veriden üretilir.** `python -m agent.build_contract`: `action_plan.schema.json` enum'ları (birim, bina, teknoloji, bölge, kaynak) ve bölge listesi veriden yazılır; RAG zaten veriden; `models.py` beyaz listeleri veriden; "güncel mi" testi (RAG dizini gibi). Sahte sağlayıcı kimlikler yerine rolleri kullanır; değerlendirme fixture'ları yeni biçime taşınır.
7. **Davranış değişmedi kanıtı.** Eski ve yeni maliyet/ön kontrol sonuçlarının aynı olduğunu gösteren altın testler; 71 Python testi yeşil; yeni `simtests`.

## Kabul kriterleri
- `dotnet build` (typecheck), `dotnet test` (simtests), `pytest` yeşil.
- Kanıt: test kopyasında **dördüncü bir kaynak** (ve bir yeni birim) JSON'a eklenince C# veya Python koduna dokunmadan her şey (şema, anlık görüntü, maliyet aracı) çalışıyor.
- 16'dan çok birim türü ve 40'tan çok teknoloji ile kuyruk ve teknoloji testleri geçiyor (saf testlerde).
- Oyun içeriği ve dengesi aynı.

## Riskler
- En büyük risk Fusion `NetworkArray` sözdizimi ve ağırlık davranışı (SDK yok, yalnızca stub). İlk Unity derlemesinde hata çıkması beklenir; commit'leri küçük ve geri alınabilir tut, kullanıcıdan derleme hatalarını iste.
- `Sim` ayrı asmdef olunca Unity tarafı referansı (`Assembly Definition References`) unutulmamalı; `ZvezdaSetup` ya da dosyalar elle yazılı olmalı.

## Oynama kontrol listesi
Eski maçla aynı akış: kaynak topla, inşa et, birlik üret, savaş, AI sorusu + onay. Üst çubukta kaynaklar eski değerlerde. Maç sonu ekranı çalışıyor.

## PROMPT
```text
Zvezda reposunda (https://github.com/baturdincer/Zvezda) çalışıyorsun. Önce docs/roadmap/00-ortak-kurallar.md ve docs/roadmap/03-veri-odakli-temel.md dosyalarını oku ve uygula. Dalın: phase-03-veri-odakli-temel.

Görev: oyunda GÖRÜNÜR DEĞİŞİKLİK YAPMADAN kodun sabit sınırlarını kaldır. (1) UnityEngine'siz saf mantık derlemesi (Assets/Scripts/Sim, asmdef) + tools/simtests (xunit, net8, dotnet test): ResourceSet, Budget, GameCommand kodlama, GameRules'un World'siz kontrolleri, plan şeması çekirdeği. (2) Kaynakları resources.json ile liste yap (maliyetler dizi; PlayerAgent stoku NetworkArray); AiSafeSnapshot, Python models/rules/araçlar buna uyarlansın. (3) Kuyruk paketini (en çok 15 birim türü) ve TechMask'ı (en çok 31 teknoloji) kaldır; N oyuncu ve N renk için hazırla (PlayerCount, Teams, spawns). (4) Roller/etiketler (role, tags, category) ekle ve tools/validate_gamedata.py (referans bütünlüğü, döngüsüzlük) yaz, pytest'e bağla. (5) AI sözleşmesi (action_plan.schema.json enum'ları, beyaz listeler, bölgeler) veriden üretilsin: python -m agent.build_contract + güncellik testi; sahte sağlayıcı ve fixture'lar kimlik yerine rol kullansın.

Kanıt iste: test kopyasında 4. bir kaynak ve yeni bir birim JSON'a eklenince koda dokunmadan çalışmalı; 16+ birim ve 40+ teknoloji ile saf testler geçmeli; eski ve yeni maliyet/ön kontrol sonuçları birebir aynı olmalı. Fusion NetworkArray sözdizimi SDK'da doğrulanmadıysa stub'ı güncelle ve raporda açıkça yaz. Güvenlik değişmezlerine (ortak kurallar) dokunma. Rapor: yapılanlar, doğrulanmayanlar, benden beklenen Unity adımları (ilk derleme hataları dahil).
```
