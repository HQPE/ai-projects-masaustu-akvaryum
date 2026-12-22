# 🐠 ai-projects-masaustu-akvaryum: Akvaryum

Görev çubuğunun üstünde duran küçük bir piksel akvaryum. Balıklar bilgisayarınla birlikte yaşar: **bilgisayar ısındıkça su bulanır, disk doldukça yosun artar.**

Kurulum gerektirmez: Windows'ta hazır gelen PowerShell ve .NET ile çalışır. [Saksı](https://github.com/HQPE/ai-projects-masaustu-bitki) ve [Simit](https://github.com/HQPE/ai-projects-masaustu-kedi)'in kardeşi.

![Temiz, yosunlu, bulanık ve Loki'nin ziyareti](docs/akvaryum.png)

## ⚡ Kullanım

**`Akvaryum.vbs`** dosyasına çift tıkla. Akvaryum sağ altta, görev çubuğunun üstünde belirir.

- **Yem ver:** suya tıkla, balıklar toplanır.
- **Taşı:** sürükleyip bırak; görev çubuğuna yaklaşınca yapışır.
- **Menü:** akvaryuma ya da sağ alttaki balık simgesine sağ tıkla. Kapatmak için **Çıkış**.

> `Akvaryum.bat` de aynı işi yapar ama bir an konsol penceresi açar.

## 🌊 Su ve yosun neye göre değişir?

| | Temiz | En kötü hali |
|---|---|---|
| **Su** | 60 °C altı ve düşük işlemci yükü | 85 °C ya da sürekli %95 yük |
| **Yosun** | Windows diskinin yarısı boş | Disk %97 dolu |

- **Sıcaklık:** NVIDIA ekran kartından (`nvidia-smi`) ve Windows'un ısı sensöründen okunur. Birçok bilgisayar Windows'a gerçek sıcaklığı bildirmez; bu yüzden **işlemci yükü** de hesaba katılır. İkisinden hangisi kötüyse su ona uyar.
- Dizüstü pildeyken ekran kartı sorgulanmaz, boşuna pil harcanmaz.
- Su bulanınca balıklar yavaşlar ve yüzeye yaklaşır. Kimse ölmez.
- Yosunu temizlemenin yolu diskte yer açmaktır; menüdeki seçenek Windows'un depolama ayarlarını açar. Neyin yer kapladığını görmek için: [Disk Haritası](https://github.com/HQPE/ai-projects-disk-map).

## 🐾 Loki

Arada bir gri bir pati suya dalar ve balıklar kaçışır. Beklemek istemezsen menüden **Loki'yi çağır**.

## ⚙️ Menü

Genişlik (bütün görev çubuğu dahil), boyut, balık sayısı, her zaman üstte, tıklamalar içinden geçsin, Windows açılınca başlat, konumu sıfırla. **Suyu bulandır** seçeneği bulanık hali 15 saniye gösterir.

Tam ekran oyun veya film açılınca akvaryum gizlenir. Ayarlar `%APPDATA%\AkvaryumMasaustu\ayarlar.txt` dosyasında saklanır, hatalar `akvaryum-hata.log` dosyasına yazılır. İnternete hiçbir şey gönderilmez.

## 🧠 Nasıl çalışır?

- `Akvaryum.cs`, Windows'ta hazır gelen C# derleyicisiyle `akvaryum.ps1` tarafından açılışta derlenir.
- Pencere yarı saydamdır ve odak çalmaz.
- Bütün çizimler dosya kullanmadan kodla üretilir.

## Lisans

MIT
