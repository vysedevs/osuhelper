<p align="center">
  <img src="assets/osu-helper-icon.png" alt="osu!helper icon" width="84" height="84" />
</p>

<h1 align="center">osu!helper</h1>

<p align="center">
  Intelligent osu! skill analyzer, beatmap recommender, local <code>.osr</code> replay inspector, and borderless TopMost in-game overlay for Windows.
</p>

<p align="center">
  <strong><a href="#english">English</a></strong> • <strong><a href="#русский">Русский</a></strong>
</p>

---

<a id="english"></a>

## English

### Overview
**osu!helper** is a compact Windows desktop companion app for **osu!** built with **.NET 8 (WPF + WebView2)**, **React + TypeScript + Tailwind CSS + Framer Motion**, and a native **TopMost Win32 overlay**.

### Key Features
- **8-Skill Player Profile & Radar (`SkillAnalyzer`):** Analyzes your top-100 scores from **osu! API v2** (accounting for `NM`, `HD`, `HR`, `DT/NC`, `EZ`, `FL` mod math and beatmap attributes) across 8 skills from **0 to 100**:
  - *Jump Aim*, *Flow Aim*, *Speed*, *Stamina*, *Accuracy & Rhythm*, *Reading*, *Finger Control*, *Consistency*
  - Interactive 8-axis SVG skill radar chart, progress bars, strength tags, and personalized training tips.
- **Smart Beatmap Recommender (`BeatmapRecommender`):**
  - **Comfort Farm:** maps at `95–102%` of your comfort difficulty suited to your strongest skills.
  - **Train Weaknesses:** targets your lowest 1–2 skills with `+5–10%` focused challenge.
  - **Warm-up Plan:** generates an ordered 3-stage progression chain before your main session.
  - Direct `osu://b/{id}` launch buttons and `.osz` downloads via **Nerinyan** / **Mino** mirrors.
- **Local `.osr` Replay Inspector (`ReplayInspector`):**
  - Binary `.osr` parser with LZMA frame decompression (`SharpCompress`) and `.osu` hit-object matching.
  - Calculates **Unstable Rate (UR)**, **Early vs Late Hit Error** scatter timeline & histogram, miss/choke pattern detection (*Stream*, *Burst*, *Jump*, *Slider*), and AI-coach advice.
- **Online / Offline Live Session Tracker:**
  - Automatically checks connectivity to `osu.ppy.sh`.
  - **Online:** records session scores exclusively via **osu! API v2** (`/users/{id}/scores/recent`) enriched with UR from matching `.osr` replays.
  - **Offline:** saves records locally to `%APPDATA%\osu!helper\offline_scores.json` and restores today's offline plays.
  - Detects 3 consecutive accuracy drops and shows a gentle fatigue/tilt alert.
- **Borderless In-Game Overlay & Coach Toasts (`OverlayService`):**
  - Native WPF transparent `TopMost` overlay positioned above `osu!` (`SetWinEventHook` + `SetWindowPos(HWND_TOPMOST)` + `WS_EX_NOACTIVATE` + `WS_EX_TRANSPARENT` click-through when collapsed).
  - Global hotkey (**`F9`** or **`Shift+Tab`**, customizable in Settings) and automatic Exclusive Fullscreen detection with one-click Borderless fix in `osu!.<User>.cfg`.
  - 6-second bottom-right toast notifications after completed plays.
- **Bilingual UI & Tray Integration:** Switch between **English** (default) and **Russian**, plus a close confirmation modal (*Minimize to tray* vs *Exit completely* with *Remember my choice*).

### Solution Architecture
- `src/OsuHelper.Core` — domain models, OAuth 2.0 `OsuApiV2Client`, `SkillAnalyzer`, `BeatmapRecommender`, `ReplayInspector`, `SessionTracker`, `L10n`.
- `src/OsuHelper.Infrastructure` — DPAPI settings store, `OfflineScoreStore`, `OsuPathDetector`, `OsuDatabaseReader` (`osu!.db` / `scores.db`), `OsuConfigHelper`, `OsuMemoryAndWatcher`, Win32 `NativeMethods`, `GlobalHotkeyService`, `ForegroundZOrderWatcher`.
- `src/OsuHelper.App` — WPF + `WebView2` host, `WebBridge` JSON-RPC layer, `OverlayWindow`, `ToastWindow`, system tray, and `Costura.Fody` packaging.
- `src/frontend` — React 18, TypeScript, Tailwind CSS, Framer Motion dashboard UI.
- `src/OsuHelper.Tests` — xUnit unit tests.

### Download (Prebuilt Windows x64 & Linux AppImage)
Grab the latest archive from [**GitHub Releases**](https://github.com/vysedevs/osuhelper/releases/latest):
- **Windows:**
  - `osu-helper-v1.0.0-win-x64-standalone.zip` — standalone build (includes .NET 8, **no extra runtime required**).
  - `osu-helper-v1.0.0-win-x64-dotnet8-required.zip` — compact build (~1.85 MB, requires [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)).
- **Linux (`x86_64` AppImage):**
  - `osu-helper-*-linux-x86_64.AppImage` — standalone AppImage (run `chmod +x osu-helper-*.AppImage && ./osu-helper-*.AppImage`; requires `libwebkit2gtk-4.1` and `libfuse2` on Ubuntu 24.04+). Automatically checks **osu-winello / Wine / Lutris / osu!lazer** folders and opens a floating companion overlay window (`Wayland/X11` safe; native notifications via `libnotify`).

> On Windows: requires Windows 10/11 (x64) and Microsoft Edge WebView2 Runtime (preinstalled on Windows 10/11). Unzip and launch `osu!helper.exe`.

### Build from Source — Prerequisites
- Windows 10 / 11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (and .NET 8 Desktop Runtime to run)
- [Node.js](https://nodejs.org/) (v18+ / v20+)
- Microsoft Edge WebView2 Runtime (preinstalled on Windows 10/11)
- An osu! OAuth 2.0 application (`Client ID` & `Client Secret` from your osu! account settings)

### Setup & Build
1. **Seal your osu! OAuth 2.0 credentials locally** (generates a gitignored `EmbeddedCredentialsVault.Local.cs` encrypted via AES-256-CBC + XOR):
   ```powershell
   .\tools\Seal-ClientSecret.ps1 -ClientId "YOUR_CLIENT_ID" -ClientSecret "YOUR_CLIENT_SECRET"
   ```
2. **Build the React frontend:**
   ```powershell
   cd src/frontend
   npm install
   npm run build
   cd ../..
   ```
3. **Build, test, or publish a single-file `.exe` (with `Costura.Fody`):**
   ```powershell
   dotnet build -c Release
   dotnet test -c Release --no-build
   dotnet publish src/OsuHelper.App/OsuHelper.App.csproj -c Release -r win-x64 --no-self-contained -p:PublishSingleFile=true -o publish/win-x64
   ```

> **Note:** To display the overlay on top of osu!, set osu! to **Borderless** window mode (`Fullscreen = 0`).

---

<a id="русский"></a>

## Русский

### Описание
**osu!helper** — компактное десктопное приложение для Windows для ритм-игры **osu!** на базе **.NET 8 (WPF + WebView2)**, **React + TypeScript + Tailwind CSS + Framer Motion** и нативного **TopMost-оверлея** поверх игры.

### Основные возможности
- **Профиль игрока и оценка 8 навыков (`SkillAnalyzer`):** Загружает топ-100 скоров через **osu! API v2** (с учётом модов `NM`, `HD`, `HR`, `DT/NC`, `EZ`, `FL` и атрибутов карт) и оценивает 8 навыков по шкале **0–100**:
  - *Jump Aim*, *Flow Aim*, *Speed*, *Stamina*, *Accuracy & Rhythm*, *Reading*, *Finger Control*, *Consistency*
  - Интерактивная 8-осевая радар-диаграмма (паутинка), прогресс-бары, теги сильных сторон и персональные рекомендации.
- **Умный подбор карт (`BeatmapRecommender`):**
  - **Комфортный фарм:** карты в диапазоне `95–102%` от комфортной сложности под сильные стороны игрока.
  - **Прокачка слабых мест:** прицельные тренировки под 1–2 самых проседающих навыка (`+5–10%` нагрузки).
  - **План разминки (Warm-up):** цепочка из 3 карт с плавным ростом сложности.
  - Кнопки быстрого запуска `osu://b/{id}` и скачивания `.osz` через зеркала **Nerinyan** / **Mino**.
- **Инспектор `.osr` реплеев (`ReplayInspector`):**
  - Бинарный парсер `.osr` (LZMA-распаковка фреймов через `SharpCompress`) и сопоставление с `.osu`.
  - Расчёт **Unstable Rate (UR)**, график **Early / Late Hit Error**, поиск срывов по типам паттернов (*Стрим*, *Бёрст*, *Джамп*, *Слайдер*) и вердикт ИИ-тренера.
- **Онлайн / Офлайн Live Session Tracker:**
  - Автоматически проверяет доступность `osu.ppy.sh`.
  - **Онлайн:** учитывает скоры сессии исключительно через **osu! API v2** (`/users/{id}/scores/recent`), подтягивая UR из локального `.osr`.
  - **Офлайн:** при отсутствии интернета сохраняет рекорды в `%APPDATA%\osu!helper\offline_scores.json` и восстанавливает их при запуске.
  - Предупреждает о возможной усталости/тильте при падении точности 3 карты подряд.
- **Внутриигровой оверлей и Toast-уведомления (`OverlayService`):**
  - Нативное прозрачное `TopMost` окно поверх osu! в режиме Borderless (`SetWinEventHook` + `SetWindowPos(HWND_TOPMOST)` + `WS_EX_NOACTIVATE` + клик-сквозной режим `WS_EX_TRANSPARENT` в свёрнутом виде).
  - Горячая клавиша (**`F9`** или **`Shift+Tab`**, настраивается), проверка эксклюзивного полноэкранного режима и кнопка включения Borderless в `osu!.<User>.cfg` в один клик.
  - Всплывающие уведомления в правом нижнем углу экрана (6 секунд) после каждой карты.
- **Два языка и системный трей:** Переключение **English** (по умолчанию) / **Русский**, а также диалог при нажатии на крестик (*Свернуть в трей* / *Закрыть полностью* с галочкой *Запомнить выбор*).

### Архитектура решения
- `src/OsuHelper.Core` — модели, OAuth 2.0 `OsuApiV2Client`, `SkillAnalyzer`, `BeatmapRecommender`, `ReplayInspector`, `SessionTracker`, `L10n`.
- `src/OsuHelper.Infrastructure` — хранилище настроек, `OfflineScoreStore`, `OsuPathDetector`, `OsuDatabaseReader` (`osu!.db` / `scores.db`), `OsuConfigHelper`, `OsuMemoryAndWatcher`, Win32 `NativeMethods`, `GlobalHotkeyService`, `ForegroundZOrderWatcher`.
- `src/OsuHelper.App` — WPF + `WebView2`, мост `WebBridge`, `OverlayWindow`, `ToastWindow`, трей и упаковка зависимостей через `Costura.Fody`.
- `src/frontend` — интерфейс на React 18, TypeScript, Tailwind CSS и Framer Motion.
- `src/OsuHelper.Tests` — модульные тесты xUnit.

### Скачать готовую сборку (Windows x64 и Linux AppImage)
Скачайте последний файл со страницы [**GitHub Releases**](https://github.com/vysedevs/osuhelper/releases/latest):
- **Windows:**
  - `osu-helper-v1.0.0-win-x64-standalone.zip` — автономная сборка (включает .NET 8, **дополнительно ничего устанавливать не нужно**).
  - `osu-helper-v1.0.0-win-x64-dotnet8-required.zip` — компактная сборка (~1.85 МБ, требуется [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)).
- **Linux (`x86_64` AppImage):**
  - `osu-helper-*-linux-x86_64.AppImage` — готовый AppImage (`chmod +x osu-helper-*.AppImage && ./osu-helper-*.AppImage`; требуются системные `libwebkit2gtk-4.1` и `libfuse2`). Автоматически находит папки **osu-winello / Wine / Lutris / osu!lazer** и открывает компактное плавающее окно-оверлей + нативные уведомления `libnotify`.

> Для Windows: требуется Windows 10/11 (x64) и Microsoft Edge WebView2 Runtime (обычно уже предустановлен в Windows). Распакуйте архив и запустите `osu!helper.exe`.

### Сборка из исходников — Требования
- Windows 10 / 11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (и .NET 8 Desktop Runtime для запуска)
- [Node.js](https://nodejs.org/) (v18+ / v20+)
- Microsoft Edge WebView2 Runtime (предустановлен в Windows 10/11)
- Приложение OAuth 2.0 в настройках аккаунта osu! (`Client ID` и `Client Secret`)

### Сборка и запуск
1. **Зашейте свои ключи osu! OAuth 2.0 локально** (создаст игнорируемый Git-ом файл `EmbeddedCredentialsVault.Local.cs` с AES-256-CBC + XOR шифрованием):
   ```powershell
   .\tools\Seal-ClientSecret.ps1 -ClientId "ВАШ_CLIENT_ID" -ClientSecret "ВАШ_CLIENT_SECRET"
   ```
2. **Соберите фронтенд:**
   ```powershell
   cd src/frontend
   npm install
   npm run build
   cd ../..
   ```
3. **Соберите, протестируйте или опубликуйте единый `.exe` (с `Costura.Fody`):**
   ```powershell
   dotnet build -c Release
   dotnet test -c Release --no-build
   dotnet publish src/OsuHelper.App/OsuHelper.App.csproj -c Release -r win-x64 --no-self-contained -p:PublishSingleFile=true -o publish/win-x64
   ```

> **Важно:** Чтобы оверлей отображался поверх игры, включите в настройках osu! оконный режим **«Без рамки» (Borderless)**.
