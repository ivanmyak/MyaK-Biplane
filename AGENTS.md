# AGENTS.md — MyaK Biplane

Карта репозитория для агента. Механики, управление и правила матча — в `README.md`;
архитектурные решения — `docs/adr/`; деплой — `docs/deployment.md`,
`docs/fly-deployment.md`; Telegram Mini App — `docs/telegram.md`. Здесь только
навигация и правила, чтобы не перечитывать исходники.

## Что это

2D-догфайт «биплан против птеродактиля». Клиент — Blazor WASM + HTML5 Canvas.
Симуляция детерминированная: матч с ботом считается целиком в браузере, сетевой
матч — P2P через WebRTC DataChannel, хост авторитетен. Сервер (ASP.NET Core +
SignalR) нужен только для реестра комнат и релея SDP/ICE, в матче не участвует.
.NET 10, версия SDK зафиксирована в `global.json`.

## Команды

| Что | Команда |
| --- | --- |
| Сборка | `dotnet build MyaK-Biplane.slnx` |
| Клиент | `dotnet run --project MyaKBiplane.Client` → http://localhost:5049 |
| Сервер | `dotnet run --project MyaKBiplane.Server` → http://localhost:5179 |
| Тесты | `dotnet test MyaKBiplane.Tests/MyaKBiplane.Tests.csproj` |

Сервер для локальной игры не нужен.

## Проекты

| Проект | Роль | Ключевые файлы |
| --- | --- | --- |
| `MyaKBiplane.Core` | Детерминированная симуляция, без UI и сети | `Simulation/GameWorld.cs` (1123) — шаг мира; `Balance/GameBalance.cs` (264) — все константы; `Simulation/BotController.cs` (395), `Plane.cs`, `Pilot.cs`, `Projectile.cs`, `MatchRules.cs`, `Math/GameMath.cs` |
| `MyaKBiplane.Shared` | Сетевые контракты | `Contracts/GameSnapshot.cs`, `InputState.cs`, `RoomInfo.cs`, `RoomSettings.cs`, `PeerMessage.cs`, `GameInfo.cs` (версия протокола) |
| `MyaKBiplane.Game` | Сессии и снимки | `HostGameSession.cs` (306) — шаг 60 Гц + рассылка; `GameSession.cs`, `SnapshotFactory.cs`, `RoomSettingsExtensions.cs` |
| `MyaKBiplane.Server` | SignalR-сигналинг | `Rooms/RoomManager.cs` (217), `Rooms/MatchRoom.cs` (208), `Hubs/GameHub.cs` |
| `MyaKBiplane.Client` | Blazor WASM + Canvas | `Pages/Play.razor` (1315) — экран боя; `Services/P2pMatchClient.cs` (769), `Services/LocalMatchClient.cs`; `wwwroot/js/game.js` (65 КБ) — вся отрисовка, `audio.js` — MIDI-синтезатор, `wwwroot/audio/` — MIDI по событиям и WAV-эффекты, `webrtc.js`, `gamepad.js`, `telegram.js`, `theme.js`, `ui.js` |
| `MyaKBiplane.Tests` | xUnit | `Core/SimulationTests.cs` (1028) — основной набор; `RoomSettingsTests.cs`, `HostGameSessionTests.cs`, `BotEjectionTests.cs` |

## Где искать механику

| Вопрос | Файл |
| --- | --- |
| Движение, гравитация, стрельба, урон, кулдауны, возрождение | `Core/Simulation/GameWorld.cs` |
| Скорости, урон, тайминги, здоровье, очки | `Core/Balance/GameBalance.cs` |
| Бот: выбор цели, ввод, перезарядка | `Core/Simulation/BotController.cs` |
| Лётчик, катапульта, парашют, приземление | `Core/Simulation/Pilot.cs` + `GameWorld.cs` |
| Правила комнаты (очки, одинаковые классы, катапульта) | `Shared/Contracts/RoomSettings.cs`, `Game/RoomSettingsExtensions.cs`, `Core/Simulation/MatchRules.cs` |
| Формат снимка и версия протокола | `Shared/Contracts/GameSnapshot.cs`, `Shared/GameInfo.cs` |
| WebRTC, коды `MYAK1:…`, ICE | `Client/Services/P2pMatchClient.cs` + `wwwroot/js/webrtc.js` |
| Отрисовка, HUD, частицы, ввод мыши и клавиатуры | `Client/wwwroot/js/game.js` |
| PNG-атласы моделей, кадры, якоря, анимации, звуки моделей | `docs/models.md`, `Client/wwwroot/js/atlas.js`, `Client/wwwroot/models/` |
| Цвет команды, пресеты и перекраска аппаратов, лётчиков, башни | `Shared/Contracts/TeamColors.cs`, `Client/wwwroot/js/game.js` |
| Меню, пауза, реванш, выбор аппарата | `Client/Pages/Play.razor`, `Client/Pages/Home.razor` |

## Правила

- `Core` не знает про UI, сеть и Blazor: только чистая математика.
- Симуляция детерминирована: никаких `Random`, `DateTime.Now`, зависимости от
  частоты кадров. Случайность — только через сохранённое состояние мира.
- Правила матча (`MatchRules`) применяются на хосте в `HostGameSession`; гость их
  не пересчитывает.
- Любое изменение в `Core` или `Shared` сопровождать тестом в `Tests/Core`.
- Обратная совместимость кода комнаты и версии протокола важна: старый клиент
  должен получать понятную ошибку, а не падать.
- Стиль C# 14 / .NET 10 — скилл `modern-csharp-myak`; XML-доки — `csharp-docs-myak`;
  коммиты — `commit-conventions-myak` (в `.opencode/skills/`).

## Экономия токенов

- `GameWorld.cs`, `Play.razor`, `game.js`, `SimulationTests.cs`, `P2pMatchClient.cs` —
  не читать целиком. Сначала `rg -n "<символ>"`, затем диапазон ±40 строк.
- Константы и тайминги искать в `GameBalance.cs`, поля снимка — в `GameSnapshot.cs`,
  а не по всему решению.
- `README.md` — источник истины по механикам и управлению; ссылаться на него,
  а не пересказывать.
- На «почему так» смотреть `docs/adr/` (0001 — архитектура, 0002 — P2P-хост),
  а не историю коммитов.
