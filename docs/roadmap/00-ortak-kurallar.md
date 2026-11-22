# Ortak kurallar (her fazın prompt'u bunu okur)

## Depo

`https://github.com/baturdincer/Zvezda` — `main` dalı. Haritayı çıkarmak için: `README.md`, `docs/architecture.md`, `docs/setup.md`, `docs/mcp-tools.md`, `docs/design-brief.md`.

## Çalışma biçimi

- Her faz kendi dalında: `phase-NN-ad`. `main`'e doğrudan push yok; dalı push et, birleştirmeyi kullanıcı Unity'de oynadıktan sonra yapar.
- Küçük, anlamlı commit'ler. Mesajın sonuna oturumun istediği atıf satırlarını ekle.
- Sırları (API anahtarı, Photon App Id) asla commit etme. `ai/.env` git'e girmiyor.
- Fusion SDK'sı depoda yok (`UnityRTS/Assets/Photon/` ignore). Bir Fusion API imzasından emin değilsen **varsayma**: `tools/typecheck/FusionStubs.cs`'i güncelle, `docs/setup.md`'deki "Fusion API tablosu"na ekle ve raporda "SDK'da doğrulanmadı" diye yaz.

## Doğrulama (bu ortamda yapılabilenler)

| Ne | Komut |
|---|---|
| C# tip denetimi (Unity ve Fusion taklidiyle) | `cd tools/typecheck && dotnet build` |
| Python testleri | `cd ai && python -m pytest -q tests` |
| Modeller | `cd tools/modelgen && python build_models.py` |
| Değerlendirme (sahte sağlayıcı) | `cd evaluation && python run_eval.py --provider mock` |
| Saf mantık testleri (faz 3'ten sonra) | `cd tools/simtests && dotnet test` |

Ortam hazırlığı gerekirse: `cd ai && python -m venv .venv && pip install -r requirements.txt`; `dotnet` yoksa `apt-get install -y dotnet-sdk-8.0`.

Unity burada çalıştırılamaz. "Çalışıyor" yerine ne doğrulandığını yaz: "tip denetimi geçti", "N test geçti", "Unity'de denenmedi". Her faz için `docs/playtest/NN-ad.md` oynama kontrol listesi bırak (kullanıcı Unity'de uygular).

## Değişmez kurallar (bunlar bozulursa ödev puan kaybeder)

**AI güvenliği**
- Gizli düşman bilgisi Unity'den **çıkmaz**: AI'a giden her şey `AiSnapshotBuilder` içinde `FogOfWar.CanSee` ile süzülür. Yeni bir veri türü (köy, koloni, pazar, görev) eklenirse süzme kuralı yazılır ve testlenir.
- Kimlik araç argümanı değildir: hiçbir MCP aracı oyuncu, oturum, maç parametresi almaz.
- LLM hiçbir şeyi yürütmez. Eylem = şemalı plan → oyuncu onayı → `GameActionValidator` (canlı durum) → `GameCommand` → host `CommandProcessor`. Başka yol açma.
- Plan şeması üç yerde denetlenir (MCP aracı, gateway, Unity). Şema veriden üretiliyorsa (faz 3'ten sonra) güncellik testi olmalı.

**Oyun mimarisi**
- Host yetkili. Tüm oyuncu eylemleri `GameCommand` → `PlayerAgent.RPC_Command` → `CommandProcessor`. Bot (faz 5) da `CommandProcessor.Execute`'u kullanır; ayrı bir "hile" yolu yok.
- Denge verisinin tek kaynağı `UnityRTS/Assets/Resources/GameData/*.json`. Unity, RAG dizini, maliyet aracı, şema ve testler aynı dosyaları okur.
- Yeni içerik eklenince **birlikte** güncellenir: JSON, modeller (`tools/modelgen`), RAG bilgi tabanı (üretiliyorsa yeniden üret), AI şeması, sahte sağlayıcı (rol tabanlı), değerlendirme sorusu, ilgili doküman.
- Arayüz: `UiTheme` ve faz 1'de kurulan ölçekleme/sığdırma yardımcıları. Sabit piksel genişliği yeni eklenmez.

## Bitti sayılması için

1. `dotnet build` (typecheck) 0 hata; `pytest` yeşil; varsa `dotnet test` yeşil.
2. Yeni davranışın testi var (Python ya da saf C#). "Test yazılamadı" ise nedeni yazılı.
3. İlgili doküman güncel (`docs/`, `README.md`, bu yol haritası dosyasındaki durum).
4. Oynama kontrol listesi dosyası yazılı.
5. Raporda: yapılanlar, **doğrulanmayanlar**, kullanıcıdan beklenen adımlar.
