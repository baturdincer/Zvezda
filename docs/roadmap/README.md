# Zvezda yol haritası

10 isteğin, birbirine bağımlılıkları dikkate alınarak sıralanmış hali. Her faz için ayrı bir dosya var; dosyanın sonundaki **PROMPT** bloğunu yeni bir Claude Code oturumuna yapıştırabilirsin.

## Sıra

| # | Faz | Karşıladığı istek | Boyut | Dosya |
|---|---|---|---|---|
| 1 | Arayüz sığdırma | 6 | S | [01-ui-sigdirma.md](01-ui-sigdirma.md) |
| 2 | AI hızlandırma | 1 | M | [02-ai-hizlandirma.md](02-ai-hizlandirma.md) |
| 3 | Veri odaklı temel | 3, 4, 5, 10'un ön koşulu | L | [03-veri-odakli-temel.md](03-veri-odakli-temel.md) |
| 4 | Doğu / Batı blokları | 3 | M | [04-bloklar.md](04-bloklar.md) |
| 5 | Tek oyunculu mod + bot | 2 | L | [05-tek-oyunculu.md](05-tek-oyunculu.md) |
| 6 | Lobi sistemi, eşzamanlı lobiler | 9 | L | [06-lobi.md](06-lobi.md) |
| 7 | Kaynak çeşitliliği | 10 (kaynak kısmı) | M | [07-kaynaklar.md](07-kaynaklar.md) |
| 8 | Bloklara özgü bina ve birlikler | 4 ve 10 (bina, birlik) | XL | [08-icerik.md](08-icerik.md) |
| 9 | Büyük harita, köyler, ticaret kolonileri | 7 | L | [09-harita.md](09-harita.md) |
| 10 | Ticaret mekaniği | 8 | L | [10-ticaret.md](10-ticaret.md) |
| 11 | Bloklara özgü görev ağaçları | 5 | L | [11-gorev-agaclari.md](11-gorev-agaclari.md) |
| 12 | Entegrasyon, denge, rapor | hepsi | M | [12-entegrasyon.md](12-entegrasyon.md) |

Boyutlar göreli: S bir oturumun küçük işi, M bir oturum, L birkaç oturum, XL birkaç oturum ve sen onay vermeden ilerlenmeyen tasarım adımları.

**Durum:** faz 1–12 tamamlandı ve `main`'de (faz 12: entegrasyon, 55 soruluk değerlendirme, bot arena, yük testi, belgeler). Sıradaki: kullanıcının Unity'de son oynayışı, gerçek sağlayıcıyla değerlendirme, bot arena dengesi ve `v1.0` etiketi (`docs/release-v1.0.md`). Faz 13 (AI bağlamı: oyun evresi, yumuşak maske) `main`'de. Faz 14 (iki aşamalı planlar ve açık emirler, [14-sirali-planlar.md](14-sirali-planlar.md)) `phase-14-sirali-plan` dalında, Unity'de playtest bekliyor.

Her fazın başında okunacak ortak kurallar: [00-ortak-kurallar.md](00-ortak-kurallar.md).

## Bağımlılıklar

```
 1 UI ─────────────────────────────────────────────────────────┐
 2 AI hızlandırma (Python, paralel yürür) ──► 6 Lobi (MCP havuzunu kullanır)
 3 Temel ─► 4 Bloklar ─► 5 Tek oyunculu ─► 6 Lobi
 │                  └──────────────┐
 └─► 7 Kaynaklar ─► 8 İçerik ─► 9 Harita ─► 10 Ticaret ─► 11 Görevler ─► 12 Entegrasyon
```

## Neden bu sıra

1. **Arayüz önce.** Sonraki her faz ekrana eleman ekliyor (altı kaynak, onlarca bina düğmesi, pazar, görev ağacı). Ölçekleme ve kaydırma altyapısı bir kez kurulursa yeni içerik taşma sorunu çıkarmaz. Bugün sorun var ve düzeltmesi küçük.
2. **AI hızlandırma erken ve paralel.** Python tarafı Unity'den bağımsız; Unity işleriyle aynı anda yapılabilir. Her sonraki fazın AI testi hızlanır. Ölçtüğüm tabloya göre çevrimdışı sürümde bile bir soru ~0,95 s sürüyor (MCP süreci her soruda yeniden açılıyor); senin ekran görüntündeki 13,8 s'nin geri kalanı model tur sayısı. Kalıcı MCP süreci ayrıca eşzamanlı lobiler (faz 6) için gerekli.
3. **Veri odaklı temel, içerikten önce.** Kodda bugün şu sabit sınırlar var: 3 kaynak (`Cost`, `PlayerAgent`, Python `models.py`), üretim kuyruğunda en fazla 15 birim türü (4 bitlik paket), en fazla 31 teknoloji (`int` maskesi), 2 oyuncu ve 2 takım rengi, 96×96 harita ve 6000 düğümlük yol bulma bütçesi. İçerik büyümeden bunlar kalkmazsa 4., 5., 8. ve 10. istekler ya patlar ya da her biri bu sınırları ayrı ayrı yamar. Aynı fazda Unity'siz çalışan bir test projesi kuruluyor; bundan sonra bot, ticaret ve görev mantığı burada gerçekten test edilebilecek.
4. **Bloklar, tek oyunculudan önce.** Bot "hangi blok" ve "hangi roller" sorusuna ihtiyaç duyuyor. Bot rol tabanlı yazılırsa sonradan eklenen içerik onu bozmaz.
5. **Tek oyunculu, lobiden önce.** Ana menü kabuğu burada kuruluyor, lobi o menünün içine oturuyor. Ayrıca tek başına oynayabilmek sonraki bütün fazların elle test edilmesini kolaylaştırıyor.
6. **Kaynaklar, içerikten önce.** Birimler ve binalar altı kaynağın üzerine tasarlanıyor; sonradan kaynak eklemek tüm maliyetleri yeniden yazmak demek.
7. **Harita, ticaretten önce.** Ticaret kolonileri haritadaki nesneler.
8. **Görev ağaçları en sonda.** Görevler bina, birlik, köy ve ticaret kazanımlarına bağlı; hepsi hazır olmadan görev yazmak her seferinde yeniden yazmaktır.

Daha çabuk oynanabilir istersen **5'i 3'ten hemen sonraya** çek (bot rol tabanlı yazılacağı için içerik eklenince çok az değişir). 4. faz bu durumda botla birlikte yapılır.

## Eşleme: istek → faz

| İstek | Faz |
|---|---|
| 1 AI akışı hızlanacak | 2 |
| 2 Tek oyunculu oynanabilir | 5 |
| 3 Taraflar Doğu / Batı bloğu | 4 |
| 4 Her tarafın kendine özgü bina, birlik, tasarım | 8 |
| 5 Her tarafın kendine özgü görev ağaçları | 11 |
| 6 Yazıların kutulara sığması | 1 |
| 7 Harita büyüt, köyler, ticaret kolonileri | 9 |
| 8 Ticaret mekaniği | 10 |
| 9 Lobi mantığı, eşzamanlı lobiler | 6 |
| 10 Kaynak, bina, birlik çeşidi artışı | 7 (kaynak), 8 (bina, birlik) |

## Benim varsaydığım kararlar

Aşağıdakiler belirsizdi; makul varsayılanla ilerledim ve ilgili fazın prompt'una yazdım. Farklı istersen o faz dosyasını düzenle.

1. **"Mission tree" = EU4 tarzı görev ağacı.** Her blokta, ön koşulları ve ödülleri olan görevler ağacı: başarı koşulu (ör. "3 köyü ele geçir"), ödül (kalıcı bonus, birlik açma, kaynak). Teknoloji ağacından (Tasarım Bürosu'nda kaynak harcayarak araştırma) ayrı bir sistem. Başka bir şey kastettiysen (kampanya görevleri ya da araştırma ağacı) 11. faz değişir.
2. **Oyuncu sayısı 2.** Ödev iki oyuncu istiyor. Kod N oyuncuya hazır hale getiriliyor (faz 3), 4 oyuncu açılması ayrı bir iş.
3. **Altı kaynak:** çelik, kömür, petrol (mevcut) + tahıl, nadir metaller, para birimi (ticaretten).
4. **Harita 192×192, 5×5 bölge**, tohumlu rastgele üretim.
5. **Blok kimlikleri.** Doğu: planlı ekonomi, ucuz ve kalabalık ordu, demiryolu lojistiği, tek geniş üretim binası. Batı: serbest piyasa, pahalı ve kaliteli birlikler, ticaret geliri, onarım ve iyileştirme, ayrı üretim binaları.
6. **Bot adil oynar** (haritayı görmez, hile çarpanı yok); zorluk hız ve karar kalitesiyle ayarlanır.
7. **Her faz ayrı dalda** (`phase-NN-ad`); sen Unity'de oynayıp onayladıktan sonra `main`'e birleştirilir. Unity'de henüz hiç derlenmediği için `main` bozulmasın.

## Dürüst sınır

Bu fazları yazan oturum Unity'yi çalıştıramıyor. C# için yalnızca tip denetimi (`tools/typecheck`) ve faz 3'ten sonra saf mantık testleri (`tools/simtests`) var. Her faz dosyasında bu yüzden bir **oynama kontrol listesi** bulunuyor; Unity'de açılış, ilk hatalar ve görsel sonuç senin elinden geçmeli.
