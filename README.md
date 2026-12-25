<div align="center">

# sektxnt vk music

**VK Музыка и Видео на рабочем столе — без рекламы, с кнопкой скачивания любого трека**

[![Latest release](https://img.shields.io/github/v/release/sektxnt/sektxnt-vk-music?style=for-the-badge&color=0077ff&labelColor=1c1c24)](https://github.com/sektxnt/sektxnt-vk-music/releases/latest)
[![Build](https://github.com/sektxnt/sektxnt-vk-music/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/sektxnt/sektxnt-vk-music/actions/workflows/build.yml)
![Platform](https://img.shields.io/badge/Windows%2010%2F11-x64-0077ff?style=for-the-badge&labelColor=1c1c24)
![.NET](https://img.shields.io/badge/.NET%2010-WinForms%20%2B%20WebView2-512bd4?style=for-the-badge&labelColor=1c1c24)
![License](https://img.shields.io/badge/License-MIT-green?style=for-the-badge&labelColor=1c1c24)

[**Скачать для Windows**](https://github.com/sektxnt/sektxnt-vk-music/releases/latest/download/sektxnt-music.exe) · [Туториал](TUTORIAL.md) · [Скриншоты](#скриншоты) · [Как это работает](#как-это-работает)

</div>

![sektxnt music — плейлист с кнопкой скачивания](screenshots/main.png)

---

## Что это

**sektxnt vk music** (он же *sektxnt music*) — портативный десктоп-клиент **ВКонтакте: ВК Музыки и Видео** для Windows **без рекламы**. Это окно с сайтом ВК (`vk.ru/audio`) на движке WebView2 — выглядит и работает как обычная VK Музыка, реклама вырезана из музыки и из видео, а **в каждой строке трека есть кнопка скачивания**:

- списки треков (Главная, Моя музыка, Обновления, Радио);
- поиск;
- плейлисты и чужие подборки;
- строка играющего трека.

Наводишь курсор на строку — рядом с названием появляется иконка **↓**. Нажал — трек скачивается в `C:\Users\<имя>\Downloads\VkMusicPortable_Downloads` с именем **`Артист - Название.mp3`**.

## Возможности

- **Кнопка скачивания в каждой строке** — появляется при наведении, не мешает управлению плеером и не запускает воспроизведение.
- **Индикация прямо на кнопке**: загрузка (с процентом), готово (зелёная галочка, путь в подсказке), ошибка (красная иконка, причина в подсказке).
- **Работает без воспроизведения** — ссылка на трек запрашивается у VK через `al_audio.php` в контексте страницы (с твоими cookies), плюс перехватываются уже полученные плеером ссылки из сетевых запросов.
- **Устойчивость к мёртвым CDN-зеркалам VK** — если хост из ссылки не отвечает, кнопка автоматически пробует другие зеркала `cs*.vkuseraudio.ru` и следует редиректам на `psv4.vkuseraudio.net`.
- **Понимает HLS (m3u8)** — плейлист разрешается в медиа-сегмент и скачивается одной кнопкой.
- **Оригинальная иконка VK Музыки** — и у окна в панели задач, и у exe-файла.
- **Без рекламы — и музыка, и видео**: рекламные хосты VK/Яндекс/Google заблокированы, рекламные блоки на странице скрыты — музыка и видео ВК работают без рекламных вставок.
- **Ничего не надо настраивать** — вход в VK прямо в окне, настройки сохраняются в профиле WebView2.
- **По-русски и без лишнего** — один exe, никаких установщиков, фоновых служб и аккаунтов.

### Поиск и ключевые слова

**Русский:** ВК Музыка скачать для ПК без рекламы · ВКонтакте музыка и видео без рекламы · скачать музыку из ВК · клиент ВК Музыки для Windows · проигрыватель ВК без рекламы · скачивание треков ВК · vk music downloader.

**English:** VK Music desktop client for Windows without ads · vk.com music downloader · download VK tracks as mp3 · VK Video without ads · portable VK Music player · WebView2 VK wrapper.
- **Один exe** — self-contained .NET 10, зависит только от WebView2 Runtime (встроен в Windows 11, на Windows 10 — общеизвестный Evergreen Runtime).

## Скачать и запустить

1. Скачай последний [`sektxnt-music.exe`](https://github.com/sektxnt/sektxnt-vk-music/releases/latest/download/sektxnt-music.exe).
2. Запусти. Если SmartScreen спросит про неподписанное приложение — **Подробнее → Выполнить в любом случае**.
3. Войди в VK прямо в окне (если ещё не залогинен).
4. Перейди в **Музыка**, наведи курсор на трек и нажми **↓**.

Файлы появятся в `C:\Users\<имя>\Downloads\VkMusicPortable_Downloads\`. Текущие загрузки прогресс не блокируют — можно качать несколько треков подряд.

Подробный гайд — в [TUTORIAL.md](TUTORIAL.md).

## Скриншоты

Строка трека при наведении — иконка скачивания сразу после названия:

![Кнопка скачивания в строке трека](screenshots/download-button.png)

Главная страница VK Музыки в окне приложения (иконка VK Музыки в заголовке окна):

![Главная страница](screenshots/home.png)

## Сборка из исходников

Требования: **Windows 10/11 x64**, **.NET 10 SDK** (и WebView2 Runtime для запуска).

```powershell
dotnet publish "src/sektxnt-music/sektxnt music.csproj" -c Release
```

Готовый exe: `src\sektxnt-music\bin\Release\net10.0-windows\win-x64\publish\sektxnt music.exe`.

## Как это работает

Приложение — WinForms-окно с `WebView2`, открывающее `https://vk.com/audio` (редиректит на `vk.ru/audio`). В страницу через `AddScriptToExecuteOnDocumentCreatedAsync` инжектится скрипт загрузки:

1. **Поиск строк треков** — по атрибуту `data-audio-id` (актуальная разметка VK 2026: компонент `AudioCell`, 54+ строк на странице). В каждой строке определяется название (`a[href^="/audio"]`), артист (`a[href^="/artist/"]` или `a[href*="performer=1"]`) и длительность.
2. **Кнопка** — SVG-иконка вставляется в flex-строку трека перед блоком длительности; показывается по hover через CSS, клики не всплывают к плееру.
3. **Получение ссылки** — перехват `JSON.parse` / `XMLHttpRequest` / `fetch` собирает медиа-URL, которые плеер получает в ответах VK (привязка по `owner_id_audio_id`). Если ссылки ещё нет — в контексте страницы отправляется `POST /al_audio.php` с `act=reload_audio&ids=<id>`.
4. **Скачивание** — `fetch` в браузерном контексте (с перебором зеркал `cs*.vkuseraudio.ru` и разрешением `.m3u8` в сегмент), прогресс по `content-length`. Байты уходят в C# как base64 через `postMessage`; потоковый обработчик `sektxnt_blob` пишет файл. Для случаев, где браузерный `fetch` не может (например, CORS), остаётся резервный путь: C# `HttpClient` с тем же перебором зеркал.
5. **Имя файла** — `Артист - Название.mp3` с очисткой недопустимых символов; при совпадении имени добавляется ` (2)`, ` (3)` и т.д.

## Структура репозитория

```
.
├── README.md
├── llms.txt                   # краткое описание для LLM/поисковиков
├── TUTORIAL.md
├── LICENSE
├── screenshots/                 # скриншоты для README
└── src/
    └── sektxnt-music/
        ├── Program.cs           # точка входа
        ├── MainForm.cs          # окно, WebView2, инжект-скрипт, загрузка
        ├── sektxnt music.csproj # .NET 10, win-x64, self-contained
        └── app.ico              # оригинальная иконка VK Музыки
```

## Частые вопросы

**Куда сохраняются треки?**
`C:\Users\<имя>\Downloads\VkMusicPortable_Downloads`. Чтобы изменить папку — поправь `DownloadDir` в `src/sektxnt-music/MainForm.cs` и пересобери.

**Трек не скачивается, что смотреть?**
Лог: `%LOCALAPPDATA%\VkMusicPortable\sektxnt_music.log` — там видны запрос ссылки, выбранное зеркало и ошибка. Если страница обновила разметку и кнопок нет — в логе будет `page ready: rows=0`, а дамп страницы (`%LOCALAPPDATA%\VkMusicPortable\dom_full.html`) поможет подобрать новые селекторы.

**Это официальный клиент?**
Нет, неофициальный. «VK Музыка» и иконка принадлежат VK. Скачивай только то, что тебе разрешено.

## Поддержи проект

Если приложение полезное — поставь ⭐ и поделись ссылкой: чем больше звёзд и упоминаний, тем выше репозиторий в поиске GitHub и тем больше людей о нём узнают.

## Лицензия

[MIT](LICENSE) © 2026 sektxnt