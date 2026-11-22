# Faz 1 — Arayüz sığdırma (istek 6)

> **Durum: tamamlandı ve `main`'e birleştirildi.** Unity'de kullanıcı tarafından denendi: açılış, F9 gerilim testi ve tıklama kontrolleri (minimap, seçim kutusu, panel engelleme, inşa yerleştirme) sorunsuz. Ayrıntı: [docs/playtest/01-ui.md](../playtest/01-ui.md).

## Amaç
Hiçbir metin kutusundan taşmasın; arayüz 1024×600'den 2560×1440'a kadar her çözünürlükte düzgün dursun; sonraki fazlarda eklenen eleman (daha çok kaynak, bina düğmesi, panel) taşma sorunu çıkarmasın.

## Neden ilk
Sonraki her faz arayüze eleman ekliyor. Altyapı şimdi kurulursa her faz bedavaya yararlanır.

## Bugünkü durum (nedenler)
- `GameUI`, `AiCommanderPanel`, `UiTheme` IMGUI ile sabit piksel kullanıyor: düğmeler 138×48, AI paneli 400 genişlik, seçim paneli `min(760, ...)`, üst çubuk sabit sütun genişlikleri (`Width(100)`, `Width(170)`).
- Uzun metin (AI cevabı, araç günlüğü, maliyet satırı, bölge adı) sarmalanıyor ama kutu yüksekliği ölçülmüyor; düğme başlıkları kırpılmıyor.
- Fare tıklaması "arayüz üstünde mi" testi `UiState.Block` ile ekran piksel koordinatlarıyla yapılıyor. Ölçekleme eklenince bu koordinatlar da dönüştürülmezse tıklama ile görüntü kayar. **En kolay yapılan hata bu.**

## Kapsam
`UnityRTS/Assets/Scripts/UI/*`, `AI/AiCommanderPanel.cs`, `Core/GameEvents.cs` (toast), `Fog` etkilenmez.

## Plan
1. **Envanter.** Tüm `GUILayout.Width/Height`, `new Rect(` ve sabit font boyutlarını listele; hangi metinler dinamik (AI cevabı, adlar, maliyetler).
2. **Ölçek.** Referans 1280×720; `UiScale.Factor = clamp(min(w/1280, h/720), 0.8, 2.5)`. Tüm çizim `GUI.matrix` ile ölçeklenir ve "mantıksal ekran" (`LogicalWidth/Height`) üzerinden yerleşir. `UiState.Block` ve `MouseOverUi` mantıksal koordinatları ekrana çevirerek karşılaştırır. Kamera kenar kaydırma ve minimap tıklaması aynı dönüşümü kullanır.
3. **Sığdırma yardımcıları (`UiFit`).** `Measure(text, style, width)` (GUIStyle.CalcHeight); `Label(text, style, maxLines)` fazlasını "…" ile keser, tam metni tooltip yapar; `FitButton` metin sığmazsa fontu en fazla 9'a kadar küçültür, yine sığmazsa keser; `Wrap` ızgara düzeni (`FlowRow`) düğmeleri satırlara böler.
4. **Kaydırma.** Seçim paneli düğme listesi, AI cevabı + araç günlüğü, lobi, uzun listeler `ScrollView` içinde; panel yüksekliği ekrana göre sınırlı.
5. **Üst çubuk.** Kaynak göstergeleri veri listesinden gelen "chip"ler; sığmazsa ikinci satıra ya da "…" menüsüne taşar (faz 7'de altı kaynak gelecek, şimdiden altı kaynakla test et).
6. **Gerilim testi.** `F9` (editör ve geliştirme build'inde): en kötü durum metinleriyle doldurur (uzun adlar, 8 satır kuyruk, 20 araç çağrısı, 600 karakterlik AI cevabı) ve çözünürlük ön ayarları arasında geçiş yapar. Taşan bir kutu varsa kırmızıyla işaretler.
7. Sabit pikseller kalktıktan sonra `docs/setup.md` ve `docs/playtest/01-ui.md`'yi güncelle.

## Kabul kriterleri
- 1024×600, 1280×720, 1920×1080, 2560×1440'ta lobi, HUD, seçim paneli, AI paneli, sonuç ekranında taşma yok (F9 raporu temiz).
- Tıklama, kutu seçme, minimap tıklama, inşa yerleştirme ölçek 1.0 dışında da doğru yerde çalışıyor.
- Yeni UI kodunda sabit genişlikli metin kutusu yok; yardımcılar kullanılıyor.
- `tools/typecheck` 0 hata.

## Riskler / kararlar
- IMGUI'de ölçekli `GUI.matrix` altında `GUILayout` ölçümleri farklı davranabilir; ölçümü ölçeksiz mantıksal birimde yap.
- Daha ileri gitmek (uGUI/UI Toolkit'e geçmek) bu faz için fazla büyük; yalnızca sığdırma çözülür.

## Oynama kontrol listesi
Lobi → host → maç içinde pencereyi küçült/büyüt; F9 stres testi; AI paneline uzun soru sor; 6 kaynak simülasyonu (F9) ile üst çubuğa bak; fareyle minimap ve inşa yerleştirmeyi dene.

## PROMPT
```text
Zvezda reposunda (https://github.com/baturdincer/Zvezda) çalışıyorsun. Önce docs/roadmap/00-ortak-kurallar.md ve docs/roadmap/01-ui-sigdirma.md dosyalarını oku ve uygula. Dalın: phase-01-ui-sigdirma.

Görev: arayüzdeki metin taşmalarını kökten çöz. Sabit piksel yerleşimini kaldır: referans 1280x720'e göre GUI.matrix ölçeklemesi (0.8-2.5 arası), metin ölçüp sığdıran yardımcılar (UiFit: Measure, kesme + tooltip, FitButton, FlowRow), uzun içerikler için ScrollView. Kritik: UiState.Block / MouseOverUi, kamera kenar kaydırma, minimap ve inşa yerleştirme tıklamaları ölçek altında doğru çalışmalı. Üst çubuk 6 kaynağa kadar taşmadan büyüyebilmeli (şimdi 3 var, faz 7'de 6 olacak). Editörde ve geliştirme build'inde F9 gerilim testi ekle (en kötü durum metinleri + çözünürlük ön ayarları, taşanı kırmızıyla işaretler).

Kısıtlar: yalnızca arayüz ve ona ait yardımcılar; oyun mantığına, ağa, AI güvenliğine dokunma. Unity'yi çalıştıramazsın: tools/typecheck ile doğrula, docs/playtest/01-ui.md oynama listesini yaz. Rapor: yapılanlar, Unity'de doğrulanmayanlar, benden beklenenler.
```
