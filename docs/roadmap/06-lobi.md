# Faz 6 — Lobi sistemi ve eşzamanlı lobiler (istek 9)

> **Durum: uygulandı, Fusion/Photon kısmı doğrulanmadı** (dal `phase-06-lobi`). Lobi/Photon imzaları SDK'dan doğrulanamadı: `Zvezda > Report Fusion API` ile `FusionApi.txt` üretilip gönderilmeli. Ayrıntı: docs/setup.md bölüm 3, kullanıcı kontrol listesi: docs/playtest/06-lobi.md.

## Amaç
Elle oturum adı yazmak yerine: oyun listesi (lobi tarayıcısı), oda kurma, odaya katılma, oda içi hazırlık (blok seçimi, hazır, başlat). Aynı anda birçok oda ve birçok ayrı maç, birbirine karışmadan.

## Neden bu sırada
Ana menü kabuğu faz 5'te kuruldu; lobi onun "Çok Oyunculu" kolu. Blok seçimi (faz 4) odada yapılır. Eşzamanlı lobiler gateway'in kalıcı MCP havuzuna (faz 2) dayanıyor.

## Tasarım notları
- Fusion'da her oda ayrı bir **oturum**. Oturum listesi için `NetworkRunner.JoinSessionLobby(SessionLobby.ClientServer)` ve `INetworkRunnerCallbacks.OnSessionListUpdated`. Bugün projede `SimulationBehaviour` + `IPlayerJoined` kullanılıyor; liste için `INetworkRunnerCallbacks` uygulayan bir bileşen gerekir. **İmzaları SDK kaynağından doğrula**, bellekten yazma.
- Aynı Photon App Id'yi başkaları da kullanıyorsa (sınıfta diğer öğrenciler) lobi listenize başkalarının oyunları düşer: benzersiz özel lobi adı ve sürüm dizesi ("zvezda-{sürüm}") kullan; Fusion'daki alan adlarını SDK'da doğrula.
- Oda özellikleri (oturum özellikleri): harita boyutu/tohumu, blok yuvaları, maç başladı mı. Tarayıcı başlamış odaları gizler ya da "oyunda" gösterir.
- Gateway tarafı: eşleştirme kimliği olarak kullanıcının yazdığı oda adı değil, odanın benzersiz kimliği (temizlenmiş). Oturum belirteci zaten oyuncu başına; havuz sınırı faz 2'den.
- Şifreli oda yalnızca "nazik kapı"dır (istemci tarafı); güvenlik olarak sunma.

## Plan
1. `RunnerCallbacks` bileşeni (tüm `INetworkRunnerCallbacks` yöntemleri; yalnızca oturum listesi, bağlantı kopması ve kapanma yönlendirilir).
2. Lobi bağlantısı: menüden "Çok Oyunculu" → lobiye bağlan → liste. Yenile, ping ve bölge göster, durum etiketleri (bekliyor / dolu / oyunda).
3. Oda kur: ad (otomatik öneri), harita boyutu ve tohum (faz 9'dan sonra gerçek, şimdilik yer tutucu), isteğe bağlı şifre, azami oyuncu 2. Oda içi ekran: oyuncu listesi, blok seçimi (faz 4), "hazır", ev sahibi için BAŞLAT (iki oyuncu hazır).
4. Ayrılma ve kopma: odadan ayrılma boşalttığı yuvayı açar; ev sahibi giderse oda kapanır ve diğeri bilgilendirilir; maç içi kopmada diğer oyuncu kazanır (mevcut davranış korunur).
5. **Eşzamanlılık:** (a) oyun tarafında statik kayıtlar (`World`, `PlayerAgent.Local`) süreç başına tek maç için tasarlı; bir istemci aynı anda tek odada olur, bu yeterli. (b) Gateway: N eşzamanlı maç için yük testi (ör. 20 sahte oturum, her biri sorular sorar): zaman aşımı yok, havuz sınırı çalışıyor, oturumlar birbirinin verisini göremiyor (mevcut izolasyon testleri çoğaltılır). (c) Aynı bilgisayarda 4 pencere = 2 oda aynı anda oynanabilmeli.
6. Dokümanlar: `docs/setup.md` lobi kullanımı, Photon CCU/ücretsiz plan sınırları, sorun giderme.

## Kabul kriterleri
- Oda kur / listede gör / katıl / hazır / başlat akışı iki pencerede çalışıyor; başlamış oda listede "oyunda".
- İki ayrı oda aynı anda ayrı maç oynuyor; bir odadaki AI diğerinin durumunu göremiyor (testle ve elle).
- Gateway yük testi geçiyor; havuz TTL/sınır testleri yeşil.
- Özel lobi adı sayesinde başka projelerin odaları listede görünmüyor.

## Riskler
- Bu fazın büyük kısmı gerçek Fusion/Photon'a bağlı; bu ortamda yalnızca tip denetimi yapılır. İlk Unity derlemesinde birkaç imza düzeltmesi beklenir. Kullanıcıdan derleme hatalarını iste.
- Photon ücretsiz plan eşzamanlı kullanıcı sınırı (SDK/Panel'den doğrula).

## Oynama kontrol listesi
4 pencere aç: A ve B bir odada, C ve D başka odada; ikisini aynı anda oyna; listeler doğru mu, "oyunda" etiketi, ayrılma ve kopma, AI panelleri karışmıyor mu.

## PROMPT
```text
Zvezda reposunda (https://github.com/baturdincer/Zvezda) çalışıyorsun. Önce docs/roadmap/00-ortak-kurallar.md ve docs/roadmap/06-lobi.md dosyalarını oku ve uygula. Dalın: phase-06-lobi. Faz 2, 4 ve 5 tamamlanmış olmalı; değilse dur ve söyle.

Görev: elle oturum adı yerine lobi sistemi yap ve eşzamanlı lobileri destekle. Ana menüdeki 'Çok Oyunculu' kolu: Fusion oturum listesi (JoinSessionLobby + OnSessionListUpdated için INetworkRunnerCallbacks uygulayan bileşen; İMZALARI SDK KAYNAĞINDAN DOĞRULA, bellekten yazma, doğrulayamazsan stub'ı güncelle ve raporla), oda tarayıcısı (ad, bölge/ping, doluluk, durum: bekliyor/oyunda), oda kur (ad, harita boyutu/tohum yer tutucu, isteğe bağlı şifre -yalnızca nazik kapı olarak belirt-), oda içi ekran (oyuncular, blok seçimi, hazır, ev sahibi BAŞLAT), ayrılma ve kopma kuralları (ev sahibi giderse oda kapanır; maç içi kopmada diğeri kazanır). Başka projelerin odalarıyla karışmamak için benzersiz özel lobi adı/sürüm dizesi kullan. Gateway eşleştirme kimliği kullanıcının yazdığı ad değil odanın benzersiz kimliği olsun.

Eşzamanlılık: iki ayrı oda aynı anda oynanabilmeli (4 pencere, aynı bilgisayar). Gateway için N eşzamanlı oturum yük testi yaz (zaman aşımı yok, havuz sınırı, oturum izolasyonu çoğaltılmış testlerle). Rapor: doğrulananlar (Python testleri), doğrulanmayanlar (Fusion/Photon kısmı), benden beklenen adımlar.
```
