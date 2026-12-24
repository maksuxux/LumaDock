# LumaDock

**Windows 11 x64** · C# · WinForms · .NET Framework 4.8 · Русский интерфейс

![LumaDock with music and audio controls](media/Dock.png)

[Download / Скачать](https://github.com/maksuxux/LumaDock/releases/latest) · [Русский](#русский) · [Gallery / Галерея](Gallery.md) · [Build / Сборка](BUILD.md)

Control a track, turn down one app or check GPU load without leaving your desktop. Drag the six dots on the left to move the dock to the top or bottom of any monitor.

| Music · Музыка | Mixer · Микшер | System · Система |
| --- | --- | --- |
| ![Music](media/Music.png) | ![Mixer](media/Mixer.png) | ![System](media/System.png) |

### Get started

Choose **Setup** for a per-user installation or run the standalone EXE from a permanent folder. Both use the same profile. The interface is in Russian. NVIDIA sensors require NVML support in your driver.

- Scroll over the music controls to adjust volume. Use the mixer to change just one app.
- Open the clipboard panel and select **Включить историю** to start collecting clips. Even pinned items disappear on exit.
- Before sharing your screen, press **Ctrl + Alt + F9**. A shield replaces the logo. Stream mode hides private panels and track details and pauses clipboard collection. The microphone stays in its current state.

## Русский

LumaDock собирает управление музыкой, громкостью приложений и микрофоном в одной панели. Потяните за шесть точек слева, чтобы перенести её на другой монитор или к верхнему краю экрана.

### Первый запуск

Скачайте установщик **Setup** или сохраните отдельный EXE в постоянной папке. Обе версии используют общий профиль. Для датчиков NVIDIA нужна поддержка NVML в драйвере.

- Крутите колёсико над плеером, чтобы изменить громкость. В микшере можно сделать тише только игру.
- Откройте буфер и нажмите **Включить историю**. При выходе история очищается вместе с закреплёнными записями.
- Перед стримом нажмите **Ctrl + Alt + F9**. Значок щита означает, что док скрыл личные разделы и данные трека и приостановил сбор копий. Микрофон выключается отдельно.

| Keys | Action | Действие |
| --- | --- | --- |
| Ctrl + Alt + Space | Toggle dock | Показать или скрыть панель |
| Ctrl + Alt + M | Music | Музыка |
| Ctrl + Alt + V | Clipboard | Буфер обмена |
| Ctrl + Alt + K | Launcher and calculator | Поиск программ и калькулятор |
| Ctrl + Alt + F8 | Toggle default microphone | Включить или выключить основной микрофон |
| Ctrl + Alt + F9 | Toggle stream mode | Режим стрима |

[Инструкция](README.txt) · [Обновление и удаление](installer/README.md)

## Development

On Windows with the .NET SDK and .NET Framework 4.8 Developer Pack, run the following command from the project root.

```powershell
dotnet build src/LumaDock.csproj -c Release
```

Output is in `src/bin/Release/net48/`. See [BUILD.md](BUILD.md) for Linux cross-compilation, mock tests and manual Windows checks.
