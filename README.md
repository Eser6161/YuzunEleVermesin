# Yüzün Ele Vermesin

Duygu içeren kelimeleri **beden diliyle** anlattığın Tabu benzeri bir oyun. Yapay zekâ kameradan yüzünü izler: yasak duyguyu yüzünle ele verirsen BİİP, eksi puan. "Ters Yüz" kartlarında ise istenen duyguyu göstermek bonus kazandırır.

Atatürk Üniversitesi, Yazılım Mühendisliği bitirme projesi: Furkan Bülbül, Eser Kasımfırtına.

## Kurulum (Windows, bir kez)

Gerekenler: **Unity 6000.6.2f1** (Unity Hub'dan, sürüm aynı olmalı), **Python 3.14** ve bir webcam. Komutları bu klasörde açılmış bir PowerShell penceresinde çalıştır.

1. Python ortamını tam olarak bu yola kur. Yol uzun olursa MediaPipe yüklenmiyor, başlatma betikleri de burayı arıyor:

```powershell
python -m venv C:\tabuvenv
C:\tabuvenv\Scripts\python.exe -m pip install -r Tools\requirements.txt
```

2. Unity Hub > **Add > Add project from disk** > bu klasörün içindeki **`Unity`** klasörünü seç. İlk açılış uzun sürer, Unity kendi dosyalarını yeniden oluşturur.
3. Sahne kendiliğinden gelmezse `Assets/Scenes/TabuGame` sahnesine çift tıkla.

## Oynama

1. Kamera köprüsünü başlat (yüzünün algılandığını gösteren pencere açılır, `q` ile kapanır):

```powershell
powershell -ExecutionPolicy Bypass -File .\Tools\start_bridge.ps1 -Preview
```

2. Unity'de **Play**'e bas, menüden **Oyuna başla**.
3. Nötr yüzle kalibre et, turu başlat.

Kameran yoksa Ayarlar'dan kamerayı kapat: yüz, kaydırıcılarla simüle edilir. Görüntü kaydedilmez ve bilgisayardan çıkmaz.

## Kurallar

| Olay | Puan |
|---|---|
| Doğru tahmin | +10 |
| Ters Yüz kartında istenen duyguyu göstermek | +5 |
| Tur boyunca beden dilini iyi kullanmak | +3 |
| Yasak duyguyu yüzünle ele vermek (BİİP), 3 kez olursa kart yanar | −3 |
| Konuşmak ya da sessizce dudak oynatmak, kart hemen yanar | −3 |
| Pas | −2 |
| Uzun süre hareketsiz kalmak | −1 |

Kartlar oyun içindeki **Kart paketi** ekranından değiştirilir. Kendi paketin yalnızca senin bilgisayarında durur; herkese gidecek kartlar `Core/Cards.cs` içindeki `DefaultTurkish` listesindedir.

## Klasörler

| Klasör | İçerik |
|---|---|
| `Unity/Assets/Scripts/Core` | Oyun kuralları ve analiz, saf C# (Unity'den bağımsız) |
| `Unity/Assets/Scripts/UnityGlue` | Arayüz, sesler, 3B avatar, kamera verisini alan kısım |
| `Tools` | Kamera köprüsü (MediaPipe, yerel UDP), veri toplama, model eğitimi |
| `Core.Tests` | Otomatik testler |

## Testler (isteğe bağlı, .NET 10 SDK ister)

```powershell
dotnet run --project Core.Tests
```

## Duygu modelini yeni veriyle eğitme

1. Her kişi kendi kaydını alır (yaklaşık 2,5 dakika). Görüntü değil, yalnızca yüz ölçümleri `Tools\data` klasörüne yazılır. Bu klasör GitHub'a **gönderilmez**:

```powershell
powershell -ExecutionPolicy Bypass -File .\Tools\start_collect.ps1 -Name isim
```

2. Modeli üret ve oyuna kopyala:

```powershell
C:\tabuvenv\Scripts\python.exe Tools\analyze.py --export (Get-ChildItem Tools\data\*.csv).FullName
```

```powershell
Copy-Item Tools\emotion_model.json Unity\Assets\Resources\emotion_model.json
```

Şu anki model tek kişinin verisiyle eğitildi, başkalarında daha kötü çalışabilir.

## Birlikte çalışırken

- Başlamadan önce **Pull**, bitince **Commit** ve **Push**.
- `TabuGame.unity` sahnesini aynı anda ikiniz değiştirmeyin, birleştirmesi zordur.
- Yeni bir dosyanın yanındaki `.meta` dosyasını da mutlaka commit'leyin.
