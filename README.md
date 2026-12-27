# 🐠 Aquarium (Akvaryum)

A small pixel aquarium that sits on top of your taskbar. The fish live with your computer: **the water gets cloudy as the computer heats up, and algae grows as the disk fills up.**

No installation needed: it runs with the PowerShell and .NET that come with Windows. A sibling of [Saksı](https://github.com/HQPE/ai-projects-masaustu-bitki) (plant) and [Simit](https://github.com/HQPE/ai-projects-masaustu-kedi) (cat).

> The menus are in Turkish. This page gives the English meaning.

![Clean, with algae, cloudy, and a visit from Loki](docs/akvaryum.png)

## ⚡ How to use

Double-click **`Akvaryum.vbs`**. The aquarium appears at the bottom right, on top of the taskbar.

- **Feed:** click the water and the fish come together.
- **Move:** drag and drop; it snaps when it gets close to the taskbar.
- **Menu:** right-click the aquarium or the fish icon at the bottom right. To close it, choose **Çıkış** (Exit).

> `Akvaryum.bat` does the same thing, but opens a console window for a moment.

## 🌊 What changes the water and the algae?

| | Clean | Worst |
|---|---|---|
| **Water** | Below 60 °C and low processor load | 85 °C, or 95% load all the time |
| **Algae** | Half of the Windows disk is free | The disk is 97% full |

- **Temperature:** It is read from the NVIDIA graphics card (`nvidia-smi`) and the Windows heat sensor. Many computers don't tell Windows the real temperature, so **processor load** also counts. The water follows the worse of the two.
- On a laptop running on battery, the graphics card is not checked, to save power.
- In cloudy water the fish slow down and swim near the surface. Nobody dies.
- To clean the algae, free some disk space; the option in the menu opens the Windows storage settings. To see what takes up space: [Disk Map](https://github.com/HQPE/ai-projects-disk-map).

## 🐾 Loki

Now and then a gray paw dips into the water and the fish swim away. If you don't want to wait, choose **Loki'yi çağır** (Call Loki) in the menu.

## ⚙️ Menu

Width (you can use the whole taskbar), size, number of fish, always on top, clicks go through, start with Windows, reset position. **Suyu bulandır** (Make the water cloudy) shows the cloudy look for 15 seconds.

The aquarium hides when a full-screen game or movie opens. Settings are saved in `%APPDATA%\AkvaryumMasaustu\ayarlar.txt`, errors go to `akvaryum-hata.log`. Nothing is sent to the internet.

## 🧠 How does it work?

- `akvaryum.ps1` builds `Akvaryum.cs` at start with the C# compiler that comes with Windows.
- The window is half transparent and doesn't take focus.
- All drawings are made with code, without image files.

## License

MIT
