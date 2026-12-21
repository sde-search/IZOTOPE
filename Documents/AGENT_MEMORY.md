# Память агента: текущее состояние IZOTOPE

**Обновлено:** 2026-12-21. Ветка `feature/cursor-realtime-ui` (от `feature/cursor-postgres-ledger`).
**Назначение:** короткая карта, чтобы не перечитывать проект. Подробности — в `AGENTS.md`, `docs/`, открытых GitHub Issues. `Documents/plans/` — архив до 2026-12-20.

## RT-11: плавающая КАРТА, разделение Антенны/Сканера/Сообщений, сетка, цвета иконок, hover-карточка и пунктирные вектора (`[Добавлено 2026-12-21]`)

Issues: Epic #97, подзадачи #92–#96. Коммиты: `16051c6` (#92), `6d9bdd1` (#93), `451b415` (#94), `fa5c91b` (#95), финальный коммит #96. Прод `:7777` не трогается.

- **11.1 Сервер (#92, `16051c6`):** `EntityIconRecipe.Describe(mapKind, entityId)` → `EntityVisualDescriptor(PrimaryHex, AccentHex, HasRings, ShapeKind)` строго целочисленно; `PolarObserverDto.displayName/templateName`; `PolarContactDto` name/colors/rings/inTransit/courseMode/headingDeg/targetGlyph/speed без `x/y/targetX/targetY`; `NavigationRepository.GetDetailsByShipIdsAsync(ids)`, `WorldRepository.GetDisplayNamesByIdsAsync(ids)`, `RadarCandidate.DisplayName`; own — имя/цвета/пакетная навигация, charted — имя/цвета/кольца, passive `unknown` маскирован, passive известного типа — только `inTransit/headingDeg`; `RadarContactOwnBlocks` не тронут. Тесты `EntityIconRecipeTests.Describe...`, `PolarRadar_contacts_expose...`; `dotnet build --no-restore` — 0 ошибок.
- **11.2 WebClient (#93, `6d9bdd1`):** `MODULE_DEFS` 14 модулей (`map КАРТА`, `navigation НАВИГ.`, `antenna АНТ.`, `scanner`, `broadcast СООБЩ.`/СООБЩЕНИЯ В ЭФИР и др. + `buttonTitle`), `izo_windows_v3`, стартовая раскладка `КАРТА` справа + `НАВИГАЦИЯ`/`АНТЕННА` слева без перекрытия; `RadarMapModule`, `BroadcastPanel` (сектор, проверка режима антенны, `sendChat`), `ScannerPanel` без чата + `РЕЗ. СКАНА`; `TopBar` компактные подписи и кнопка плитки `▦`; `WindowManager`: `GRID_STEP=20`, `snapToGrid`, `moveWindowSnapped`/`resizeWindowSnapped` (Alt отключает snap), `tileWindows`, фоновая сетка `.bridge-app::before` + `data-window-dragging`; `FloatingWindow`: `attrs`, `disableContentZoom`, `zoomOverride` (камера `КАРТА`), `mapZoom`/`mapPan` в store, guard'ы `.floating-window:not([data-window-id="map"])`; `RadarTargetCard` вынесена в `RadarTargetOverlay` (`z-index:65`); окно `АНТЕННА` окрашено по 5 режимам + перестройка; `ShipStatusPanel` показывает иконку 32×32, имя, тип, глиф; `npx tsc --noEmit` — 0 ошибок.
- **11.3 Маркеры и вектора (#94, `451b415`):** `radar/dashedLine.ts` (`buildDashSegments`, `drawDashedLine` 1px/один stroke/лимит); `worldObjects.ts` — тонкий пунктир наблюдателя вместо жирной стрелки, `drawContactVectors` для own/видимых кораблей/эхов с `headingDeg`; `contactMarkers.ts` — звезда (ядро+лучи+ореол), газовый гигант (сфера+кольцо), планета (сфера+кромка), база (гекс+ядро), свой корабль (шеврон по курсу), `unknown` neutral, эхо янтарное; DOM-подпись вектора по фактической середине; `npx tsc --noEmit` — 0 ошибок.
- **11.4 Hover-карточка (#95, `fa5c91b`):** `RadarHoverState {target,x,y}` в `useRadarInteraction`; `RadarHoverCard.tsx` — иконка/имя/короткий глиф/тип (маскировка unknown passive), ETA (`computeEtaSeconds`/`formatEta`), топливо (`planFlightFuel`/`Protium 101`) без клика и HTTP, self «Активный объект», геометрия, `extraRows`/`extraSections`, `pointer-events:none`, clamp; заменён `.radar-hover-label`; CSS; `npx tsc --noEmit` — 0 ошибок.
- **11.5 Финал (#96):** тесты `dashedLine.test.ts` (4), `RadarHoverCard.test.tsx` (5), `BroadcastPanel.test.tsx` (2), `ShipStatusPanel.test.tsx` (1), обновлены `WindowManager.test.ts`/`FloatingWindow.test.tsx`/`modules.test.tsx`/`styles.test.ts`; `tileWindows` сбалансирован по колонкам. Регресс: `dotnet build` — 0 ошибок; `dotnet test` — **880/880**; WebClient `npm test` — **142/142** (34 файла), Vite build OK; `tests/ui` — **163/163**; `mcp/tests` — **44/44**; publish smoke `/tmp/opencode/izo-rt11-pub` (17999): `/app/` 200 text/html, entry `index-C-EpuQ8-.js` 200 text/javascript, missing JS 404, portrait 200 image/png 637 B; headless Chromium local: 14 кнопок TopBar без overflow на 1280/1440, `КАРТА` 684×652 при 1280, без CSS zoom, wheel/ПКМ/камера `+` работают (`×1.00 → ×1.57 → ×1.96`). Документы обновлены; push в `origin`/`local` и Deploy test `:7778` — финальный шаг.

## RT-10: воздушная вёрстка/адаптивные окна, диагностика перекачки Protium 101 и немодальный космос (`[Добавлено 2026-12-21]`)

Issues: Epic #81, подзадачи #77–#80 (закрыты по мере выполнения). Ветка `feature/cursor-realtime-ui`; коммиты `2109a93` (#77), `5218171` (#78), `85a7d0b` (#79), docs/10.4 — текущий коммит (плюс внешний `a716eed docs(npc)` в истории ветки). Прод `:7777` не трогается.

- **10.1 Перекачка Protium 101 (#77, `2109a93`):** причина `Доступно: 0` на `33720` — `fill=15628 <= installedCell101=40650`, `freeTankReserve=0` (вариант «б»; правило «нельзя списать установленную ячейку 101» сохранено). `FuelEndpoint` аддитивно отдаёт `balanceProtium`, `installedCell101`, `freeTankReserve` (`TankDiagnostics`, тест `FuelEndpointTests`); `FuelState` дополнен; `ProtiumSplitter` показывает сводку «Бак: X / Y · В трюме: Z», причины при `maxMove=0` по направлению (нет Protium в трюме / бак пуст / весь остаток зарезервирован установленной ячейкой / трюм переполнен / бак заполнен), `<SubstanceName />`, disabled-стиль, кламп отрицательных; `ProtiumSplitter.test.tsx` 10 тестов; ядро 878/878, WebClient 110/110.
- **10.2 Немодальный космос (#78, `5218171`):** удалены тройки кнопок `КУРС/СКАНЕР/ОСМОТР` из `ScannerPanel` и toolbar `PolarRadarCanvas`, `scannerMode` остался легаси в store; `useRadarInteraction`: hit-test контакта/эха всегда до `busy`/Shift открывает `ЦЕЛЬ`, Shift+drag — курс с подписью/порогом ≥6px, без Shift при открытом СКАНЕРЕ — aim-drag (без `sendPulse`/heading), при закрытом — no-op, `onPointerCancel` без коммита, ПКМ/колесо ×64; `sceneRenderer`/`overlays` рисуют луч по `showAimBeam`; `ScannerPanel` — ввод/ползунок угла прицела 0..359° с локальным draft/клампом; `ShipNavSection` — ввод азимута 0..359° и часов 1..720 (`setHeading`, Enter/disabled/busy); мёртвые mode-* CSS удалены; тесты `scannerInteraction`, `PolarRadarCanvas.test.tsx`, `ShipNavSection.test.tsx`; WebClient 117/117.
- **10.3 Типографика и резиновые окна (#79, `85a7d0b`):** `styles.css` токены `--lh-body:1.5`, `--lh-tight:1.32`, `--gap-xs/sm/md`, `--pad-row`, `--pad-panel`; все `line-height` через токены, ритм панелей/списков/таблиц; `CargoPanel` `.delta-flash` встроен в `.cargo-amount-group` (inline-flex, без absolute, строки `min-height:36px`); `.floating-window-body`/`.window-scale-root` flex-fill 100% с zoom 0.7..1.3 и сохранением порталов; жёсткие max-height сняты, окна `flex:1; min-height:0`; `@container window` 540/730/860/1240px: трюм 1→2→3 колонки, навигация/процессы/флот auto-fit, узкие scanner/cargo стек `auto minmax(0,1fr)` без схлопывания; тесты `styles.test.ts`, `CargoPanel.test.tsx`, `FloatingWindow.test.tsx`; WebClient 126/126; headless Chromium проверил 380..580px и scale 0.7/1.0/1.3.
- **10.4 Проверки (#80):** `dotnet build` — 0 ошибок; `dotnet test` — **878/878**; WebClient `npm ci && npm test && npm run build` (Node v24.21.0) — **126/126** (30 файлов), Vite OK; `tests/ui` — **163/163**; `mcp/tests` — **44/44**; publish smoke из `/tmp` (`/tmp/opencode/izo-rt10-pub`, 17999): `/app/` `200 text/html`, entry `index-Bmn3vQFA.js` `200 text/javascript`, missing JS `404`, portrait `200 image/png` 637 B; `.git/hooks/post-commit` активен; push в `origin`/`local` и проверка Deploy test `:7778` — финальный шаг.

## NPC-цивилизации — проект (`[Добавлено 2026-12-21]`)

Документ: `docs/npc_civilizations.md` (код не написан; `Documents/planetary_civilizations.md` помечен как исторический).

- **Размещение:** звёздные (космические) цивилизации — ~10% звёзд; выход в космос, сообщения только в своей звёздной системе, все планеты системы помечаются принадлежащими ей; планетарные — в системах без звёздной, ~10% планет, максимум 1 на планету, контакт только при совпадении координат корабля и планеты.
- **LLM-диалог:** одна общая небольшая модель в опциональном sidecar; уникальный профиль/промт/память на цивилизацию; вне `MechanicTurnPhase` и тика 1 Гц; асинхронная очередь в PostgreSQL, single-flight, лимиты, fallback без модели; при отсутствии контактов — 0 запросов.
- **Реализация:** детерминированный отбор в Genesis (10%/10%), сохранение вещества только через леджер, `IMechanic`/`IStatefulMechanic`/`IAsyncTurnMechanic` + `dt`-накопители, новые таблицы профилей/диалогов, расширение волн/контакта для звёздных и планетарных правил, защита от добычи/удаления, глифы без `x/y`, Active Set/warmup, тесты сохранения; открытые вопросы — в документе. `Data/*.json` не менялись.
- **Имена и портреты (`[Изменено 2026-12-21]`):** имя — существующий `IdNameGenerator.Generate(entityId, NameKind.Player)` (3 слова, как у игрока; `NameKind.Civilization` — 2 слова — не используется), один раз при создании; портрет — существующий `PortraitRenderer.RenderPng(entityId)`/`PortraitPngEncoder` (64×64 PNG, детерминированно от `long` seed; остаётся в `Izotope.Server/Features/Icons`, использует `Math`/`double`, в Core не переносить), новый маршрут с проверкой тумана/контакта (текущие `/api/player/{id}/portrait` безусловны); отдельно от 32×32 `EntityIconRecipe`/`/api/icon/{id}`.

## RT-9: Флот → Цель, стили и клики, масштаб окон ±30%, окно результатов скана, антиспам и трюмный Protium 101 (`[Добавлено 2026-12-21]`)

Issues: Epic #76, подзадачи #71–#75 (закрыты по мере выполнения). Ветка `feature/cursor-realtime-ui`; коммиты `1f0128e` (#71), `5f73cdc` (#72), `c440120` (#73), `c9dbc24` (#74), docs/9.5 — текущий коммит. Прод `:7777` не трогается.

- **9.1 Сервер (#71, `1f0128e`):** `ScannerCargoFuelMath` (Core, целочисленно) — `cargoProtium` с `tank` через `FuelTankFill.Resolve`/`CargoProtium`, ограничен `CargoLedger.Free`, без `tank` `fill=0` и только свободный остаток сверх установленных ячеек 101; `ScannerCargoFuelService` (Server/Services) для `POST /api/scan/pulse`: `503` без ledger, `409 no_cargo`/`insufficient_cargo_protium` (`need`/`available`), списание `101→216` только из трюма, `fuel.tank` не меняется; ответ pulse: `fuelSource:"cargo"`, `fuelSpent`, `cargoProtium`; `PolarScannerDto`: `cargoProtium`, `hasCargo`, `hasTank`, `effectivePulseFuelCost`; `IsTankEmpty` через `Resolve`/актуальный баланс; `chat_message` прежний путь; тесты `ScannerCargoFuelTests`; ядро 871/871.
- **9.2 Сервер (#72, `5f73cdc`):** индексы `idx_signal_waves_sender_kind`, `idx_pending_echoes_sender_arrival`; `SignalWaveRepository.GetActiveScanAsync` (partial `SignalWaveRepository.ActiveScan.cs`) учитывает активную волну `scan_pulse`/pending echoes (включая легаси без `arrival_utc` по `arrival_turn`/тику); `SignalEndpoint.Wave` внутри `EntityCommandGate` до топлива возвращает `409 {code:"scan_in_progress",activeWaveId,expiresAtUtc}`, чат независим; `radar_echoes.charted/discovery_status`, `GetAsync` до `RecordIfStaticAsync` → `new`/`repeat`/`transient`; `PolarEchoDto.discoveryStatus`, `PolarRadarSnapshotDto.activeScan`; `PolarRadarMapper.ToEchoDto` берёт `charted`/`discoveryStatus` из записи; тесты `ScanAntiSpamTests`, `ScanLegacyPendingTests`, `ScanEchoClassificationTests`; ядро 877/877.
- **9.3 WebClient (#73, `c440120`):** `activeTarget`/`setActiveTarget`/`closeActiveTarget` в store (закрытие чистит совпадающий `highlightGlyph`), `selectEntity` сбрасывает цель; клик в `FleetDock` → `selectEntity` + открытие цели (`source:'own'`), self-цель (в т.ч. переходный `!observer && source==='own'`) скрывает `ПРОЛОЖИТЬ КУРС`/ETA/`0 ед.` («Активный объект»), `GlyphTag` без `onSetCourse`, спойлер `СОСТАВ` без «разведан»; восстановлены `.target-*` CSS, тёмные кнопки спойлеров, `.radar-observer` кликабелен только по глифу; `useRadarInteraction` closest-guard + реальные `startX/startY` (<6 px не шлёт heading), `onPointerMove` guard; `useRadarScene` wheel ignore карточки/меню/окон; stopPropagation в `RadarTargetCard`/`SubstanceName`/`GlyphTag`; WebClient 77/77, Vite build OK.
- **9.4 WebClient (#74, `c9dbc24`):** `WindowState.scale` 0.7..1.3 (шаг 0.1, `clampWindowScale`, миграция v2 без scale →1, `1.25→1.3`), `stepWindowScale`/`resetWindowScale`/`stepModuleScale`/`resetModuleScale`; `FloatingWindow` `−`/`+` меняют только `scale` содержимого (`zoom`/`data-scale` на `.window-scale-root`, индикатор `N%` со сбросом, disabled 70/130), заголовок/рамка/resize-handle в 100%; модуль `scanResults` (`РЕЗ. СКАНА`, 640×460, min 420×320) и `ScanResultsWindow`: прогресс `activeScan` (`currentRadius/maxRadius`, остаток, `pendingEchoes`, pending-only без ложного 0/0), «Сканирование завершено · найдено N объектов», список с иконкой/классом/`GlyphTag`/пеленгом/дистанцией/бейджами `НОВЫЙ/ПОВТОР/ЭХО`, клик → `setActiveTarget`; `store.sendPulse` возвращает `{waveId,...}`, создаёт сессию (сектор/дальность/топливо), открывает/фокусирует окно, обновляет fuel/cargo; сессия из `activeScan` (в т.ч. без `waveId`/эхо `waveId 0`), события/снимка с дедупом `echoId/entityId`, счётчик поколений `refreshRadar` и `localPending` grace 3000 мс; `selectEntity`/logout чистят сессию, подхват activeScan нового объекта и восстановление из снимка эха; `ScannerPanel` показывает `<SubstanceName ledgerId={101}/> в трюме`, `Расход импульса` (`effectivePulseFuelCost`), предупреждения и disabled при `!hasCargo`/нехватке/`activeScan.active`, «СКАНИРОВАНИЕ… (ост. N с)» + «ОТКРЫТЬ РЕЗУЛЬТАТЫ»; типы `PolarScanner.cargoProtium/hasCargo/hasTank/effectivePulseFuelCost`, `PolarActiveScan`, `PolarEcho.discoveryStatus`, `PulseResponse`; WebClient 100/100 (25 файлов), Vite build OK.
- **9.5 Проверки (#75):** `dotnet build` — 0 ошибок; `dotnet test` — **877/877**; WebClient `npm ci && npm test && npm run build` (Node v24.21.0) — **100/100**, Vite OK; `tests/ui` — **163/163**; `mcp/tests` — **44/44**; publish smoke `/tmp/opencode/izo-rt9-pub` (17999): `/app/` `200 text/html`, entry `index-DnhjlebP.js` `200 text/javascript`, missing JS `404`, portrait `200 image/png` 637 B; `.git/hooks/post-commit` активен; push в `origin`/`local` и проверка Deploy test `:7778` — финальный шаг.

## RT-8: крупные горизонтальные окна +/− и ресайз, шрифты +20%, состав веществ, короткие глифы и карточка цели (`[Добавлено 2026-12-21]`)

Issues: Epic #65, подзадачи #66–#70 (закрыты по мере выполнения). Ветка `feature/cursor-realtime-ui`; коммиты `4fb5bad` (#66), `ff1a9c6` (#67), `cfb2ae8` (#68), `a4319d8` (#69), docs/финал (#70). Прод `:7777` не трогается.

- **Сервер (#66):** `GET /api/world/substances` аддитивно отдаёт `recipe` (`T0` null; `T1–T3` `outputAmount`, `inputs[{ledgerId,name,amount}]`, `batch`, `precursors[{ledgerId,name,amount}]` из `RecipeRegistry.GetRecipe`/`GetExactBatch`), `traits`, `isSlag` (216), `spendable` (`SubstanceComposition.IsSpendableMaterial`); `SubstanceLedgerRowFactory` + DTO. `GET /api/radar/contact/{id}` для `source=="own"` аддитивно отдаёт `navigation`, `fuel`, `cargo` (для charted/passive/чужих — `null`), без сырых `x`/`y`; `RadarContactOwnBlocksBuilder` + DTO; тесты `SubstanceLedgerEndpointTests`, `RadarContactOwnBlocksTests`; ядро 861/861.
- **WebClient окна/шрифты (#67):** `izo_windows_v2` (из v1 переносится только `open`), крупные горизонтальные дефолты (`navigation 880×640`, `scanner 580×440`, `fleet 460×540`, `cargo 620×620`, `mining 1020×620`, `craft 1020×640`, `construction 1020×660`, `blueprints 1200×760`, `ai 1120×740`, `ether 720×520`), `minWindowSize` по `ModuleId`, `resizeWindow`/`scaleWindow` (±15%), `resizeModule`/`scaleModule`, кнопки `−`/`+`/`×` и `.floating-window-resize` drag-handle, кнопка сброса `↺` в `TopBar`; `--font-scale: 1.2` и `--fs-*` на все `font-size`; `TOPBAR_HEIGHT=46`, topbar 46px, window-head 32px, кнопки 24×24, расширены полки; `.radar-target-card.rich` 380px (≤1180 360px), toast 360px; container queries на `.floating-window-body` для nav/scanner/cargo/construction/ai/mining/fleet. Тесты WebClient 63/63 на тот момент.
- **WebClient вещества/глифы (#68):** `store.substancesById`/`loadSubstances` (один запрос), убраны локальные `api.substances()`; `<SubstanceName>` с портальным тултипом (`z-index: 120`): рецепт, прекурсоры T0, traits, `Базовый элемент (T0)`, бейдж шлака; подключён во всех местах вывода веществ; `utils/glyphFormat.ts` `shortGlyph` → `G-XXXXXX` (без `0/O/1/I`), `utils/clipboard.ts` `copyTextToClipboard` (Clipboard API + HTTP `textarea`/`execCommand`), `<GlyphTag>` с ЛКМ-меню (`z-index: 125`, полный глиф, `КОПИРОВАТЬ` → `СКОПИРОВАНО ✓`, `В КУРС`/`ПРОЛОЖИТЬ КУРС`) и `stopPropagation`; полный глиф остаётся в state/API/input; заменены FleetDock, ShipNavSection, RadarObserverHud, RadarTargetCard, ScannerToast, EventConsole, AiOverlay, MiningCraftTab; hover-подпись PolarRadarCanvas — `shortGlyph`. Тесты `glyphFormat`, `GlyphTag`, `SubstanceName`; WebClient 70/70.
- **WebClient карточка цели (#69):** `RadarTargetCard`: иконка + крупное имя, под ним `<GlyphTag>`; блок `details.navigation` (статус, курс/азимут, скорость `speed / maxSpeed`, остаток, живой ETA); спойлеры `ТОПЛИВО` / `ТРЮМ` / `СОСТАВ` свёрнуты по умолчанию и сбрасываются на новой цели, сводки в заголовках; `SubstanceName` для 101/216/груза/состава; `RadarContactDetails` дополнен типами `navigation`/`fuel`/`cargo`; тест `RadarTargetCard.test.tsx`; WebClient 73/73.
- **Проверки (#70):** `dotnet build` — 0 ошибок; `dotnet test --no-build` — **861/861**; WebClient `npm ci && npm test && npm run build` — **73/73**, Vite OK; `tests/ui` — **163/163**; `mcp/tests` — **44/44**; publish smoke `/tmp/opencode/izo-rt8-pub` (17999): `/app/` 200 `text/html`, entry JS `index-C_wXeUna.js` 200 `text/javascript`, missing JS 404, portrait 200 `image/png` 64×64 637 B. Push в `origin`/`local` в финале; прод `:7777` не трогается.

## RT-7: ПКМ-панорамирование и зум ×64, ручной сканер, статусы Флота/Дрейфа, окна и оптимизация 1 Гц (`[Добавлено 2026-12-21]`)

Issues: Epic #60, подзадачи #61–#64. Локальные коммиты: `99a60af` (#61 сервер), `1cb915c` (#62 pan/zoom/сканер), `2a6314a` (#63 статусы/окна), docs (#64). Push в `feature/cursor-realtime-ui` на test; prod `:7777` не трогать.

- **Сервер (#61):** `OwnedObjectDto`/`ObjectsEndpoint`: `inTransit`, `courseMode`; `NavigationRepository.GetCourseModesAsync(ids)` одним `SELECT ... WHERE ship_entity_id = ANY(@ids)`. `PolarObserverDto.isDrifting` (`inTransit && maxSpeed>0 && state fuel.tank.fill == 0`). Фаза 300: `SignalWaveRepository.HasPendingWorkAsync` (один запрос, быстрый выход), один `GetActiveWavesAsync`, `ApplyWaveStepsAsync` одним CTE-запросом (DELETE завершённых + UPDATE радиуса/остатка), обновлённый список волн идёт в `radar.waves.synced`. Фаза 400: `WorldRepository.GetEntitiesWithSlotsByIdsAsync` для aging-only на `turn % agingInterval == 0`, активные сущности читаются один раз после `EntityCommandGate`.
- **WebClient (#62–#63):** `radar/panMath.ts` (`sceneCenter`, `panByDrag`, `zoomFromWheel`, `MIN_ZOOM=0.3`, `MAX_ZOOM=64`); `PolarRadarCanvas`/`sceneRenderer`/`starField` с `panX/panY` и параллаксом; `useRadarInteraction` — ПКМ pan (`button===2`, `setPointerCapture`), ЛКМ только `button===0`, `onContextMenu` отключён на `.radar-viewport`; кнопки `К КОРАБЛЮ` и `ПОКАЗАТЬ ОТКРЫТЫЕ`; автозапуск `onPulse` из `useRadarInteraction` удалён, сектор только фиксирует `scannerAimDeg`; `ScannerPanel` — явная кнопка `СКАНИРОВАТЬ` с углом/шириной; луч виден в `sector` или при открытом окне `СКАНЕР`. `FleetDock` использует `OwnedObject.inTransit` (+ `radar.observer` для выбранного); `RadarObserverHud` — `В ПУТИ · heading°` / `ДРЕЙФ` только `isDrifting` / `ДОБЫЧА`/`АКТИВЕН`/`СТОЯНКА`. CSS: `.floating-window`/`.floating-window-body` непрозрачный `#0a0e12`, рамка/тень; `.fleet-glyph` переносится; `.radar-observer` по центру сверху с компактным глифом.
- **Проверки (#64):** `dotnet build` — 0 ошибок; `dotnet test` — **857/857**; WebClient `npm ci && npm test && npm run build` — **59/59**, Vite OK; `tests/ui` — **163/163**; `mcp/tests` — **44/44**; publish smoke (`/tmp/opencode/izo-rt7-pub`, 17999): `/app/` `200 text/html`, `index-C5fyIAXi.js` `200 text/javascript` + `no-cache, must-revalidate`, missing JS `404`, `/api/player/1001/portrait` `200 image/png` 64×64 637 B. `Data/*.json` и `Documents/Realtime/` не тронуты.

## RT-6: фикс вектора/скорости/сканера, иконки/портреты и модульные мини-окна `/app/` (`[Добавлено 2026-12-21]`)

Issues: Epic #54, подзадачи #55–#59 (закрыты). Локальные коммиты: `985ba57` (#55 сервер), `76f261a` (#56 оконный shell), `e2974da` (#57 модули+иконки), `b6fffde` (#58 вектор/скорость/эхо), docs (#59). Без `git push`/деплоя, `post-commit` отключён.

- **Сервер (#55):** `RadarOptions` (`SimulationMode`, `WaveRealtimeMinSpeedUnitsPerSec=300`, `WaveRealtimeSpeedMultiplier=8`); `SignalEndpoint.ResolveWaveSpeedPerHour` — realtime `max(300, base×8)` ед./с, в `signal_waves.speed` пишется `×3600` ед./ч (BIGINT); `PolarRadarMapper`/`PolarRadarPayloads` — `WaveSpeedUnitsPerSec = wave.Speed/3600.0`, `ExpiresAtUtc = anchor + (maxRadius-currentRadius)×3600/speed`. `PolarRadarEndpoint`: `headingDeg` для `target` через `PolarProjection`, `Speed = inTransit ? maxSpeed : 0`, `EstimatedArrivalUtc` в реальных секундах. `IconsEndpoint`: `[EndpointMap(EndpointHost.Both)]`, `PortraitRenderer` (64×64 детерминированный химерный PNG, 637 B) + `PortraitPngEncoder` вместо заглушки 114 B.
- **WebClient (#56–#58):** полноэкранный фон `.space-layer` (канвас не размонтируется); `TopBar` 40px без названия игры: 10 кнопок модулей, телеметрия в тултипе, звук, портрет 24×24; `windows/WindowManager.ts` (`localStorage['izo_windows_v1']`, drag/clamp/z-index/×, defaults `Навигация`+`Сканер`), `FloatingWindow`, `WindowLayer`; модули `Навигация`/`Сканер`/`Флот`/`Трюм`/`Добыча`/`Крафт`/`Стройка`/`Чертежи`/`ИИ`/`Эфир` (без спойлеров; `MiningCraftTab mode`, `ScannerPanel` в окне, состояние сканера в store). `api/icons.ts` (`entityIconUrl`, `substanceIconUrl`, `playerPortraitUrl`) + `pixelated` во всех модулях и карточке цели. Вектор: `radar/flightVectorMath.ts` (при `inTransit` и `headingDeg`, контакт или стрела 84–140px), `drawFlightVector`/`drawShip` (шеврон по `headingDeg`), `observerSpeedView` (стоянка `0 / max`); фиксация: 6 с кольца/перекрестье + DOM-подпись, `ScannerToast` 7 с с «ОТКРЫТЬ ЦЕЛЬ», двойной сонар, `unreadEther` на кнопке `ЭФИР`, кнопка `ПОКАЗАТЬ ОТКРЫТЫЕ`.
- **Проверки (#59):** `dotnet build` — 0 ошибок; `dotnet test` — **854/854**; WebClient `npm ci && npm test && npm run build` — **51/51**, Vite OK; `tests/ui` — **163/163**; `mcp/tests` — **44/44**; publish smoke (`/tmp/opencode/izo-rt6-pub`, 17999): `/app/` `200 text/html`, JS `200 text/javascript` + `no-cache, must-revalidate`, missing JS `404`, deep route `200 text/html`, `/api/player/1001/portrait` `200 image/png` 64×64 637 B. `Data/*.json`, `Documents/Realtime/`, legacy `wwwroot/` не тронуты.

## RT-5: глубокий космос, туман войны, бюджет луча 100%, пульт корабля и компактный эфир (`[Добавлено 2026-12-21]`)

Issues: Epic #49, подзадачи #50 (RT-5.1), #51 (RT-5.2), #52 (RT-5.3), #53 (RT-5.4). Работа ведётся локальными коммитами без `git push`/деплоя (на время работы хук `post-commit` отключён как `post-commit.disabled`).

- **Сервер (#50):** `Izotope.Core/Simulation/ScannerPowerMath.cs` — целочисленная формула `BaseRange360 * 360 * scannerPowerPercent / (sectorWidth * 100)` с потолком `MaxBeamRange`. `RadarOptions`: `NearPassiveRadius=300`, `BaseRange360=1000`, `MaxBeamRange=36000`, `MinSectorDeg=10`, `ScannerPowerPercent=100`; legacy `PassiveRadius=15000` остался для `/api/scan`. `SignalEndpoint` использует `ScannerPowerMath` и проверяет ширину ≥ `MinSectorDeg`; `radar.wave.emitted` отдаёт полный `PolarWaveDto` (без x/y). Таблица `player_discovered_entities (player_id, entity_id, entity_kind, target_glyph, target_x, target_y, discovered_at_utc)` в `SchemaInitializer`; `PlayerDiscoveryRepository.RecordIfStaticAsync` пропускает `CanMove` (чужие корабли), вызывается в фазе 300 (`SignalWaveTickHandler.DeliverArrivedEchoesAsync`) и фазе 100 (`MovementAndFuelPhase` при прибытии). `GET /api/radar/polar`: контакты только `own`/`charted`/`passive` вплотную, поля `contacts[].entityId/source`, блок `scanner` (`nearPassiveRadius/baseRange360/maxBeamRange/minSectorDeg/scannerPowerPercent/pulseFuelCost`); `radar.echo.received` (`PolarEchoDto`) дополнен `entityId` цели и `charted`. Новый `GET /api/radar/contact/{targetEntityId}?observerEntityId=` (`Features/Radar/RadarContactEndpoint.cs`, Bearer): `own`/`charted`/`passive` вплотную, иначе `403`; отдаёт `totalMass`, `blueprintCode`, `tiers`, `extractable`, `composition[] {substanceId,name,tier,amount,sharePermille}` без `x/y`. Тесты `PolarRadarTests` + `ScannerPowerMathTests`: ядро **848/848**.
- **WebClient пульт (#51):** нижняя полоса во всю ширину убрана, `ShipStatusPanel` (02) в левом доке: бейджи состояний, навигация/ETA, топливо (`Расход/Сбор` за час и тик, время до дрейфа), процессы добычи/крафта/стройки/ИИ с кнопками Вкл/Выкл и Пауза/Пуск; `EventConsole` (06) — компактный сворачиваемый виджет в правом доке, `Oscilloscope` — мини-индикатор 110×24px в заголовке; `ProtiumSplitter` (04) — только компактная перекачка; `CargoPanel` (05). Файлы: `ShipStatusPanel.tsx`, `ShipNavSection.tsx`, `ShipFuelSection.tsx`, `ShipProcessesSection.tsx`, `hooks/useShipProcessStatus.ts`, `radar/shipStatusMath.ts`.
- **WebClient космос (#52):** `PolarRadarCanvas.tsx` — глубокий космос `#04060a` без сетки/колец/перекрестий/азимутов, 3 слоя параллакс-звёзд (`radar/deepSpace.ts`), необнаруженные не рисуются, charted звёзды тёплые / планеты серо-бирюзовые / базы ромб, own бирюза, эхо янтарные; видимые волны 60 FPS (кольцо/дуга с затухающим следом); панель сканера с пресетами `15° УЗКИЙ/45°/120°/360° КРУГ`, ползунком `minSectorDeg..360`, `МОЩНОСТЬ: 100%` и дальностью по `beamRange` (`radar/radarMath.ts`), силуэт луча только в режиме прицеливания. `RadarTargetCard.tsx` — ETA, топливо на перелёт (`radar/contactMath.ts`: бак/перекачка/дрейф), дистанция/пеленг, полный состав с долями и BigInt-тултипами. Store обрабатывает `radar.wave.emitted`/`radar.echo.received` по `envelope.stream` (не путает `entityId` цели с наблюдателем), добавляет волну/эхо/charted-контакт мгновенно; `aiControl`/`aiDelete` бампают `mechanicVersion`. Тесты WebClient: **33/33**.
- **Правки по ревью 5.3:** `PolarRadarCanvas.tsx` — 200 строк; рендер в `radar/rendering/*` (`sceneRenderer`, `waveRenderer`, `worldObjects`, `overlays`, `starField`), `hooks/useRadarScene.ts`, `hooks/useRadarInteraction.ts`, `ScannerPanel.tsx`, `RadarObserverHud.tsx`, `radar/radarTypes.ts`. Чужая волна рисуется от своего `origin` (`waveOriginScreen`), `planFlightFuel` статусы `no_engine`/`unknown` + проверка `tankCapacity`, `beamRange` `Math.max(1, raw)`, карточка опрашивает `radar/contact/{id}` раз в 5 с и использует свежие `details.bearingDeg/distance` + показывает имя и `title` топлива. WebClient тесты: **34/34**.
- **Финальная регрессия (#53):** `dotnet build` — 0 ошибок; `dotnet test` — **848/848**; WebClient `npm ci && npm test && npm run build` — **34/34**, Vite build OK; `tests/ui` — **163/163**; `mcp/tests` — **44/44**; publish smoke из чужого cwd (`/tmp/opencode/izo-rt5-pub`, порт 17999): `/app/` `200 text/html`, JS-ассет `200 text/javascript` + `Cache-Control: no-cache, must-revalidate`, `missing.js` → `404`, deep route `200 text/html`. Все коммиты локальные, без `git push`/деплоя; хук `post-commit` временно отключён (`post-commit.disabled`).

## RT-4.7: фикс MIME `/app/`, таймер 1 Гц и стыки (`[Исправлено 2026-12-20]`, issue #48)

- Причина MIME: `MapGet("/app/{*path}")` перехватывал `/app/assets/*.js`; `StaticFileMiddleware` видит выбранный endpoint и пропускает файл, fallback отдавал `index.html` (`200 text/html`). Publish содержал `wwwroot/app` (проверено в `/tmp/izo-pub-check`).
- Фикс: `src/Izotope.Server/Services/WebClientSpa.cs` — `MapFallbackToFile("/app/{*path:nonfile}", "app/index.html", StaticFileCachePolicy.Options)` + `[EndpointMapIgnore]` (без него авто-сканер дублировал fallback → `AmbiguousMatchException`); `Program.cs` вызывает `MapWebClientSpa()`, ContentRoot fallback: cwd (если есть `wwwroot`/`Data`) → `AppContext.BaseDirectory` → `cwd/src/Izotope.Server`. Проверено локально из `/tmp`: `/app/` `200 text/html`, JS `200 text/javascript` + `Cache-Control: no-cache, must-revalidate`, `/app/assets/missing.js` `404`, `/app/deep/route` `200 text/html`, `/app` `200 text/html`.
- Таймер: `TurnSchedule.ResolveInitial` в `HourlyTurnService` сбрасывает `world_state.next_tick_utc` в `now + interval`, если сохранённый дедлайн дальше одного интервала (на `:7778` после рестарта ждал `20:51:37` из старого часового режима; env systemd `Simulation__*` отсутствует, `mode=realtime`, `interval=1`, `dt=1`; после 20:51 тики 1 Гц пошли, `metrics` заполнились).
- Клиент: `realtime/radarSync.ts` `mergeSyncedWaves` сохраняет чужие волны при `radar.waves.synced`; `store.ts` фильтрует события по `entityId`, дедуплицирует `comms.message.received` из entity+player групп, подсвечивает глиф alert/comms; `RealtimeManager.subscribeEntity` отписывает прошлую сущность (`UnsubscribeEntityAsync`); `BlueprintMatrix` нормализует `substances`; `ProtiumSplitter` ограничивает сегмент ячейки 101 значением `min(installed, fill)`, чтобы шкала счёта 101 не переполнялась.
- Проверка `:7778` (SHA `1533dd5`): матрица-эндпоинты `/api/dev/properties`, `/api/dev/blueprint-materials` и остальные (`/api/blueprints`, `/api/mechanics`, `/api/world/substances`, `/api/ship/blueprint`, `/api/world/entity/33720`, `/api/mechanics/objects`, mining/construction/craft/ai status, cargo/antenna/events) — `200`.
- CI: `healthcheck.sh` проверяет `/app/index.html`, первый `<script type="module" src=...>`, `200` + `Content-Type` с `javascript`, и `404` для `/app/assets/__healthcheck_missing__.js`; `deploy.sh` проверяет `wwwroot/app/index.html` + `assets/*.js` после сборки WebClient и после `dotnet publish Izotope.Server`.
- Тесты: `WebClientSpaTests` (2), `TurnTimerTests` (4), `radarSync.test.ts` (2), `store.test.ts` (3). Проверки: `dotnet build` — 0 ошибок; `dotnet test` — **841/841**; WebClient Vitest — **23/23**, Vite build OK; `tests/ui` — **163/163**; `mcp/tests` — **44/44**; локальный publish из чужого cwd + healthcheck — OK. Push/деплой не выполнялись; systemd не менялся.
- Для оператора: после пуша/деплоя на `:7778` нужен рестарт `izotope-test-server` (deploy делает это сам), чтобы новый `WebClientSpa` и таймер применились. Старый `next_tick_utc` в `izotope_test.world_state` при старте новой версии будет сброшен автоматически.

## Real-Time этап 4 (`[Добавлено 2026-12-20]`, issues #41–#47)

- `src/Izotope.WebClient/` — Vite + TypeScript + React 19 + Zustand + PixiJS v8 + `@microsoft/signalr` + Vitest; `base: /app/`, сборка в `src/Izotope.Server/wwwroot/app/` (`emptyOutDir`). `Program.cs` игрового сервера: SPA fallback `GET /app/{*path}`; `wwwroot/` legacy и `Izotope.Constructors` не менялись.
- Клиент: `store.ts` (сессия/часы/флот/радар/топливо/трюм/антенна/события/SignalR/Pending), `api/client.ts` (автовход `/api/auth/dev-key` → `/api/auth/me`, ключ в `localStorage[izo_api_key]`), `endpoints.ts`, `pending.ts`; `realtime/signalr.ts` (тикет, reconnect/re-subscribe, `resyncRequired`, NTP-lite медиана 5), `realtime/bigint.ts` (`formatUInt128`, `interpolateBigInt`), `realtime/idempotency.ts` (fallback LAN HTTP).
- UI-мостик: `TopBar` (метрики тика `simulationMode`, `dtSeconds`, `lastTickMs`, `p95TickMs`, `activeEntities`; LIVE по соединению/ping; `isBalanced`; оверлеи; звук), `FleetDock` (живые бейджи объектов), `AntennaSwitch` (5 режимов, отсчёт `offlineUntilUtc` 30с, `exposed`), `ProtiumSplitter` (3 сегмента счёта 101, BigInt-интерполяция 60 FPS, таймер дрейфа, `to_tank`/`to_cargo`), `CargoPanel` (T0–T3, `overCapacity`, дельты), `EventConsole` (кликабельные глифы, курс по глифу), `Oscilloscope`.
- Радар: `radar/radarMath.ts` + `components/PolarRadarCanvas.tsx` (PixiJS v8, 0°=+X/90°=+Y, кольца, волны `R(t)`, эхо `alpha^1.5`, контакты, вектор курса, зум, карточка цели, drag-вектор `headingDeg`/`hours`/расход, веер сектора → pulse/chat). Оверлеи: `BlueprintOverlay` (матрица «Ячейки→Свойства» ≥1%, шлак 216 балласт; `ConstructionTab` план/статус/очередь/`MAX_CELLS=48`/`ENTROPY_SINK`; `MiningCraftTab` mining.t1–t3 и craft.t1–t3; `AiOverlay` шаги 1..20 с drag-and-drop, глиф с радара, управление, журнал). Звук: `audio/SoundEngine.ts` (Web Audio API, дрон + синтез событий, запуск по первому клику, mute/volume в localStorage).
- Тесты Этапа 2: `tests/Izotope.Core.Tests/PolarRadarTests.cs` (10): `PolarProjection` (кардиналы, дистанция, ноль, совпадение с `DirectionTable`/`WaveGeometry` 0..359°), сериализация без сырых координат (`PolarRadarSnapshotDto` + `radar.wave.emitted`, `radar.echo.received`, `radar.alert.received`, `comms.message.received`, `radar.waves.synced`), 401/403/404/503, интеграция с временной схемой PostgreSQL (`listening=false` → пустые контакты и скрытые чужие волны, свои волны/эхо видны; `receive` → обе волны и оба контакта; опциональный `entityId` антенны/сигналов/глифов). Дефектов Этапа 2 нет.
- CI/CD: `scripts/ci/deploy.sh` собирает WebClient (`npm ci && npm run build`) до `dotnet publish Izotope.Server` (включая worktree); `.gitea/workflows/deploy-test.yml` (фактический workflow; `.github/` нет) — шаг WebClient `npm ci && npm test && npm run build`; `scripts/ci/healthcheck.sh` — HTTP 200 `/app/index.html`; `.gitignore` — игнор `node_modules/`, `wwwroot/app/`, `*.tsbuildinfo`, `package-lock.json` закоммичен.
- Проверки: `dotnet build` — 0 ошибок; `dotnet test` — **835/835**; `src/Izotope.WebClient`: `npm ci`, `npm test` — **18/18**, `npm run build` — успешно; `tests/ui` — **163/163**; `mcp/tests` — **44/44**; smoke локального сервера `/app/` 200, `/app/deep/link` 200, `/` 200, ассет 200. Push/деплой не выполнялись; `Data/*.json` и `Documents/Realtime/` не трогались.
- Команды: `cd src/Izotope.WebClient && npm ci && npm test && npm run build`; dev-сервер `npm run dev` (прокси `/api` и `/hubs` на `VITE_API_TARGET`, по умолчанию `http://127.0.0.1:7778`).

## Real-Time этап 3 (`[Добавлено 2026-12-20]`, issues #34–#40)

- `IntegerRateAccumulator`/`AccumulatorStep` в Core и dt-перегрузки движения/топлива/добычи/крафта/стройки/волн; `NoFloatDoubleDecimalTests` зелёный.
- `ActiveEntityTracker`, `SimulationAccumulatorStore` (+`sim_accumulators`), `SpatialGrid` (+warmup), `AntennaTiming`, `TickMetrics` в Realtime.
- `HourlyTurnService`/`TurnProcessor` 1 Гц (`TickIntervalSeconds=1`, `DtSeconds=1`, `MaxCatchupDtSeconds=60`), `SimulationMode=realtime`; `GET /api/turns/clock` дополнен `simulationMode`, `dtSeconds`, `metrics`; SignalR-тик-бандлы только dirty, `clock.tick` ≤ 1 раза в 5 с; ручной тик принимает `dtSeconds`.
- Фазы 100/200/300/400 используют `dtSeconds`, Active Set/SpatialGrid и накопители; `aging` ленивый (`AgingIntervalSeconds=60`); антенна по `offline_until_utc` (30 с).
- Тесты этапа 3 добавлены по требованиям задачи: ядро 825/825, UI 163/163, MCP 44/44; бенчмарк 500 сущностей за тик ≈25.6 ms (фазы 100/200/300/400: 0.627/0.257/24.574/0.163 ms). Push/деплой не выполнялись.

## Real-Time этап 2 (`[Добавлено 2026-12-20]`, issues #27–#33)

- `PolarProjection` (0°=+X, 90°=+Y), `PolarRadarDtos.cs`, `RadarTimingOptions`, `PolarRadarMapper` в `Realtime`.
- Миграция: `signal_waves.emitted_at_utc`, `pending_echoes.wave_id`, таблица `radar_echoes`; `RadarEchoRepository`.
- `GET /api/radar/polar?entityId=` (`Features/Radar/PolarRadarEndpoint.cs`, `EndpointHost.Game`), без `x/y`; опциональный `entityId` у антенны и сигналов.
- Новые/обновлённые SignalR-события: `radar.wave.emitted` (`PolarWaveDto`), `radar.echo.received` (`PolarEchoDto`), `radar.alert.received`, `radar.waves.synced`, `comms.message.received` с `bearingDeg/senderGlyph/receivedAtUtc`.
- По прямому указанию оператора новые юнит-тесты на этапе 2 не добавлялись (отступление от issue 2.1/2.2/2.6); прогнаны существующие тесты: ядро 808/808, UI 163/163, MCP 44/44, `dotnet build` 0 ошибок. Push/деплой не выполнялись.

## Real-Time этап 1 (`[Добавлено 2026-12-20]`, issues #20–#26)

- `src/Izotope.Server/Realtime/` (namespace `Izotope.Server.Realtime`): `RealtimeEventEnvelope`, `TickBundleEnvelope`, `StreamEventHistory` (200/stream), `IRealtimeBuffer`/`RealtimeBuffer` (scoped), `IRealtimeDispatcher`/`SignalRRealtimeDispatcher`, `RealtimeTicketStore`, `GameHub` (`/hubs/game`), `RealtimeFlushMiddleware`, payload DTO (`FuelUpdatedPayload` v2 и др.).
- Ticket: `POST /api/auth/realtime-ticket` (`EndpointHost.Game`) → `{ticket, expiresInSeconds:30, hubUrl:"/hubs/game"}`; `GameHub` auth по `?ticket=` или `Bearer`.
- `RealtimeFlushMiddleware` после `AuthMiddleware`/`IdempotencyMiddleware`; `CausationId` из `Idempotency-Key`; события из команд и фаз 100–400 (`ReceiveEvent` / `ReceiveTickBundle` + `clock.tick`).
- `EntityCommandGate` добавлен в `GlyphEndpoint` (`course`/`heading`), `AntennaEndpoint` (`mode`), `SignalEndpoint` (`pulse`/`chat`).
- `Izotope.Core`, `wwwroot`, `Data/*.json`, `Izotope.Constructors` не менялись. `deploy-test.yml` триггерится и на `feature/cursor-realtime-ui`.
- Проверки этапа 1: `dotnet build` 0 ошибок; `dotnet test` 808/808; UI 163/163; MCP 44/44. Push/деплой не выполнялись.

## Задачи — GitHub Issues (`[Добавлено 2026-12-20]`)

- Issue #19 (0 топлива/дрейф из-за установленной ячейки 101): метки `// Issue #19:` расставлены в 22 связанных местах кода (Core/Server/UI).
- #19 исправлено: `fill` = весь Protium в баке включая установленную ячейку 101; state v2, legacy state мигрирует `fill + installedProtium`; `CargoProtium = balance − fill`, `FreeTankReserve` для `FreeCargoMass`; `CargoBook.Stacks` учитывает ячейку. Тесты ядра 793. `bp_lab_n_9da9fd0a` имеет `ai` и `speed`; test-мир пересобран.
## Правило деплоя prod (`[Добавлено 2026-12-20]`)

- Prod обновляется **только** `bash scripts/ci/sync-test-to-prod.sh` (или workflow `Deploy production` / `Sync test to production`, `confirm=DEPLOY|SYNC`). `deploy.sh prod` для отдельной сборки запрещён — только побайтовая копия `test/current` (`src`+`scripts`) с проверкой sha256-манифеста до/после.
- После каждого `Deploy test` prod отстаёт по SHA; перед отчётом «прод актуален» синхронизировать и проверить: `cat /opt/izotope/test/deployed.sha` == `cat /opt/izotope/prod/deployed.sha`, `diff -rq /opt/izotope/test/current/src /opt/izotope/prod/current/src` пусто, healthcheck prod/test OK.
- Браузерный кэш UI: статика `.html/.js/.css/.json` с `Cache-Control: no-cache, must-revalidate` (`StaticFileCachePolicy`); при правках UI поднимать `?v=...` в HTML.

План, очередь и пометка в коде — только https://github.com/sde-search/IZOTOPE/issues (`sde-search/IZOTOPE`). OpenCode читает это из `AGENTS.md` (подключён в `opencode.jsonc` → `instructions`) и из промпта субагента `reviewer`. Новый файл в `Documents/plans/` не создавать. В коде: `// Issue #N: <суть>`. Старые планы не удалять. Агент, закончивший шаг, сам закрывает issue командой `gh issue close N --repo sde-search/IZOTOPE` после зелёных build/test. `Fixes #N` не закрывает: коммиты не попадают в `main`. `[Добавлено 2026-12-20]` Удалены 15 веток-предков на origin и local. Живые: `feature/cursor-postgres-ledger` и `main`.

## Явный бак Protium (`[Добавлено 2026-12-20]`)

- Ключ state `fuel.tank` `{fill}`. Нет ключа — как раньше весь свободный 101 до ёмкости. Issue #16.
- Перекачка #17: `POST /api/mechanics/tank/execute` `direction=to_tank|to_cargo` + `amount` (нужно свойство `tank`), `SetStateEffect` на `fuel.tank`, без Transfer. `FuelTankPump` в Core, `TankPumpCommand` в `Features/Mechanics/Tank`. UI/MCP — #18.
- #18: мостик — поле + «В бак»/«В трюм», показывает `fill/capacity` и `cargoProtium`; MCP — `izotope_fuel_pump` (33 инструмента).
- CI #14: `deploy-test.yml` гоняет `python3 -m unittest discover -s mcp/tests -v` до `deploy.sh`.
- UI-фикс: `index.html` — кнопка «Карта» в шапке; `?v=20261220-sync` у статики; `map.js` берёт координаты своего корабля по `shipEntityId` из `/api/auth/me` (не первого kind 3) и не фокусирует `undefined`. Тесты UI 163.
- Синхронизация test→prod: `scripts/ci/sync-test-to-prod.sh` (и workflow `sync-prod.yml`, `confirm=SYNC`) копирует готовый `test/current` (`src`+`scripts`) в prod без пересборки, сверяет sha256 всех файлов и symlink-цели, сохраняет ключи prod и `/opt/izotope/data`, перезапускает prod, healthcheck, откат при ошибке. Статика `.html/.js/.css/.json` — `Cache-Control: no-cache, must-revalidate` (`StaticFileCachePolicy`). Тесты: ядро 790.
- Фикс 500 генерации test-ключа на конструкторе: `TestEnvConnectionString` читает `/etc/izotope/test.env` только с try/catch и падает на `/opt/izotope/test/test-db.env` (создаёт `deploy.sh`, 0600 pppo); `AdminTestKeyEndpoint` ловит ошибки test-БД → 503 JSON. Тесты: ядро 784, UI 161.
- #3: свои построенные корабли — `entityId` в `/api/glyphs/self?entityId=`, `/api/navigation/status?entityId=`, теле `course|heading`; `OwnedEntityRules` проверяет владение и свойство скорости (`400` без speed, `403` чужая, `404` нет); `GET /api/mechanics/objects` → `hasSpeed`; AI `fly_to` требует speed (`SpeedLawKeys`), `PUT ai/program` проверяет; карта шлёт `entityId` выбранного своего объекта с `hasSpeed`. Тесты: ядро 782, UI 160.
- #8: легаси `fly_to x/y` мигрирует в глиф через `GlyphCodec` (Core-делегат, `AiStep` не пишет `x/y`); стили глифа в `map.css`; `AiMechanic` — partial (`AiMechanic.cs` + `.Steps.cs`); `AdminKeyGuard` сравнивает SHA-256; `/map.html` ведёт в `/admin.html`, подсказка про `izo_admin_key`, тики только с админ-ключом, публичные ссылки на карту убраны. Тесты: ядро 777, UI 159.
- OpenCode MCP (#12): `opencode.jsonc` → test-игра `http://192.168.1.105:7778`, test-конструктор `http://192.168.1.105:5181`; ключ: `IZOTOPE_API_KEY` → `.agent_api_key` → `dev-key` на test-игре; дефолты клиентов `7777`/`5180` не тронуты. #13: `mcp/` — контракт, менять в том же шаге, что API; секции «Когда менять mcp» в README/playbook §8.

## Тестовые ключи в админке (`[Добавлено 2026-12-20]`)

- `/admin.html` → `POST /api/admin/test-keys`: новый игрок test-БД, ключ `izo_…` один раз в ответе, корабль как у 1001. Issue #15.

## Порт добычи, ИИ mine, auto-key (`[Добавлено 2026-12-20]`)

- Цель добычи не метод `IWorldView`: `IMiningTargetLookup`, `MiningTargetQuery`, SQL в `WorldView`.
- Сброс вещества — только канал `key`; шаг `mine` выбирает `selectedSubstance` и включает канал.
- `auto-key` только на конструкторе; карта на игре — Bearer игрока (`MapAccessGuard`).
- Полёт/топливо: issue #9. `ISpeedLaw`, `IFlightFuelBurner`, `IIdleFuelHarvester`, `FuelConversion`. Токен GitHub: `secret-tool lookup service github account izotope`.
- Авто-Map*: issue #10. `EndpointMapper` + `EndpointHost`; админка явная.

## MCP конструктора `izotope_lab_*` — сделано (`[Добавлено 2026-12-17]`)

`[Устарело 2026-12-17]` Следующая задача сессии — MCP конструктора для слабой модели (код ещё не написан). `[Изменено 2026-12-17]` Задача выполнена, план `Documents/plans/2026-12-17_12-42_mcp_constructor_for_small_llm.md`.

- В существующем `mcp/` (stdio MCP 0.5.0, 28 инструментов: 21 игровой + 7 `izotope_lab_*`) добавлены чтение механик/веществ/свойств/чертежей, превью чертежа, сохранение свойства и чертежа. Порт конструктора `IZOTOPE_CONSTRUCTORS_URL` (по умолчанию `http://127.0.0.1:5180`), игровой `IZOTOPE_BASE_URL` (7777) не менялся.
- `mcp/constructor_client.py` — stdlib-клиент к `/api/dev/*`, `Idempotency-Key` uuid4 генерирует Python. `mcp/lab_validation.py`, `mcp/lab_blueprint_args.py`, `mcp/lab_coverage.py` — валидация и проверка покрытия. `mcp/tests/test_lab_tools.py` — 31 unittest-тест.
- `izotope_lab_save_property`: неизвестный непустой `reader` → отказ «нужен код», файл не пишется; вещества только из 58 без дублей. `izotope_lab_save_blueprint`: сначала preview, при непокрытии `sharePermille < 10` (≥ 1%) или ошибке preview не сохраняет.
- `IMechanic` конструктор не создаёт; рецепты, оси, имена веществ и `POST /api/blueprints/install` не пишутся; `Data/*.json` не коммитить без указания. В `main` не вливать.
- Проверка live на локальном конструкторе 5180 (изолированный `CONTENT_ROOT`): отказ `scanner` без записи, отказ непокрытого чертежа без записи, сохранение валидных свойства и чертежа. Документация: `mcp/README.md`, `mcp/AGENT_PLAYBOOK.md` §6.

## Запись Data/*.json только через конструктор (`[Добавлено 2026-12-18]`)

- В `Izotope.Server` middleware `DevWriteGuard` (`Features/Materials/DevWriteGuard.cs`) подключён в `Program.cs` до `UseAuthMiddleware`/`IdempotencyMiddleware`/`Map*Endpoints`; не подключён в `Izotope.Constructors`.
- Для `/api/dev/*`: `GET`/`HEAD`/`OPTIONS` и read-only `POST /api/dev/blueprints/preview`, `POST /api/dev/mechanics/speed/calc` разрешены; остальные `POST`/`PUT`/`PATCH`/`DELETE` → `403` JSON `{ "error": "Запись в Data доступна только через конструктор (порты 5180/5181)." }` до аутентификации и idempotency.
- Документ: `docs/data_editing.md`; тесты: `DevWriteGuardTests`.

## Единый Data и синхронизация (`[Добавлено 2026-12-18]`)

- `/opt/izotope/data` — единый Data-каталог для test/prod; `/opt/izotope/{test,prod}/data` → symlink; бэкапы в `/opt/izotope/data.backups/`. В релизе `src/Izotope.Server/Data` → symlink на `/opt/izotope/data`.
- `scripts/ci/deploy.sh`: общий каталог, миграция старого `data` в `data.backup.<ts>`, существующие файлы не перезаписывает; `IZOTOPE_SYNC_DATA=1` — из релиза. `scripts/ci/sync-data.sh push|pull` — локальный репозиторий ↔ сервер (бэкап, 5 последних). Документ `docs/data_editing.md`, `docs/ci_cd.md`.
- Hot-reload: `MaterialTraitFileStore`, `RecipeFileStore`, `SubstanceNameFileStore`, `TraitAxisNameFileStore` перечитывают по mtime+length, пишут через `AtomicFile` (tmp+move), применяют к реестрам; `MaterialTraitRegistry`/`RecipeRegistry` — `ConcurrentDictionary`. `FileStoreSyncTests` (8), ядро 457, UI 115.
- Сервер: `DevWriteGuard` блокирует мутации `/api/dev/*` (кроме preview/calc), пишет только конструктор 5180/5181.

## Топливо: бак, масса, остаток (`[Добавлено 2026-12-18]`)

- `FuelCapacityRules.Validate` (Core) проверяет: масса ячеек с `fuel.burn_substance` ≤ `TankCapacity.Resolve(properties, hull).Capacity`. Вызывается в `CustomBlueprintEndpoint.ErrorsOf` (превью/сохранение) и `GenesisComposition.Build` (по масштабированному lab-составу). Ошибка: «Топливо в чертеже: X, ёмкость бака: Y — уменьшите ячейку топлива или увеличьте capacity».
- `GenesisComposition` больше не добавляет `StarterShipProtium` к lab-составу (только legacy-путь). `Genesis` читает `Data/game_properties.json` через `PropertyCatalogFile` (`IZOTOPE_GAME_PROPERTIES`, иначе поиск `src/Izotope.Server/Data/game_properties.json`), передаёт каталог в `WorldGenerator` → `GenesisComposition.Build`.
- `FuelSettings`: по умолчанию `mass_mode = total`, `reference_mass = 0`; `WithDryMass` в `ShipFuelProfile` подставляет сухую массу (сумму ячеек) при `0`. На старте 410/ч, растёт от лишней массы/груза.
- `FuelEntropyRemainder` (Core) хранит `remainderPermille` (‰ кванта) и `lastTurn` в `world_entities.state["fuel.entropy"]`; при 1000‰ `FuelTurnHandler` переводит 1 квант `burn_substance` со счёта корабля в `ENTROPY_SINK` в той же пачке `ConvertSubstanceAsync` (новый необязательный `entropyDust`, детерминированный id шаг 2). Повтор того же хода остаток не удваивает.
- Данные: `bp_lab_n_193784f4` ячейка 101 масса `10 → 1` (≈48.5 тыс. при массе 5 млн, ≤ бака 50 000); `prop_n_90dc4265` `mass_mode = "total"`, `reference_mass` не задан (=0, сухая масса).
- План: `Documents/plans/2026-12-18_10-50_fuel_tank_and_mass.md`.

## Механика добычи `mining` — шаг 1 (`[Устарело 2026-12-18]`)

`[Устарело 2026-12-18]` Ключ `mining` и ось `composition_trait` заменены на `mining.t1`/`mining.t2`/`mining.t3` и `power_substance`; см. следующий раздел.

- `MiningMechanic : IMechanic` (`src/Izotope.Server/Features/Mechanics/Mining/MiningMechanic.cs`, ключ `mining`, `Title = "Добыча"`, `Unit = "квант/ч"`) авторегистрируется через `AddPropertyMechanics()`.
- `MiningSettings` (Core): 6 параметров — `tier1_rate`/`tier2_rate`/`tier3_rate` (Number, квант/ч, дефолты 60/40/20), `composition_trait` (Select из `TraitAxes.All`, дефолт `decayPower`), `composition_influence_permille` (Number, ‰, 0..1000, дефолт 500), `radius` (Number, ед., дефолт 5000); `From`/`Validate`, Number принимает `RandomSpec`, отрицательные в `From` откатываются к дефолтам.
- `MiningMath.RatePerHour` (Core): 0 без кормящих ячеек/КПД; `Σ ставок × КПД канала / 1000 × (1000 − влияние + влияние × средняя ось состава / 1000) / 1000`; ось состава — среднее по массе ячеек, кормящих свойства `mining` (если таких свойств нет — все ячейки); насыщение к `long.MaxValue`.
- Свойство «Добыча» (`prop_n_b592bb1c`, `reader = mining`, вещества 322/208/107) в общем `/opt/izotope/data/game_properties.json` после перезапуска/деплоя получит поля; `active` — при покрытии веществ свойства ячейками чертежа; `params` пустые — заполнить значениями в property-lab. Команд/тика/переноса квантов пока нет.
- Тесты: `tests/Izotope.Core.Tests/MiningMechanicTests.cs` (11), всего 468. План: `Documents/plans/2026-12-18_11-40_mining_mechanic_iface.md`; `docs/trait_axes.md` (ось читает `MiningMath` по `composition_trait`).

## Механика добычи `mining.t1/t2/t3` — полный закон (`[Добавлено 2026-12-18]`)

- Три механики `MiningT1Mechanic`/`MiningT2Mechanic`/`MiningT3Mechanic : MiningMechanicBase : IAsyncTurnMechanic` (`Features/Mechanics/Mining/`), ключи `mining.t1`, `mining.t2`, `mining.t3`; старый `MiningMechanic.cs` удалён.
- `MiningSettings` (Core): 7 параметров на тир — `rate` (квант/ч, 60/40/20), `power_substance` (Ledger, 110/206/321 — свободные вещества T1/T2/T3), `min_radius_days` (1), `max_radius_days` (10), `units_per_day` (1000), `target` (`any`/`star`/`planet`), `substance_pick` (`lowest`/`highest`/`richest`); `Validate` проверяет свой ярус `power_substance`, неотрицательность, `max≥min`, `units_per_day>0`, Select.
- `MiningMath` (Core): `TransferAmount = rate × channel.EfficiencyPermille / 1000` (0 без покрытия), `PowerSharePermille` (доля массы `power_substance` в кормящих ячейках), `StarRadiusDays = min + (max−min)×share/1000`, `StarRadiusUnits = дни × units_per_day`, `TargetKindAllowed`/`InReach` (звезда — радиус, прочие — точное `x,y`; `PlayerShip`/`Ship` исключены), `PickSubstance` (вещества своего тира).
- Часовой тик: обязателен `cargo`; свободный трюм через `CargoCapacity`/`TankCapacity`/`CargoBook`; один `TransferEffect` цель→корабль 1:1, без потерь и `ENTROPY_SINK`.
- Тесты: `MiningSettingsTests`, `MiningMathTests`, `MiningMechanicTests`; всего 506. План: `Documents/plans/2026-12-18_12-05_mining_full_law.md`; `docs/trait_axes.md` (ось mining не читается).

## Добыча в конструкторе: вещества, свойства, чертёж (`[Добавлено 2026-12-18]`)

- Вещества мощности переименованы через конструктор `5181`: `110` → `T1_Catalyst`, `206` → `T2_Helios`, `321` → `T3_Tachyon` (`Data/substance_names.json`).
- Свойства: `prop_n_b592bb1c` → «Добыча T1» (`mining.t1`, вещества 107/110, rate 60, power 110, радиус 1..3 дн.); `prop_t2_03ff8e16` «Добыча T2» (`mining.t2`, 208/206, rate 40, power 206, радиус 1..5 дн.); `prop_t3_04ff8fa9` «Добыча T3» (`mining.t3`, 322/321, rate 20, power 321, радиус 1..8 дн.); `units_per_day=1000`, `target=any`, `substance_pick=lowest`.
- Чертёж `bp_lab_n_9da9fd0a` «Буровой корабль» (`Ship`, масса 100, ячейки 107/110/208/206/322/321/101/301/315, свойства cargo/speed/tank/fuel/mining.t1/t2/t3). Превью: все 7 каналов `hasMechanic=true`, `covered=true`, добыча 21/29/20 квант/ч (с КПД состава).
- Live: `5181` и `7778` отдают механики `mining.t1/t2/t3` и новые свойства; имена на `7778` — старые до перезапуска (чтение материалов не обновляет имена); `Data/*.json` не коммитить, бэкапы `/tmp/bak_mining_*.json`.

## План производства `craft` (`[Устарело 2026-12-18]`)

`[Устарело 2026-12-18]` Первичный план/пробелы заменён финальным планом реализации; см. следующий раздел.

- План: `Documents/plans/2026-12-18_12-45_craft_mechanic_plan.md`. Код/данные не менялись; `craft` в `/api/dev/mechanics` и свойствах пока нет.
- Решения до кода: резерв материалов из трюма (escrow на старте или списание на завершении), правила размещения `ship`/`space`/`planet`/`star`, точный расход или излишек, материал T3 `303` → `T3_Fabricator` и нужен ли чертёж станка, перегенерация мира после правки стартового корабля, UI `/craft.html` или блок на мостике.

## План `craft` — финальные решения (`[Добавлено 2026-12-18]`)

- План: `Documents/plans/2026-12-18_13-03_craft_implementation_plan.md`; код/данные не менялись.
- Три тира `craft.t1/t2/t3`; материалы `T1_Fabricator` (109), `T2_Fabricator` (201), `T3_Fabricator` (303), общий `T2_Overclock` (209); чертежи станков T1/T2/T3 (tier-материал + 209 + 315; свойства `craft.tN` + `cargo`); стартовый корабль получает `303`/`209` и `craft.t3`.
- Параметры `rate`, `speed_substance` (209), `speed_coefficient_permille`, `fuel_substance` (101), `waste_substance` (216), `fuel_per_hour`; списание точного состава из свободного трюма при подтверждении в escrow, фиксация `randomMass`, 1 станок = 1 производство, без очереди/отмены; часовой тик: проверка топлива → сгорание Protium→Slag 1:1 → прогресс; при нехватке топлива стоит без списания; корабль — бак Protium, база/планета — трюм; завершение в ближайшей свободной точке или координатах/`parent` станции; запрет планеты/звезды в занятой точке; `GET /api/mechanics/craft/plan|status`, `POST /api/mechanics/craft.tN/execute`; UI-блок на мостике снизу справа в одном ряду с логами.
- Этап 1 (Core) готов: `CraftSettings`, `CraftMath`, `CraftPlacement`, `BlueprintRecipeMath`; тесты `CraftSettingsTests`/`CraftMathTests`/`CraftPlacementTests`, всего 541; сервер/UI/данные — дальше.
- Этап 2a готов: `CraftEscrow = 6`, `TransferBatchEffect`/handler, `ConvertSubstanceEffect`/handler, `BuildEntityEffect.ComponentsFrom`, `BlueprintInfo.Nodes` + заполнение в `BlueprintCatalogProvider`; `CraftEffectsTests` (7), всего 548.
- Этап 2b готов: `Features/Mechanics/Craft/*` — 3 механики `craft.t1/t2/t3`, `CraftCommand` (escrow, снимок `randomMass`, 1 заказ без очереди/отмены), `CraftTick` (топливо Protium→Slag, остановка без топлива, прогресс по КПД/доле скорости, завершение из escrow), `CraftPlacementResolver`, `CraftEndpoints` (`blueprints/plan/status`), `MapCraftEndpoints()` в `Program.cs`; `CraftMechanicTests` (17), всего 565.
- Этап 3 (UI) готов: `craft.js` + блок «06 Производство» на мостике в одном нижнем ряду с логами, стили в `cockpit.css`, `index.html`; UI-тесты `craft.test.js` (6) + моки harness, всего 565 ядра / 121 UI.
- Этап 4 (данные/live) готов: через `5181` — `109→T1_Fabricator`, `201→T2_Fabricator`, `303→T3_Fabricator`, `209→T2_Overclock`; свойства `prop_t1_7b4dbfc3`/`prop_t2_7c4dc156`/`prop_t3_7d4dc2e9` (`craft.t1/t2/t3`); чертежи `bp_lab_t1_8593b380`/`bp_lab_t2_8893b839`/`bp_lab_t3_8793b6a6` «Крафтовый станок T1/T2/T3»; `bp_lab_n_193784f4` с ячейками 303/209 и `craft.t3`. Live `5181/7778`: ключи/команды/свойства на месте; `plan|status` → 400 «нет свойства механики craft» у старого корабля в PostgreSQL (мир не перегенерирован). Перед регенерацией: масса ячейки `101` на сервере `10` → при массе чертежа 132 и массе 5 000 000 ≈378 787 > бак 50 000; локальный эталон `1`. `Data/*.json` не коммитить; бэкапы `/tmp/bak_craft_*.json`.

## CI/CD, сервер и деплой (`[Добавлено 2026-12-17]`)

### Сервер и доступ
- Сервер: `192.168.1.105` (также интерфейсы `192.168.1.131`, WireGuard `10.66.66.6`), Gitea: `http://192.168.1.105:3030/enot/IZOTOPE`.
- Полный SSH под `pppo` — ключ `~/.ssh/HOR-DOM` (`ssh -i ~/.ssh/HOR-DOM pppo@192.168.1.105`). `pppo` без sudo; root-операции — через пользователя `hermes` (`su - hermes`, пароль у оператора) и `sudo -n`. Docker-сокет доступен `hermes`. **Пароли/ключи в git не писать.**
- Ветка деплоя в Gitea: `feature/cursor-postgres-ledger` (она же default/HEAD репозитория). В `main` не вливать. Remotes локального клона: `origin` (GitHub) и `local` (Gitea `gitea-izotope:enot/IZOTOPE.git`). После commit срабатывает post-commit hook и пушит все ветки в оба remote — любой коммит в эту ветку сразу запускает `Deploy test`.
- Перед правками: `git fetch local --prune`, сверить `HEAD` с `local/feature/cursor-postgres-ledger`. Локальные правки `src/Izotope.Server/Data/*.json` сохранять через stash / не коммитить.

### Сервисы и ссылки
| Окружение | Сервис | Порт | URL |
|---|---|---|---|
| prod | `izotope-prod-server` | 7777 | `http://192.168.1.105:7777/` |
| prod | `izotope-prod-constructors` | 5180 | `http://192.168.1.105:5180/constructors.html` |
| test | `izotope-test-server` | 7778 | `http://192.168.1.105:7778/` |
| test | `izotope-test-constructors` | 5181 | `http://192.168.1.105:5181/constructors.html` |

- Health: `GET /api/world/overview` → `isWorldGenerated: true`, `conservationSummary.isBalanced: true`, есть сущности/корабль; `GET /api/dev/mechanics` → `200`.
- Изолированные БД PostgreSQL 17 в Docker `izotope-postgres` (host port 5432): `izotope_test` и `izotope_prod`; Genesis выполнен для обеих один раз, повторно не запускать. На production-деплое мир и ledger-таблицы не пересоздаются.
- `/etc/izotope/{test,prod}.env` (root 0600) **обязаны** содержать и `ConnectionStrings__Izotope`, и `IZOTOPE_CONNECTION_STRING`: `appsettings.json` содержит `ConnectionStrings:Izotope` на дефолтную БД `izotope`, и без `ConnectionStrings__Izotope` сервер читает её вместо test/prod. Конструкторы — только `ASPNETCORE_URLS`.

### CI/CD и релизы
- Runner: host-systemd `izotope-act-runner.service` от `pppo`, `ExecStart=/usr/local/bin/act_runner daemon --config /opt/gitea/izotope-host-runner/config.yaml`, label `izotope-host:host`. Docker-runner `gitea-runner` для IZOTOPE не используется. Workflow: `runs-on: izotope-host`.
- `.gitea/workflows/deploy-test.yml`: push в `feature/cursor-postgres-ledger` → `dotnet build -c Release` → `dotnet test` (356, с `IZOTOPE_CONNECTION_STRING` на `izotope_test`) → `npm test` (107 UI) → `scripts/ci/deploy.sh test $GITHUB_SHA` → `healthcheck.sh test`.
- `.gitea/workflows/deploy-prod.yml`: **только** `workflow_dispatch` с `sha` (полный 40-hex) и `confirm=DEPLOY`; проверяет, что `/opt/izotope/test/deployed.sha == sha` и healthcheck test зелёный, затем `deploy.sh prod <sha>` + healthcheck prod. Без команды оператора prod не трогать.
- `.gitea/workflows/rollback.yml`: `workflow_dispatch`, `env=test|prod`, `confirm=ROLLBACK` → `scripts/ci/rollback.sh` (запуск от `pppo`; из shell `hermes` симлинки/systemctl не работают). Проверен на test (#122/#123). Rollback меняет current/previous местами, `deployed.sha` берёт полный SHA из `.deployed_sha` предыдущего релиза.
- Каталоги: `/opt/izotope/<env>/releases/<short12>/src/{Izotope.Server,Izotope.Constructors}`, symlink `current`/`previous`, `data/` (устойчивые runtime `Data/*.json`, symlink из релиза), `.api_key`, `.agent_api_key`, `deployed.sha` (полный SHA), `.deployed_sha` внутри релиза. `deploy.sh` сохраняет ключи и Data, ждёт `/api/dev/mechanics` после restart (healthcheck ретраит), при провале healthcheck откатывает на previous.
- После `systemctl restart` healthcheck должен ретраить (`restart_and_wait` в deploy/rollback); healthcheck ищет `isBalanced` внутри `conservationSummary` (не верхний уровень JSON).
- Текущее состояние на 2026-12-17: все 4 сервиса + runner active; prod на `145cf5f...` до команды оператора; test — последний успешный `Deploy test`. Проверять: `cat /opt/izotope/{test,prod}/deployed.sha`, `systemctl is-active ...`.

### Уведомления ntfy (`[Добавлено 2026-12-17]`)
- `INotificationService`/`NtfyNotificationService` (Server/Services): POST `text/plain` UTF-8 на `<Notifications:Url>/<Topic>` — по умолчанию `https://ntfy.sh/izotope`; env `IZOTOPE_NTFY_URL`, `IZOTOPE_NTFY_TOPIC`, `Notifications:Enabled`. Ошибки отправки проглатываются, игру не ломают.
- События: отправление в путь (course/heading/navigation курсы), каждые 10% бака (`FuelNotificationMath.ConsumedBucket`, после списания топлива в `FuelTurnHandler`), остановка (пустой бак/завершение полёта по азимуту) и достижение цели (прибытие в `MovementAndFuelPhase`). Документ — `docs/notifications.md`.
- Переключатели test/prod в `/admin.html` (карточка «Уведомления ntfy»: Только TEST / Только PROD / Оба / Выключить всё): `PUT /api/admin/notifications` `{test, prod}` пишет `/opt/izotope/<env>/notifications.json` (`{enabled}`); `NotificationSettingsStore` + проверка в `NtfyNotificationService` при каждой отправке по `IZOTOPE_ENV` — без рестарта. Нет файла — включено; `Notifications:Enabled=false` главнее. В overview — `notifications: {enabled, fileExists}`. План: `Documents/plans/2026-12-17_22-25_admin_notification_switches.md`.

### Страница логов (`[Добавлено 2026-12-17]`)
- `/logs.html` — единая страница логов TEST/PROD (канонический адрес `http://192.168.1.105:5180/logs.html`; на других портах 302 на 5180, как `/admin.html`). Документ — `docs/admin.md` §Страница логов.
- API: `GET /api/admin/logs/sources`, `GET /api/admin/logs?source=<id>&lines=<N>` с `X-Admin-Key` (без `IZOTOPE_ADMIN_KEY` → 503, без/неверный ключ → 401; неизвестный source → 400; lines 1..2000, default 200). Whitelist 11 источников в `Features/Admin/AdminLogsService.cs`: journald (`test-server`, `prod-server`, `test-constructors`, `prod-constructors`, `runner`, `test-regen`, `prod-regen`) и файлы (`test-admin-regen-log`, `prod-admin-regen-log`, `test-admin-job`, `prod-admin-job` из `/opt/izotope/<env>/`; хвост до 2 МБ, ошибки в `error`, не 500). journalctl запускается без shell (`ArgumentList`), `-q -u <unit> -n N --no-pager -o short-iso`, таймаут 8 с.
- Frontend `wwwroot/logs.html|logs.js|logs.css`: авто-ключ `/api/admin/auto-key` (fallback `localStorage['izo_admin_key']`), выбор источника, 100/200/500/1000/2000 строк, «Обновить», «Автообновление (5 с)», `<pre>` с переносами, ссылка «Админка». Ссылка «Логи» добавлена в шапки `admin.html`, `flow.html`, `constructors.html`, `material-lab.html`, `property-lab.html`, `blueprint-lab.html`, `index.html`, `map.html`, `substances.html`, `blueprints.html`.
- Тесты: `AdminLogsTests` (whitelist, lines, файл, journal-runner, ошибки, 401/503), `AdminPageRedirectTests` (редирект `/logs.html`), `tests/ui/logs.test.js` (3). Проверено: `dotnet test` — 388, UI — 112.

### Админка и версия (`[Добавлено 2026-12-17]`)
- Страница `/admin.html` — единая админка с каноническим адресом `http://192.168.1.105:5180/admin.html`; на портах `7777`, `7778`, `5181` `GET /admin.html` отвечает `302` на `http://<hostname>:5180/admin.html` (`AdminPageRedirect.UseSingleAdminPage()` до `UseStaticFiles` в `Program.cs` Server/Constructors; API админки остаётся на всех портах); заголовок «единая админка для TEST и PROD», раздел ссылок «Сервисы» — 4 сервиса без «Админки TEST/PROD». Ключ админа подставляется автоматически из `GET /api/admin/auto-key`; `GET /api/admin/overview`, настройки мира `PUT /api/admin/settings/{env}`, `POST /api/admin/service/{env}/{server|constructors}/{start|stop|restart}`, `POST /api/admin/world/{env}/regenerate` (`confirm=REGENERATE`). Авторизация — заголовок `X-Admin-Key`; ключ в `/etc/izotope/*.env` `IZOTOPE_ADMIN_KEY` (общий для всех 4) и файл `/opt/izotope/admin.key` (pppo 0600). Мутации требуют `Idempotency-Key`. Подробности — `docs/admin.md`.
- Настройки мира (`WorldSettings`: `stars` 1..5000, `planets` 0..20000, `seed`, `starMass`, `planetMass`, `starterProtium`) лежат в `/opt/izotope/<env>/world_settings.json`; пересборка запускает systemd `izotope-world-regen@<env>.service` → `scripts/ci/regenerate-world.sh`: стоп игры, Genesis с `IZOTOPE_RESET_WORLD=1`, `IZOTOPE_WORLD_SETTINGS`, `IZOTOPE_KEY_DIR`, `GenesisReset` (чистит ledger/entities/players/events/waves/explored/nav/antenna/world_state), копирование новых `.api_key`/`.agent_api_key` во все релизы, старт игры, healthcheck; статус — `/opt/izotope/<env>/admin_job.json`, журнал `admin_regen.log`. `deploy.sh` публикует `Izotope.Genesis`, копирует `genesis_config.json` и `scripts/ci` в релиз.
- Версия `1`: `Directory.Build.props` (`Version=1`, `InformationalVersion=1`) + `AppVersion.Number`; `GET /api/version` в Server и Constructors; `wwwroot/version.js` подключён ко всем HTML-страницам, показывает бейдж `v1 · админка` со ссылкой на `/admin.html`; на админке версия в заголовке из overview.
- Админка показывает версии игры/конструктора (`server.version`/`constructors.version`), аптайм сервисов (`uptimeSeconds` от `ActiveEnterTimestamp`) и время последней пересборки мира (`worldRebuiltAt`/`sinceRebuildSeconds`).
- При изменении админ-API/скрипта/юнита: после push в Gitea test обновится сам; для prod — вручную после команды оператора.

### Ключи авторизации
- Ключи test и prod раздельные: `.api_key` (игрок 1001) и `.agent_api_key` (игрок 1002) лежат в `/opt/izotope/<env>/` и во всех `releases/<sha>/` окружения. Genesis перезаписывает корневой `.api_key` — после запуска Genesis для окружения сразу сохранить его только в это окружение; не копировать один ключ в оба.
- Ротация/потеря: `izo_` + 32 hex (агент `izo_agent_` + 32 hex); в `players` `key_hash` = sha256 hex, `key_prefix` = первые 8 символов (агент первые 14); обновить файлы во всех релизах окружения.
- Проверка: `GET /api/auth/dev-key` и `GET /api/auth/me` с Bearer → 200. На 2026-12-17 ключи test пересозданы (1001 `izo_8ef2`, 1002 `izo_agent_0067`), prod остался `izo_a171`; старый test ключ был равен prod и давал 401 — исправлено.

### Автозапуск и восстановление
- Все `izotope-*` systemd-юниты `enabled`; `Restart=always`, `RestartSec=5`, `StartLimitIntervalSec=0` (бесконечные перезапуски). Игровые серверы: `After/Wants=network-online.target docker.service`; конструкторы: `network-online.target`.
- `docker.service` enabled; контейнеры `izotope-postgres`, `gitea`, `gitea-runner` — `restart=always`.
- Проверено: `SIGKILL` test-сервера и test-конструктора → systemd поднял автоматически за ~5 с, порты отвечают. Реальный ребут сервера не выполнялся; конфигурация для него готова.
- Шаблоны юнитов — `deploy/systemd/` (включая `izotope-act-runner.service`), документация — `docs/ci_cd.md`.

### Команды/промты для агента
- Проверить последние прогоны Gitea API (basic auth оператора, в git не писать):
  `GET http://192.168.1.105:3030/api/v1/repos/enot/IZOTOPE/actions/runs?limit=5`.
- Запустить prod после команды оператора (`confirm=DEPLOY`, SHA = `cat /opt/izotope/test/deployed.sha`):
  `POST .../actions/workflows/deploy-prod.yml/dispatches` body `{"ref":"feature/cursor-postgres-ledger","inputs":{"sha":"<full-sha>","confirm":"DEPLOY"}}`.
- Откат: `POST .../actions/workflows/rollback.yml/dispatches` body `{"ref":"feature/cursor-postgres-ledger","inputs":{"env":"test|prod","confirm":"ROLLBACK"}}`.
- Промт на изменение: «Сделай <задача>. Проверь build/test (UI при необходимости), обнови AGENTS.md, закоммить и запушь в origin и local; prod не трогай, дождись Deploy test success, дай ссылки/статус».
- Промт на прод: «Оператор сказал выкатить в prod. Проверь test SHA и healthcheck, запусти Deploy production с этим SHA и confirm=DEPLOY, дождись success, проверь 4 URL/overview/mechanics, отчитайся».
- Промт на откат: «Откати <test|prod>: запусти Rollback workflow, проверь deployed.sha и healthcheck».
- После любых изменений, затрагивающих git/CI/CD/скрипты — запись в `AGENTS.md` в том же коммите и запуш в оба remote.

## Ветка Postgres-леджера (`[Добавлено 2026-12-17]`)

- Имя: `feature/cursor-postgres-ledger`. Не вливать в `main` и не тащить её коммиты в другие ветки.
- Зачем: боевая машина — AMD Phenom II X4 945, Debian 13, 7.8 ГиБ RAM. Официальный TigerBeetle собран под `x86_64_v3+aes` (AVX2, SSE4.2, AES-NI). Этого набора нет, плюс реплике нужно от 6 ГиБ. Клиентская `.so` на этом CPU тоже может упасть.
- На этой ветке источник правды о квантах — таблицы леджера в PostgreSQL. На всех остальных ветках запрет авторитативных балансов в Postgres остаётся, пакет `tigerbeetle` не удалять.
- Не ослаблять законы: целые кванты (`UInt128` в ядре, в SQL — `NUMERIC(39,0)`), остаток деления в `ENTROPY_SINK`, цепочка проводок = одна SQL-транзакция, в минус только `BIG_BANG` и чеканка, id перевода детерминированный. `Izotope.Core` не зависит от леджера.
- Спека: `docs/postgres_ledger.md`. План: `Documents/plans/2026-12-17_12-09_postgres_ledger_branch.md`.
- `[Устарело 2026-12-17]` Внедрение пошагово: `PostgresLedgerService` реализует `ILedgerService`; вызовы переведены на интерфейс.
- `[Добавлено 2026-12-17]` Реализовано: `SchemaInitializer` создаёт `ledger_accounts` и `ledger_transfers` (`NUMERIC(39,0)`); `PostgresLedgerService` (одна SQL-транзакция на пачку, блокировки по `account_id`, идемпотентность `transfer_id`, системные/игровые счета); DI сервера и `Genesis` на `ILedgerService`; тесты `PostgresLedgerServiceTests`; пакет `tigerbeetle` и `TigerBeetleLedgerService` удалены; `docker-compose` — только postgres; скрипты и ярлыки рабочего стола обновлены. План: `Documents/plans/2026-12-17_12-30_postgres_ledger_implementation.md`.
- Возврат: на новом сервере с AVX2 и AES-NI снова брать ветку, где леджер — TigerBeetle. Эту ветку в `main` не вливать. `git checkout` не переносит кванты: сыгранный мир либо рождается генезисом заново, либо переносится только после сверки сумм по каждому `LedgerId`.
`[Устарело 2026-12-14]` Запись от 11 декабря ниже про «скорость только в превью» и «бак/топливо ещё не сделаны» больше не действует. Актуальные пробелы — в конце файла.

## Последние коммиты

- `a7e727f` — автозапуск test/prod и runner: systemd `Restart=always`/`StartLimitIntervalSec=0`, зависимости от docker, `izotope-postgres` restart=always.
- `2767e31` — rollback workflow и актуализация CI/CD docs.
- `145cf5f` — `restart_and_wait` в deploy/rollback, `ConnectionStrings__Izotope` в env, healthcheck ищет `isBalanced` в `conservationSummary`.
- `aef95f2` — healthcheck retry, env `ConnectionStrings__Izotope`.
- `6843d4b` — host-runner `izotope-act-runner` / label `izotope-host:host`.
- `5b448ab` — CI/CD: deploy/healthcheck/rollback, systemd-юниты, workflows, Genesis test/prod, AGENTS/ci_cd.
- `862cfd1` — полный CI/CD pipeline (workflows, скрипты, docs, фикс порта конструктора).
- `1d8c348` — свойство = канал: свободный ключ, чистый лист, `IPropertyConsumer`, `SpeedConsumer`, `ChannelOf`, consumers/seed/clear.
- `41fd8b9` — свойство кормится содержанием ≥ 1% (доли, полезная масса, балласт).
- `7abf88a` — чертёж = ячейки с массой, плоский список, превью.
- `8f48ba5` — ctags-индекс C#+JS, `.tags` в `.gitignore`.
- Ранее: `dfd6ef4` (состав/использование в property-lab), `f01c337` (имена веществ), `b957dcb`/`ce4a468` (правила AGENTS).

## Рабочее дерево

- `src/Izotope.Server/Data/game_properties.json` — пользовательские «Старение» и «Тест111», не коммитить без указания.
- `src/Izotope.Server/Data/lab_blueprints.json` — lab-чертежи «Звезда» (`bp_lab_n_ea6008e0`) и «Планета» (`bp_lab_n_69667b35`) из мира; тоже не коммитить без указания (правки от 2026-12-10).

## Где что лежит

| Слой | Файлы | Ответственность |
|---|---|---|
| Core/Blueprints | `GameProperty` (+`Description`), `PropertyRules`, `PropertyValue`, `PropertyChannel`, `MechanicContext`, `MechanicResult`, `MechanicParameter`, `PropertyCatalog`, `BlueprintGraph.Roles` | свойство-канал, покрытие, роли чертежа |
| Core/Mechanics | `IMechanic`, `IStatefulMechanic`, `ITurnMechanic`, `ICommandMechanic`, `IAsyncCommandMechanic`, `IAsyncTurnMechanic`, `CommandField` (+`LedgerMap`), `MechanicRuntimeContext`, `MechanicCommandContext`, `MechanicEffect` + `BuildEntityEffect`, `IWorldView`, `IBlueprintView`/`BlueprintInfo`, `MechanicChannels` | контракты подключаемых механик |
| Core/Blueprints | `BlueprintGraphNode` (`UInt128 Mass`), `BlueprintGraphRules` (`Validate`, `ToSlotNode`), `BlueprintSerializer`, `SlotNode` | чертёж и экземпляр |
| Core/Simulation | `SubstanceComposition` (доли), `RecipeRegistry`, `Tier1/2/3Recipes`, `IntegerShareDistributor`, `GenesisSynthesisPlanner`-входы | физика и рецепты |
| Core/Constants | `SubstanceNames` (дефолт + override), `SubstanceLedgers`, `UInt128StringJsonConverter` | реестр 58 и сериализация |
| Genesis | `GenesisComposition`, `GenesisSynthesisPlanner`, `GenesisSlotPopulator`, `GenesisSpawner` (выбор корабля по роли), `LabBlueprintCatalog` (`FindByRole`, `ComposeAligned`) | составы, spawn, общий план, слоты |
| Infrastructure | `CustomBlueprintJson`, `Postgres/*Repository` (+`WorldEventRepository`, `MechanicRecordRepository`), `TigerBeetle/*` | хранение, леджер |
| Infrastructure/Mechanics | `IEffectHandler`, `EffectExecutor`, `EffectContext`, обработчики эффектов (`BuildEntityEffectHandler`, `BuildEntityPlanner`, `Transfer`, `SetState`, `EmitEvent`, `CreatePlayer`, `DeleteEntity`) | атомарное применение эффектов |
| Server/Features/Properties | `PropertyEndpoint`, `MechanicEndpoint`, `Mechanics/SpeedMechanic` | каналы и параметры |
| Server/Services | `MechanicRegistry`, `PropertyMechanics` (обёртка превью), `PropertyFileStore`, `WorldView`, `MechanicContextBuilder`, `BlueprintCatalogProvider` | механики, файл свойств, мир, чертежи |
| Server/Features/Blueprints | `CustomBlueprintEndpoint`, `CustomBlueprintPayload`, `BlueprintEndpoint` (install) | чертежи, превью, установка |
| Server/Features/WorldOverview | `WorldOverviewEndpoint`, `SubstanceLedgerEndpoint`, `WorldMapEndpoint`, `WorldEntityEndpoint` (+`WorldEntityCompositionMath`, `WorldEntityDetailsDto`, `EntityCompositionLineDto`), `WorldOverviewMath` | обзор мира, реестр, карта, карточка состава сущности |
| Server/Features/Mechanics | `MechanicCommandEndpoint`, `Construction/ConstructionMechanic`, `ConstructionState`, `ConstructionMath`, `ConstructionSettings` | команды и механика постройки |
| Server/Features/Materials | `MaterialTraitEndpoint`, `MaterialNameEndpoint`, `RecipeEndpoint` | traits, имена, рецепты |
| Server/Services | `PropertyFileStore`, `SubstanceNameFileStore`, `LabBlueprintFileStore`, `ShipStatsProvider` | файлы данных и ТТХ |
| wwwroot | `property-lab.*`, `property-lab-composition.js`, `blueprint-lab.*`, `material-lab.*`, `map.*` | конструкторы и карта |
| Данные | `Data/material_traits.json`, `recipe_overrides.json`, `game_properties.json`, `lab_blueprints.json`, `substance_names.json` | правки автора |
| Тесты | `tests/Izotope.Core.Tests`, `tests/ui` (jsdom, `npm test`) | ядро и поведение UI |

## Текущие правила механик

- Вещество в ячейке: `Label + LedgerId + UInt128 Mass` (в JSON строкой). Все ячейки обязательны, `0 < Mass ≤ 10^30`.
- Чертёж — плоский список; `Links` читаются и игнорируются.
- Свойство = канал: `Id + Title + Substances + Reader + Parameters`. Ключ свободный `^[a-z0-9_.-]{1,40}$` или пусто.
- `world_entities` хранит `blueprint_id` и `properties` (id свойств); `spawn` в `genesis_config.json` создаёт экземпляры по lab-чертежам.
- Чертёж хранит необязательные `roles` (`player_start`, `builder`, `base`; формат `^[a-z0-9_.-]{1,40}$`, ≤10, без дублей); пусто — допустимо.
- Корабль игрока: `playerShip.blueprintId` (dev) → `playerShip.role` (ровно один Ship, иначе Genesis стоп) → `bp_ship_starter`; `mass` масштабирует ячейки, `ComposeAligned` выравнивает по партиям рецептов, слоты сходятся с массой.
- Ячейка кормит свойство, если вещество содержит цель с долей ≥ 1% (`FeedSharePermille`, шкала 1000). Шлак (216) рецепт сохраняет, но долю канала даёт 0.
- Масса ячеек живого объекта кладётся одним методом `EntityCellPlacement`: стройка из трюма, генезис из общего леджера. Слоты — `n{id ячейки}`.
- Полезная масса = `Σ масса × доля / 1000`; остаток — балласт, входит в общую массу.
- `CellShare` — максимум доли по веществам свойства (не сумма).
- Свойство хранит параметры механики (`params`); `PropertyRules` проверяет имена `^[a-z0-9_]{1,32}$`, значения ≤64 и схему.
- Механика: `speed` (`base=42`, `min=1`, `max=420`, `base × efficiency / 1000`, кламп, 0 без покрытия; `base≥0`, `min≥0`, `max≥min`). Другие — по мере написания.
- Все свойства одного ключа обязаны иметь одинаковые эффективные `params`; иначе `400`. `MechanicRegistry` и `PropertyMechanics` (обёртка) лежат в `Server/Services`.
- Механика может быть `IStatefulMechanic` (состояние JSONB в `world_entities.state` по ключу), `ITurnMechanic` (`OnTick` на тике, `MechanicTurnPhase`, `Order=400`) и `ICommandMechanic` (`CommandSchema`, `POST /api/mechanics/{key}/execute`).
- Механика только возвращает `MechanicEffect` (`Transfer/SetState/DeleteEntity/EmitEvent/CreatePlayer`); мир меняет `EffectExecutor` + обработчики, переводы `TransferFlags.Linked`, при ошибке — откат применённого.
- События механик идут в `world_events` (не `player_events`); приватные данные — `mechanic_records` (`IMechanicRecordStore`).
- `GameProperty.Description` (≤1000) — напоминание автору, в расчётах не участвует; правится в `/property-lab.html`, видно в `/blueprint-lab.html`.
- `/blueprint-lab.html`: подключение свойства автоматически добавляет недостающие ячейки под его вещества (`mass: "1"`, до `MAX_CELLS = 48`, без дублей).
- `ui-components.js|css` и `docs/ui_contract.md`: `UI_ICONS`, `uiStat`, `uiButton`, `speedUnit/speedIcon`; мостик показывает скорость всегда; `MovementAndFuelPhase` берёт актуальный `MaxSpeed` каждый тик.
- Карточка сущности: `GET /api/world/entity/{id}` (публичный) → `id/name/templateName/blueprintId/parentEntityId/x/y/totalMass/composition[{ledgerId,name,amount}]/properties`; `id` и `UInt128` строками; пустые слоты → `composition: []`, `totalMass: "0"`, неизвестный id → `404`. `/map.html`: выбор точки догружает состав (`state.entityCache`), `compositionHtml`, «Проложить курс» рядом.
- `/construction.html` + `construction.js`: план (`/api/mechanics/construction/plan`), статус очереди, таблица минимум/есть/хватает, увеличение массы, кнопка «Построить»; API пригодно для Unity.
- material-lab: ползунки без связей, числовые окна, бюджет 1000/рецепта, блокировка сохранения при превышении.
- Параметры: `unit`/`optionLabels` в `MechanicParameter` и `CommandField`; единицы в property-lab/construction/blueprint/map/material-lab.
- `fuel.economy`: `PermilleFuelModifier`, `FuelEconomyMechanic`; `ShipFuelProfile` (FuelSettings + модификаторы + масса/груз).
- `fuel`: `FuelSettings`/`FuelMath` (burn/receive/harvest/pulse/ledger/radius), `FuelMechanic`, `ShipFuelSettingsProvider`, `FindNearestStarAsync`; `MechanicParameterKind.Ledger`.
- `tank`: `TankCapacity` (default 10000, число/random, максимум), `TankMechanic`, `ShipStatsProvider` клампит топливо; `prop_n_f7e8cc0d` → tank/50000.
- `aging`: `lifetime_ticks` (тики), state `{lifetime,progress,expired}`, тик +1, одно событие; `prop_n_ca009e77` переведён в reader=aging.
- Свойства: Number-параметр может быть числом или JSON `RandomSpec`; редактор random в blueprint/property lab компактный, с русскими подписями и строками значений; `IRandomizer`/`Seed` в контекстах, `SpeedSettings`/`ConstructionSettings`/`CargoCapacity` разрешают random; UI property-lab — «случайно».
- Чертежи: `BlueprintGraphNode.RandomMass` (`range`/`weighted`/`choice`), seed `(worldSeed, entityId, blueprintId, cellId)`; Genesis бросает массу, samples API, UI «случайная масса»; этап 3 (свойства) не начат.
- `speed`: закон `SpeedMath` (base/min/max, reference_mass, mass_mode total/dry/withoutCargo, curve ratio/amount/sqrt, useful_factor, cargo_penalty); `ShipStatsProvider` применяет его к кораблю, иначе 42; калькулятор `POST /api/dev/mechanics/speed/calc`; в `/property-lab.html` блок «Проверить скорость».
- `cargo`: `capacity` (default 1000), команды `put`/`take` (`action`, `substance`, `amount`), один `TransferEffect`; `IWorldView.GetBalancesAsync` — 58 веществ; `GET /api/ship/cargo` — `capacitySource` (`property`/`hull`).
- `construction`: параметры `domain` (`space`/`ground`), `tick_unit` (`hour`/`day`), `rate`, `queue`, `radius`; команда `blueprintId` + `components` (JSON `LedgerId → количество`) + `targetEntityId`; `space: Ship/Base`, `ground: Base`; ячейки — минимум (`ValidateMinimum`), больше того же вещества разрешено и меняет массу/ТТХ, чужие запрещены; перед заказом проверяется баланс (`SourceEntity`/строитель); очередь в `state.construction.orders`; прогресс `rate × (1000 + efficiency(construction.speed) − efficiency(construction.slow)) / 1000`; `day` — раз в 24 хода.
- `[Устарело 2026-12-18]` `mining` (шаг 1): `MiningSettings`/`MiningMath`, `MiningMechanic : IMechanic`; параметры `tier1_rate`/`tier2_rate`/`tier3_rate` (60/40/20 квант/ч), `composition_trait` (`decayPower`), `composition_influence_permille` (500), `radius` (5000); `Evaluate` — квант/ч по КПД канала и оси состава; команд/тика/переноса квантов нет.
- `mining.t1/t2/t3`: `MiningSettings`/`MiningMath`, `MiningMechanicBase : IAsyncTurnMechanic` + 3 класса; `rate` 60/40/20 квант/ч, `power_substance` 110/206/321, `min_radius_days` 1, `max_radius_days` 10, `units_per_day` 1000, `target` any/star/planet, `substance_pick` lowest/highest/richest; часовой тик переносит 1:1 из цели в трюм при `cargo`; `Evaluate` — квант/ч.
- `BuildEntityEffect` создаёт запись и переводит компоненты со строителя; id — `world_state.next_entity_id`; `Base` — категория чертежа и шаблон сущности.
- Имена веществ: `T{tier}_{slug}{NN}`, правится хвост после `T{n}_`, файл `Data/substance_names.json`.

## Что работает / что заглушка

`[Устарело 2026-12-14]` Список ниже от 11 декабря сужал механики до превью скорости. Актуальный список — следующий.

**Работает (сверено с кодом 2026-12-14, MCP lab — 2026-12-17):** конструкторы на 5180; MCP `izotope_lab_*` (7 инструментов, порт 5180); свойство = вещества + ключ + параметры; доля ≥ 1% (`SubstanceComposition`); генезис из лабораторных чертежей и роль `player_start`; `ShipStatsProvider` применяет `SpeedMath`, если есть ключ `speed`; механики `speed`, `cargo`, `tank`, `fuel`, `fuel.economy`, `aging`, `construction`; тик механик — `MechanicTurnPhase`; `PropertyFileStore` перечитывает файл по mtime.

**Заглушки/пробелы:**
- `POST /api/blueprints/install` пишет только `blueprintId`, `applied: false`; массы ячеек в слоты корабля не переводятся, TigerBeetle при установке не трогается.
- Пример `scanner` есть в `PropertyCatalog.Examples`, класса `IMechanic` с ключом `scanner` нет. Сканер корабля остаётся на `ScannerSpecContributor`.
- Без свойства `speed` полёт идёт старым `MassAndPropulsionContributor` и может остаться на 42. Плоские лабораторные ячейки роли `engine`/`hull` не задают, оси их не читают (`docs/trait_axes.md`).
- `[Устарело 2026-12-20]` `ITurnPhase` больше не регистрируется (`TurnPhaseRegistrar` удалён, issue #11). Типы в Core оставлены. Дверь хода — `ITurnMechanic`. Пустой пункт в списке пробелов закрыт, не открывать новые законы через `ITurnPhase`.
- `BlueprintObjectStats` для объекта без массы всё ещё рисует скорость, щит, бак и расход из осей.

## Семь правок корректности (`[Добавлено 2026-12-18]`)

- План: `Documents/plans/2026-12-18_14-04_correctness_seven.md`.
- Откат эффектов: `SetStateEffectHandler` сохраняет прежний JSON (`GetMechanicStateAsync`), `EmitEventEffectHandler` удаляет своё событие по id, `EffectExecutor` откатывает дальше даже при ошибке отката и не теряет исходное исключение; переводы/конвертации имеют стабильные ключи отката (`ConvertRollbackKeys`, `AppliedTransferIds`).
- Владение: `world_entities.controller_player_id BIGINT NULL` (`WorldEntityRecord.ControllerPlayerId`), Genesis ставит `1001`/`1002`; `MechanicCommandEndpoint`/`CraftEndpoints` пускают только свой корабль или сущность с `ControllerPlayerId == player.PlayerId` (`403`), `entityId > long.MaxValue` → `400`; `EntityCommandGate` сериализует команды по сущности.
- Топливо/трюм: `CargoLedger` (Core) — `Free`, `ShipFuelReserve`, `FreeCargoMass`, `Fits`; `CraftCargo`/`MiningMechanicBase` используют его, бак резервирует только свободный Protium; `CraftSettings.Validate` требует совпадения прекурсоров fuel/waste («Топливо и отход должны сохранять прекурсоры»), `CraftTick` не жжёт топливо при ошибке параметров/`step == 0`/полном трюме; прогресс — `CraftMath.SaturatingAdd`.
- Добыча: `MiningMechanicBase` хранит `{"lastTickTurn":N}`, повтор хода пустой; чужие цели и (при неизвестном контроллере) не-звёзды/не-планеты пропускаются.
- Зависший заказ: `CraftTick.Abort` возвращает escrow станции, сбрасывает заказ и пишет событие; `CraftPlacementResolver` использует `FindAtAsync(x,y)` (без лимитов), `CraftPlacement.NearestFreeAsync` не бросает наружу; `Base` на планете/звезде остаётся в точке станции.
- Чертежи/тик: `BlueprintCatalogProvider.Cells` включает `randomMass` по `Min`; `EntityTemplates.ShipModule`; `MechanicTurnPhase` ловит ошибку механики и пишет `mechanic_error`; `FeatureIsolationTests` группирует `Features.Mechanics.<Name>`; превью проверяет топливо на масштабе `playerShip.mass` для `Ship`/`player_start`; `PropertyMechanics.Describe` = формат `MechanicRegistry.Describe` (есть `commands/stateful/turn`).
- Data/UI: `DataHotReloadService` раз в секунду применяет имена/оси/рецепты/характеристики; `craft.js` блокирует повторный запуск; `WorldEntityCompositionMath` документирует, что `slots` — проект, а не живой леджер.
- Проверки: `dotnet build` — 0 ошибок, `dotnet test` — 582, `cd tests/ui && npm test` — 122.
- Live test `fd9f9a0` (7778/5181): через конструктор исправлены `bp_lab_n_193784f4` (101→1), `prop_n_90dc4265` (`mass_mode=total`), `prop_n_b592bb1c` (`mining.t1` числа, радиус 1..3 дн., `units_per_day=1000`, `substance_pick=lowest`); тестовый мир пересобран через админку (Genesis PASS, `isWorldGenerated: true`); `/api/mechanics` — 13 ключей, `/api/dev/mechanics` отдаёт `commands`; крафт `plan/status` 200, запуск без материалов 400, чужой `entityId` 403.

## Стартовый груз и буровой корабль (`[Добавлено 2026-12-18]`)

- `playerShip.cargo` в `genesis_config.json` `[Изменено 2026-12-19]`: 101/107/110/206/208 по 100, 301/321/322 по 1000, 315×2000 (прежний состав 101/107/110×10, 208×50 устарел) — свободный груз игрока 1001 и агента 1002; обязан быть кратен `RecipeRegistry.GetExactBatch`, иначе Genesis откажет (остаток ушёл бы в энтропию).
- `GenesisComposition.WithPlayerCargo` добавляет груз, `GenesisSlotPopulator` вычитает его из `MintToEntity` перед ячейками; агентский корабль клонирует шаблон/чертёж/свойства/массу стартового корабля.
- Проверки: ядро 583, UI 122. План: `Documents/plans/2026-12-18_20-22_starter_cargo_drill_ship.md`.
- Live test `86a5d31` (7778/5181): `bp_lab_n_9da9fd0a` дополнен `mining.t1/t2`; мир пересобран (Genesis PASS); трюмы игрока `33720` и агента `34061` с грузом; `construction` + `+1ч` построили буровые `34062` (1001) и `34063` (1002) массой 100 с `mining.t1/t2/t3`.

## Протий в производстве и стройке (`[Добавлено 2026-12-19]`)

- Симптом на test (2026-12-19): в плане `craft.t3` для `bp_lab_n_9da9fd0a` не хватало `T1_Protium 10/0`, `T1_compound06 10/0`, `T1_Catalyst 10/0`; предыдущий live-тест `construction` израсходовал 100 из трюма `33720` на `34062`, а `FreeCargo` дополнительно скрывал свободный протий как топливный резерв.
- `CraftCargo.FreeCargo`: `баланс − установленные ячейки` для всех веществ, включая `101`; топливный резерв остаётся только в `FreeSpace`.
- `CraftCargo.FuelAvailable`: для корабля — общий баланс `fuel_substance` (согласовано с `FuelTurnHandler` и `/api/ship/fuel`), для базы — свободный трюм.
- `ConstructionCommand` и `GET /api/mechanics/construction/plan` проверяют свободный остаток плательщика (`CargoLedger.Free`), установленные ячейки списать нельзя.
- `genesis_config.json` `playerShip.cargo`: `101/107/110/206/208` по `100`, `301/321/322` по `1000`, `315×2000` — запас на 10 буровых кораблей.
- Тесты: `CraftMechanicTests` (+2), `ConstructionMechanicTests` (+1), `dotnet test` — 586, UI — 122. План: `Documents/plans/2026-12-19_15-30_craft_protium_starter_cargo.md`.
- Live `ce2ca40` (7778/5181): Deploy test OK, мир test пересобран через админку (`success`, Genesis PASS, `isWorldGenerated/isBalanced` true, ключ `33720` у 1001); `craft/plan` и `construction/plan` для `bp_lab_n_9da9fd0a` — `canCraft/canBuild: true`, все позиции `enough: true` (101 10/100), топливо 40750 ≥ 4; статус `order: null`. Заказ не запускался, чтобы не расходовать свежий груз.

## Трюм и таймеры UI (`[Добавлено 2026-12-19]`)

- Мостик: панель `04 // Топливо` (только бак/поток/шлак) и отдельная панель `05 // Трюм` с `#cargoBlock`; `renderCargo()` рисует `GET /api/ship/cargo` (`used / capacity`, строки `lines[]` с иконкой, именем и количеством; UInt128-строки без `Number()`, старый трюм сбрасывается перед запросом), пустой — «Трюм пуст.», без данных/ошибке — «Нет данных о трюме.». Журнал и производство перенумерованы в `06`/`07`.
- `ui-components.js`: `formatDuration(seconds)` → `N д N ч N мин N с`.
- `craft.js`: `#craftRemaining` с посекундным отсчётом из `remainingHours`; дедлайн по `window._clockState.nextMs`, ключ `blueprintId|progress|remainingHours|blocked`.
- `construction.js` + backend: `GET /api/mechanics/construction/status` отдаёт `tickUnit` и у заказа `remainingTicks` (ceil `remainingMass / step`, step с КПД `construction.speed`/`slow`; `step == 0` при остатке → `""`, UI `—`); `construction.js` рисует `до окончания: N д N ч N мин N с` и обновляет раз в секунду (`hour` = 3600 с, `day` = 86400 с), большие значения клампятся.
- Cache-busting: на `index.html` и `construction.html` версии `ui-components.js`, `cockpit.css/js`, `craft.js`, `construction.js` обновлены на `?v=20261219-cargo`.
- Тесты: `ConstructionPlanTests`, новый `tests/ui/cockpit.test.js`, `craft.test.js`, `construction.test.js`, `ui-contract.test.js`, `harness.js`; ядро 587/587, UI 129/129. План: `Documents/plans/2026-12-19_15-55_ui_cargo_and_countdown.md`.
- Live `bec7fa8` (7778/5181): Deploy test OK, мир test пересобран через админку (`success`, Genesis PASS, `isBalanced: true`); трюм 107/110/206/208×100, 301/321/322×1000, 315×2000 (`used 5400`), `craft/plan` и `construction/plan` для `bp_lab_n_9da9fd0a` — `canCraft/canBuild: true`, всё `enough: true`, топливо `40750 ≥ 4`; `construction/status` — `tickUnit: "hour"`, `orders: []`; статика `/` отдаёт `?v=20261219-cargo`, `cockpit.js` с `05 // Трюм`/`renderCargo`, `ui-components.js`/`craft.js`/`construction.js` с `formatDuration`, `construction.js` с `order-countdown`.

## Авто-версия `0.0.N` и хэш коммита (`[Добавлено 2026-12-19]`)

- `Directory.Build.targets` `SetIzotopeVersionFromGit` (до `GetAssemblyVersion`/`GetAssemblyAttributes`/`AddSourceRevisionToInformationalVersion`): `-p:IzotopeVersion` — `^[0-9]+$` → `0.0.<N>`, `^[0-9]+\.[0-9]+\.[0-9]+$` → как есть, пусто/невалидно → `0.0.0`; без параметра считает `0.0.<git rev-list --count HEAD>` (не цифры → `0.0.0`) и ставит `Version`/`InformationalVersion = 0.0.N`; SDK добавляет `+$(SourceRevisionId)`. `Directory.Build.props` — только `IncludeSourceRevisionInInformationalVersion=true`, статических `Version=1`/`AssemblyVersion`/`FileVersion`/`InformationalVersion=1` нет. Проверено: `-p:IzotopeVersion=0.0.223` → `0.0.223`, `-p:IzotopeVersion=223` → `0.0.223`, `garbage` → `0.0.0`, без `-p` → `0.0.223`; `dotnet build`: `AssemblyInformationalVersion = 0.0.223+0650179e8eae2608099ce5990d5b6996c1bf0af0` (HEAD 223).
- `AppVersion` (`src/Izotope.Core/Constants/AppVersion.cs`): `Number` (до `+`, fallback `0.0.0`), `Commit` (после `+`, 40 hex или пусто), `CommitShort` (первые 7 символов `Commit`, fallback пусто); публичный `Number` сохранён.
- `GET /api/version` (`VersionEndpoint`): `{ name:"IZOTOPE", version, commit, commitShort, assemblyVersion }`. `AdminControlService`: корень overview — `version`, `commit`, `commitShort`; `server`/`constructors` окружений — `version`, `commitShort` (читаются из `/api/version`, `commitShort` fallback — первые 7 `commit`).
- UI: `version.js` (`VERSION_FALLBACK='0.0.0'`, fetch `/api/version` с `{cache:'no-store'}`), `window.IZOTOPE_VERSION`, `window.IZOTOPE_COMMIT`, бейдж `v0.0.N · abc1234 · админка` (fallback `v0.0.0 · админка`), `data-version`, `data-commit`, обновляет `#adminVersion`. `admin.html` (`#adminVersion` placeholder `—`, `admin.js?v=20261219-version`, `version.js?v=20261219-version`), `admin.js`: `renderOverview` берёт `data.version || window.IZOTOPE_VERSION || '0.0.0'` и `data.commitShort || window.IZOTOPE_COMMIT || ''`, панель окружений показывает `v{version} · {commitShort}`. Все 13 HTML подключают `/version.js?v=20261219-version`.
- Коммиты: `scripts/git/hooks/prepare-commit-msg` (исполняемый) проверяет `\[v[0-9]+\.[0-9]+\.[0-9]+\]` только в первой непустой/некомментарной строке; если версии нет — дописывает ` [v0.0.N]` в конец этой строки, остальные строки не меняет. Пустое сообщение/только комментарии файл не меняет. При amend — `$2=commit` или `GIT_REFLOG_ACTION` содержит `amend` — версия `0.0.<count HEAD>`, иначе `0.0.<HEAD+1>`; ограничение: `git commit --amend -m` на неверсионированном старом коммите даёт `count+1`, обычные новые коммиты версионируются и amend их пропускается. `scripts/git/install-hooks.sh` копирует хук в `.git/hooks/prepare-commit-msg` и делает `chmod +x` (локально установлен; в git-индексе только сами скрипты). Правило: каждый коммит содержит `[v0.0.N]`.
- `scripts/ci/deploy.sh`: после выбора `SRC_DIR` проверяет `HEAD == $SHA` в `GITHUB_WORKSPACE`, иначе `git -C "$REPO_ROOT" worktree add --detach` (trap cleanup: `git -C "$REPO_ROOT" worktree remove --force`; `REPO_ROOT` = `GITHUB_WORKSPACE` в runner-ветке или `git rev-parse --show-toplevel` в локальной); считает `COMMIT_COUNT=$(git -C "$SRC_DIR" rev-list --count "$SHA")`, `VERSION="0.0.$COMMIT_COUNT"`, печатает версию и передаёт во все три `dotnet publish` (Server, Constructors, Genesis) `-p:IzotopeVersion="$VERSION" -p:SourceRevisionId="$SHA"`.
- Тесты: `WorldSettingsTests` (проверка `^0\.0\.\d+$`, `!= "1"`), новый `VersionTests` (4: формат `Number`, `CommitShort` 7 hex/пусто, `Commit` 40 hex/пусто, префикс); `tests/ui/harness.js` — опция `versionInfo` и маршрут `/api/version` (default `0.0.42`/`abcdef1`), `admin.test.js` — `#adminVersion` `0.0.42 · abcdef1`, бейдж `v0.0.42 · abcdef1 · админка`, панель окружений с хэшем. Документы: `docs/admin.md`, `docs/ci_cd.md`, `AGENTS.md`. План: `Documents/plans/2026-12-19_20-13_versioning_auto.md`.
- Live `2f93fd5` (коммит с `[v0.0.224]`): Deploy test OK, все 4 сервиса active; `/api/version` test 7778/5181 — `version 0.0.224`, `commitShort 2f93fd5`, `assemblyVersion 0.0.224.0`; overview test — `0.0.224 · 2f93fd5`, prod не деплоился (`1`, ожидаемо); `/` и `/admin.html` отдают `version.js?v=20261219-version` / `admin.js?v=20261219-version`; следующий коммит (docs) получил `[v0.0.225]` и версия растёт автоматически.

## Добыча `mining.t1/t2/t3` — ближайшее тело, дистанция, прогресс, статус (`[Добавлено 2026-12-19]`, `[Устарело 2026-12-20]`) — заменено разделом «Добыча: выбор вещества и fallback цели» ниже.

- Ключи/7 параметров свойств прежние; дефолты `rate` 10/50/100 квант/ч, `min_radius_days=1`, `max_radius_days` 1/5/10 (Вариант A: T3 100%, T2 50%, T1 10%; 1 день = `units_per_day=1000` ед.). Радиус = `min+(max−min)×PowerSharePermille/1000`; максимум при 1000‰ доли `power_substance` (110/206/321), при 0 — минимальный радиус 1 дн. Шлак 216 не выбирается `PickSubstance` и не разрешён как `power_substance`.
- Цель — только одна ближайшая разрешённая: `MiningMath.IsAllowedTarget` (корабли нельзя; чужие не-небесные постройки нельзя; звёзды/планеты любого контроллера, свои постройки и нейтральные можно; фильтр `target`); SQL `WorldRepository.FindNearestAllowedTargetAsync` через `IMiningTargetLookup`/`WorldView`, иначе `MiningTargetQuery` по `FindNearby`. `[Устарело 2026-12-20]` Дефолт на `IWorldView` снят.
- Дистанция: `DistanceUnits=floor(sqrt(dx²+dy²))`, `DistanceFactorPermille=(R−d)×1000/R` (`d>=R`→0), `EffectiveNumerator=rate×efficiency‰×factor‰` (масштаб 1 000 000), `Accumulate` — новый partial-файл `MiningMath.Measure.cs`. В `state["mining.tN"]`: `lastTickTurn` + строковый `progress` 0..999999 (старое состояние без progress читается). Переносятся целые кванты 1:1; при `planned=0` пишется только `SetStateEffect`; при блокировке прогресс заморожен.
- Назначение: своё `cargo` → свой трюм с лимитом (`CargoCapacity`, свободное место, резерв протия у корабля); без `cargo` → счёт основного корабля владельца (`players.ship_entity_id` через `IWorldView.FindPlayerShipIdAsync`/`WorldRepository.FindPlayerShipIdAsync`) без лимита ёмкости; нет владельца → добычи нет. Пустая цель (все 58 балансов 0) удаляется `DeleteEntityEffect`, только если это звезда/планета или нейтральная сущность без свойств; структуры с `properties` не удаляются.
- Статус API: `GET /api/mechanics/mining/status?entityId=...` (`MiningEndpoints`, Bearer, свой корабль/сущность, 401/400/403/404/503, read-only), DTO в `Features/Mechanics/Mining/`; `MapMiningEndpoints()` в `Program.cs`. Причины: `not_covered/zero_rate/no_target/out_of_range/zero_distance_factor/target_no_substance/cargo_full/no_destination`.
- Проверки: `dotnet build` — 0 ошибок; `dotnet test` — **641/641** (новые `MiningEndpointTests`, расширены `MiningMathTests`/`MiningSettingsTests`/`MiningMechanicTests`/`MiningStatusTests`, архитектурные тесты зелёные); `cd tests/ui && npm test` — **129/129** (UI не менялся).
- План: `Documents/plans/2026-12-19_21-46_mining_implementation_plan.md`. Данные: `Data/*.json` не коммитились; существующие свойства в `/opt/izotope/data` пока со старыми параметрами (60/40/20, 1..3/1..5/1..8) — обновить через конструктор `5181`/MCP (10/50/100, 1..1/1..5/1..10) после согласования (каталог общий с prod).
- Live test `38d9915` (`0.0.226`): Deploy test OK; `/api/version` test `7778`/`5181` — `0.0.226 · 38d9915`; `/api/mechanics` отдаёт `mining.t1/t2/t3` с новыми дефолтами/подписями; `GET /api/mechanics/mining/status` без токена `401`, с ключом `200` `{entityId:"33720", channels:[]}`, `?entityId=abc` → `400`; `/api/world/overview` — `isWorldGenerated: true`, `isBalanced: true`.

## Треугольная иконка построек на карте (`[Добавлено 2026-12-20]`)

- `EntityTemplates.MapKindBuiltObject = 4`: `PlayerShip` (построенные/скрафченные корабли), `Base`, `ShipModule` → kind 4; стартовый/агентский `Ship` остаётся `MapKindPlayerShip = 3`; `FromMapKind(4) => PlayerShip`.
- `ObjectIcon.Shapes["triangle"]` (14×12), `EntityIconRecipe.Render` для kind 4 рисует треугольник цветами `entityId`; `/api/icon/{id}` отдаёт его автоматически.
- `map.js`: `KIND_BUILT = 4`, подпись «Постройка игрока», отрисовка kind 4 иконками с треугольным фолбэком, подписи, счётчик «Построек: N»; `map.html`/`map.css`: легенда `dot-built`, `?v=20261220-built`.
- Тесты: `EntityIconRecipeTests` (+1), `WorldEntityPropertiesTests`, `tests/ui/map-built.test.js` (2); ядро 642/642, UI 131/131. План: `Documents/plans/2026-12-20_11-02_map_built_objects_triangle_icon.md`.

## Автоматизация ИИ (`[Добавлено 2026-12-20]`)

- Гибрид: серверная механика `ai` + визуальный конструктор `/ai.html` + Python/MCP `izotope_ai_*`. Пользовательский код в тике не исполняется; программа — JSON в `world_entities.state["ai"]`.
- `GameProperty.Automatable` (JSON `automatable`) + чекбокс «Доступно для ИИ» в `/property-lab.html`; `PropertyFileStore`/`PropertyCatalogFile`/`PropertyEndpoint` читают/пишут; старые свойства → `false`.
- Core `Izotope.Core/Mechanics/Ai/`: `AiStep`, `AiProgram`, `AiProgramRules` (1..20 шагов; `fly_to` x/y, `mine` property `mining.*`, `wait` 1..720 ч), `AiState`, `AiStateJson`, `SetCourseEffect`.
- `SetCourseEffectHandler` + `EffectContext.Navigation`; `AiMechanic` (ключ `ai`, `Title = "Искусственный интеллект"`, `IStatefulMechanic`+`IAsyncTurnMechanic`, без параметров): guard `lastTickTurn`, `fly_to` (застревание 2 тика → `blocked`), `mine` (требует `Automatable`, полный трюм → `blocked:cargo_full`, иначе `mining`), `wait`; `repeat`/`completed`; статусы `idle/flying/mining/waiting/completed/blocked/paused`.
- API: `GET /api/mechanics/ai/status?entityId`, `PUT /api/mechanics/ai/program` (+Idempotency-Key, `{entityId?,program,enabled?}`), `POST /api/mechanics/ai/control` (`pause|resume|restart`), `DELETE /api/mechanics/ai/program`. Доступ: свой корабль или `ControllerPlayerId == player_id`.
- UI: `/ai.html`/`ai.js`/`ai.css` — статус, автоматизируемые свойства, шаги, кнопки запуска/паузы/возобновления/перезапуска/очистки; ссылки «ИИ» на карте/мостике/конструкторах и в карточке цели карты. Python/MCP: 32 инструмента (+4 `izotope_ai_*`), методы в `mcp/izotope_client.py`; docs `docs/ai_automation.md`, `mcp/README.md`, `mcp/AGENT_PLAYBOOK.md` §7.
- Ограничение MVP: шаг `mine` только для `mining.*`; стройка/крафт в программах пока не поддержаны.
- Правки после ревью: `AiEndpoints.cs` (200 строк) разделён на `AiEndpoints`/`AiEndpointRules`/`AiStatusDescriber`; `EntityCommandGate` в `AiEndpoints` и `MechanicTurnPhase`; `IdempotencyMiddleware` перехватывает `DELETE`; `INavigationRepository` + тесты `SetCourseEffectHandlerTests`; `AiEndpointTests` (16); чекбокс «Включена» в `/ai.html` передаёт `enabled`; MCP проверяет префикс `mining.`.
- Тесты: ядро 685/685, UI 142/142, Python 40/40. План: `Documents/plans/2026-12-20_11-35_ai_automation_hybrid.md`.

## Панель объекта на карте, список объектов ИИ и тумблер добычи (`[Добавлено 2026-12-20]`)

- План: `Documents/plans/2026-12-20_12-51_object_panel_and_ai_objects.md`.
- `GET /api/mechanics/objects` (Bearer) — `Features/Mechanics/Objects/ObjectsEndpoint.cs`, `WorldRepository.GetOwnedEntitiesAsync(playerId, shipId)`; возвращает корабль + сущности с `controller_player_id == player_id`: `id` строкой, `name/displayName/templateName/blueprintId/x/y/isShip/hasAi/hasMining/hasCargo/mechanics[]`.
- `PUT /api/mechanics/mining/settings` (`MiningSettingsEndpoint.cs`, Bearer, `Idempotency-Key`, `{entityId?, enabled}`) — доступ как в статусе (400/401/403/404/503), `EntityCommandGate`, меняет `enabled` у всех `mining.t1/t2/t3` сущности, сохраняя `lastTickTurn/progress`. `[Изменено 2026-12-20]` Принимает также `substance` (`{entityId?, enabled?, substance?}`, хотя бы одно из `enabled`/`substance`); см. «Добыча: выбор вещества и fallback цели» ниже.
- `MiningState.Enabled = true`; `MiningStateJson` понимает `enabled` (false → false, отсутствие → true), сериализует `enabled:false` только при выключении; `MiningMechanicBase` при `enabled=false` возвращает `[]` без списания/прогресса; `MiningChannelStatus.Enabled` в `GET /api/mechanics/mining/status`, при выключении в `blockedReasons` — `disabled`. Состояние всех ключей `mining.tN` пишется одной SQL-операцией `WorldRepository.UpdateMechanicStatesAsync` (COALESCE || patch); gate захватывается после проверки доступа.
- `GET /api/ship/cargo?entityId=` и `GET /api/ship/fuel?entityId=` — `CargoEndpoint`/`FuelEndpoint` проверяют владельца (400/403/404), без параметра работают для корабля игрока.
- UI `/ai.html`: секция «Мои объекты с ИИ» (`#aiObjects`), фильтр `hasAi === true`, выбор объекта грузит статус; `?embed=1` скрывает шапку (`body.ai-embed`).
- UI `/map.html`: HUD `#myObjectsSelect` «Мои объекты», кнопка `#objectPanelBtn` (свой — «Настройки объекта», чужой — «Обзор объекта»), панель `#objectPanel` (`object-panel.js|css`) с вкладками Обзор / ИИ (iframe `?embed=1`) / Добыча (статус + тумблер) / Трюм-Топливо; `idempotency.js` подключён на карте; статика `?v=20261220-objects`. `state.ownedLoaded` + fallback `objectPanelIsOwned` (если список не загрузился, вкладки не блокируются — сервер проверит 403).
- Тесты: ядро **720/720** (`MiningMechanicTests`, `MiningStatusTests`, `MiningSettingsEndpointTests`, `ObjectsEndpointTests`, `CargoEndpointTests`, `FuelEndpointTests`), UI **148/148** (`ai-objects.test.js`, `map-object-panel.test.js`, harness). `docs/ai_automation.md` §Интерфейс обновлён.

## Версия — часть страницы (`[Изменено 2026-12-20]`)

- `wwwroot/version.js`: вместо фиксированной ссылки `a.app-version` добавлен `div#appVersionBadge.app-version` в конце `document.body` (в потоке страницы, `margin-top:auto; text-align:right; pointer-events:none`, без `position:fixed`/`z-index`/фона/рамки). Текст `v0.0.N · <commitShort>` (без «· админка»), `data-version`/`data-commit` и `#adminVersion` сохранены. Все 13 HTML: `version.js?v=20261220-version`. `admin.test.js` обновлён; `docs/admin.md` обновлён.

## Координаты только глифами (`[Добавлено 2026-12-20]`)

- План: `Documents/plans/2026-12-20_15-43_glyph_only_coordinates.md`.
- Правило: сырые `(x, y)` не отдаются в не-админских API/UI; везде `GlyphCodec.EncodeStable`/`TryDecode`. Исключение — админ-логи и админ-инструмент `/map.html` + `/api/world/map*`.
- Контракты: `/api/world/entity/{id}` → `glyph`; `/api/world/overview` → `substanceLocations[].glyph`, `playerShip.glyph`; `/api/scan/waves` → `originGlyph` (+ `originX/Y` только с `X-Admin-Key`); `/api/navigation/status` → `currentGlyph`/`targetGlyph` (+ nullable сырые поля только с `X-Admin-Key`); `POST /api/navigation/course` + `CourseRequest.cs` удалены; `/api/mechanics/objects` → `objects[].glyph`; `/api/mechanics/mining/status` → `channels[].target.glyph`; AI `fly_to` → `{type:"fly_to", glyph}` (`AiStep.Glyph`, `AiProgramRules`, `AiEndpointRules.ValidateFlyToSteps`, `AiMechanic` с `GlyphCodec`, `AiState.LastPositionGlyph`, `Полёт к {glyph}`).
- `AdminKeyGuard` (`Server/Services`, constant-time) — общая проверка админ-ключа (503/401); `/api/world/map` (точка `[id, kind, name, x, y, blueprintId, glyph]`) и `/api/world/map/density` требуют админ-доступ (`WorldMapAuthTests`); `map.js` берёт ключ из `/api/admin/auto-key`, шлёт `X-Admin-Key`; курс по выбранной точке — `/api/glyphs/course` с `Idempotency-Key` (без `uiIdempotencyKey` — ошибка в HUD). `GlyphCodecRegistration`/`AddGlyphCodec` в `Server/Services` — `GlyphCodec` зарегистрирован и в Server, и в Constructors (иначе `AiMechanic` не резолвится).
- UI: `overview.js` — «Сектор» (глиф), `object-panel.js` — «Сектор: <глиф>», `ai.js` — глиф в объектах и поле «Глиф» в `fly_to`. MCP `izotope_ai_*` — `glyph`, `izotope_entity` — глиф; `mcp/AGENT_PLAYBOOK.md` §7, `mcp/README.md`, `docs/ui_contract.md`, `docs/ai_automation.md` (старые `fly_to x/y` — пересохранить), `docs/notifications.md`.
- Проверки: `dotnet build` — 0 ошибок; `dotnet test` — **732/732**; `cd tests/ui && npm test` — **151/151**; Python — **40/40**. Живой запуск конструктора: `GET /api/dev/mechanics` → 200.
- Задачи по доработке механики добычи и управлению построенными кораблями заведены в GitHub Issues https://github.com/sde-search/IZOTOPE/issues: #1 выбор вещества/1 майнер = 1 вещество (закрыт), #2 fallback выбора цели (закрыт), #3 управление построенными кораблями (`ai`/`speed`, открыт), #4–#7 баги и техдолг добычи (закрыты), #8 остатки по координатам-глифам (открыт). Прежние дубли в Gitea enot/IZOTOPE закрыты со ссылкой на GitHub.

## Добыча: выбор вещества и fallback цели (`[Добавлено 2026-12-20]`)

- GitHub Issues (https://github.com/sde-search/IZOTOPE/issues): #1 (выбор вещества, закрыт), #2 (fallback, закрыт), #4 (`CanDeleteTarget`, закрыт), #5 (`InReach`/радиус, закрыт), #6 (краевые случаи/статус, закрыт), #7 (тесты/рефакторинг, закрыт); открыты #3 (управление кораблями) и #8 (остатки глифов). Завершённые #1/#2/#4–#7 закрыты с комментарием о коммите `aeb4538` (`[v0.0.233]`), Deploy test #315.
- 1 майнер = 1 вещество своего тира: `state["mining.tN"].selectedSubstance` (старые состояния → `no_substance`), `PUT /api/mechanics/mining/settings {entityId?, enabled?, substance?}` (t1 101..112, t2 201..215 без 216, t3 301..322; 216/чужой/неизвестный → 400), ответ `{entityId, enabled, keys, substances}`; `GET /api/mechanics/mining/status` → `selectedSubstance`, `selectedSubstanceName`, `allowedSubstances[{ledgerId,name}]`, `effectiveRateMilliPerHour` (0 при простое), причина `no_substance`; `substance_pick` устарел, `MiningMath.PickSubstance` удалён.
- Fallback: `IWorldView.FindNearestAllowedTargetAsync(..., LedgerId? substance)` + SQL по `ledger_accounts` (`credits > debits`), сортировка `d²,id`; нет подходящей — `<nearby> target_no_substance`; пустая ближайшая цель удаляется, тик идёт к следующей.
- Удаление цели: `Properties.Count == 0` для всех шаблонов + нет детей (`IWorldView.HasChildrenAsync`/`parent_entity_id`).
- `MiningMath.InReach` удалён (радиус действует на все цели); `MiningSettings.Validate` требует радиус ≥ 1 дня, `From` откатывается к дефолтам; `SubstanceComposition.FeedSharePermille(cell, 216) == 0`; потеря `planned − amount` — намеренная с комментарием/тестом.
- `MiningSettings` → `MiningSettings.cs`/`.Schema.cs`/`.Validation.cs`, `MiningSubstances`; `MiningSettingsEndpoint` (+`.Rules`), `MiningMechanicBase` (+`MiningTargetCleanup`), `MiningChannelAnalyzer`, `MiningSubstanceOption`; UI `object-panel.js` — select вещества + PUT; `docs/ai_automation.md`, `docs/substances.md`.
- Проверки: ядро **747/747** (`MiningSubstancesTests`, `MiningTargetSqlTests` на PostgreSQL), UI **151/151**, Python **40/40**; живой `/opt/izotope/data` и `Data/*.json` не менялись — старые объекты покажут `no_substance` до выбора вещества в панели/API.

## Переход на реальное время — исследование (`[Добавлено 2026-12-20]`)

- Документ: `docs/realtime_migration.md` (код не менялся). Разделы: факты тика/леджера, оценки 1 ч/мин/с × 10/100/1000, звёзды/планеты, рост леджера, семантика, целевая архитектура, лёгкий движок (свой .NET-loop/Orleans; Canvas/PixiJS/Godot), real-time UI и события (дельты vs значимые события vs история, WebSocket, бюджет событий, текущие поллинги/таймеры/«Ход #N»), расширяемость, токены.
- Оценки: 1 мин — 10–100 игроков реально, 1000 тяжело; 1 с — 10 игроков уже заметно, 100/1000 невозможно на текущем сервере. Полная миграция ~8–18 млн токенов, MVP 1–2 млн. Главное: модель времени/dt, планировщик активных сущностей, горячий батч-леджер, WebSocket-дельты; C#/Core/механики/данные сохраняются.

## Проверки

```
dotnet build
dotnet test                 # 333 на момент записи; на ветке postgres-ledger — 356 (включая PostgresLedgerServiceTests)
cd tests/ui && npm test     # 101 на момент записи
# 2026-12-18: dotnet test — 468 (после механики mining); UI не менялся
# 2026-12-18: dotnet test — 506 (после полного закона mining.t1/t2/t3); UI не менялся
# 2026-12-19: dotnet test — 641 (добыча: ближайшее тело/дистанция/прогресс/статус); UI 129
# 2026-12-20: dotnet test — 720 (панель объекта/объекты ИИ/тумблер добычи); UI 148
# 2026-12-20: dotnet test — 730 (координаты только глифами); UI 151; Python 40
# 2026-12-20: dotnet test — 732 (после GlyphCodec в конструкторе и WorldMapAuthTests); UI 151; Python 40
# 2026-12-20: dotnet test — 746 (добыча: выбор вещества, fallback, безопасное удаление); UI 151; Python 40
# 2026-12-20: dotnet test — 747 (поправки ревью: TryTierOf, From, IsEmpty); UI 151; Python 40
```

Индекс символов: `grep -P '^Имя\t' .tags`; пересборка:
`ctags -R --fields=+n --languages=C#,JavaScript --exclude=.git --exclude=node_modules --exclude=bin --exclude=obj -f .tags .`

Конструкторы: `http://localhost:5180` (`DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false ASPNETCORE_URLS=http://localhost:5180 dotnet run --project src/Izotope.Constructors --no-launch-profile`).

## Ближайшие шаги

`[Устарело 2026-12-17]` MCP конструктора сделан (`izotope_lab_*`, см. раздел выше); очередь ниже остаётся. `[Добавлено 2026-12-17]` Следующую задачу берёт оператор. Кандидат на будущее: ежечасные карты с выбором + Android-клиент — план `Documents/plans/2026-12-17_22-47_hourly_cards_and_android_client.md` (код не написан). Кандидат: капсула клонирования и 24 ключа (1..24 ч, максимум уменьшается на 1 за ключ, после 24 нельзя) — план `Documents/plans/2026-12-17_23-07_cloning_capsule_and_invite_keys.md` (код не написан). Родовая связь клонов (радарный IFF в радиусе, родословная + герб, обмен ресурсами из трюма в зоне радара, семейный склад позже) — план `Documents/plans/2026-12-17_23-23_clone_lineage_radar_genealogy_and_transfer.md` (код не написан).

`[Устарело 2026-12-14]` Пункты про бак, трюм, топливо и рождение мира из чертежей сделаны. Очередь теперь такая:

1. `POST /api/blueprints/install` по-прежнему `applied: false`. Раскладка ячеек уже общая (`EntityCellPlacement`); установка на живой корабль этим методом ещё не переводит кванты.
2. Либо написать `IMechanic` для `scanner`, либо убрать пример, чтобы ключ без закона не выглядел готовым.
3. Не подключать новые законы к пустому `ITurnPhase`. Дверь — `ITurnMechanic`.
4. Кэш долей 58×58, если расчёт содержания станет узким местом.
