# Авто-версия от коммита, хэш рядом с версией и версия в сообщении коммита

Дата: 2026-12-19 20:13. Ветка `feature/cursor-postgres-ledger`.

## Проблема
- На всех страницах бейдж показывает статическую `v1` (`Directory.Build.props`: `Version=1`,
  `InformationalVersion=1`, `AppVersion.Number`), версия не меняется при коммитах.
- В `version.js`/`admin.html` fallback `'1'`, `/api/version` не отдаёт хэш коммита.
- В сообщениях коммитов версия не указывается; локальный `post-commit` только пушит.

## Решение
1. **Версия из git автоматически:** `0.0.N`, где `N = git rev-list --count HEAD`.
   - Новый `Directory.Build.targets`: до `GetAssemblyVersion`/`GetAssemblyAttributes`/
     `AddSourceRevisionToInformationalVersion` таргет `SetIzotopeVersionFromGit`
     (один раз): `-p:IzotopeVersion` — `^[0-9]+$` → `0.0.<N>`,
     `^[0-9]+\.[0-9]+\.[0-9]+$` → как есть, пусто/невалидно → `0.0.0`; без параметра
     выполняет `git rev-list --count HEAD` (не цифры → `0.0.0`) и ставит
     `Version`/`InformationalVersion = 0.0.N`; SDK сам добавит `+<полный sha>` в
     `InformationalVersion`.
   - `Directory.Build.props`: убрать жёсткие `Version=1`/`AssemblyVersion=1.0.0.0`/`FileVersion`/
     `InformationalVersion=1`, оставить только `IncludeSourceRevisionInInformationalVersion=true`
     (fallback в таргете — `0.0.0`).
   - `AppVersion`: `Number` (0.0.N), `Commit` (полный sha из `+sha`), `CommitShort` (7 символов).
2. **API и UI:**
   - `GET /api/version` → `{ name, version, commit, commitShort, assemblyVersion }`.
   - `AdminControlService`: корень overview — `version`, `commit`, `commitShort`; в окружениях
     `server`/`constructors` — `version`, `commitShort` из `/api/version`.
   - `version.js`: бейдж `v0.0.N · abc1234 · админка`, `data-version`, `data-commit`;
     fallback `0.0.0`; обновляет `#adminVersion` на странице админки.
   - `admin.html`/`admin.js`: заголовок «Версия 0.0.N · abc1234»; версии сервера/конструктора
     в панели окружений с коротким хэшем.
   - Во всех 13 HTML `version.js?v=20261219-version`; в `admin.html` — `admin.js?v=20261219-version`.
3. **Сообщения коммитов:**
   - `scripts/git/hooks/prepare-commit-msg`: проверяет `[vX.Y.Z]` только в первой
     непустой/некомментарной строке; если версии нет — дописывает к ней ` [v0.0.N]`,
     остальные строки не меняет. Если значащей строки нет (пустое сообщение/только
     комментарии) — файл не меняется. Обычный коммит: `N = count HEAD + 1`; amend
     (`$2=commit` или `GIT_REFLOG_ACTION` содержит `amend`): `N = count HEAD`.
     Ограничение: `git commit --amend -m` на неверсионированном старом коммите
     передаёт `$2=message` и даёт `count+1`; обычные новые коммиты версионируются
     и amend их пропускается.
   - `scripts/git/install-hooks.sh` устанавливает хук в `.git/hooks/prepare-commit-msg`.
   - Правило в `AGENTS.md`: каждый коммит содержит версию `[v0.0.N]`; хук ставится после клона.
4. **CI/деплой (`scripts/ci/deploy.sh`):**
   - Для выбранного `SHA` считать `COMMIT_COUNT` и передавать во все три `dotnet publish`
     `-p:IzotopeVersion=0.0.$COMMIT_COUNT -p:SourceRevisionId=$SHA`.
   - В runner-ветке, если `HEAD != SHA`, собрать `git -C "$REPO_ROOT" worktree add --detach`
     на нужном `SHA`; `REPO_ROOT` — `GITHUB_WORKSPACE` или `git rev-parse --show-toplevel`;
     cleanup на EXIT — `git -C "$REPO_ROOT" worktree remove --force`.
5. **Тесты и документация:**
   - `WorldSettingsTests`/новый `VersionTests`: формат `0.0.N`, `Commit`/`CommitShort`.
   - `tests/ui/harness.js`: мок `/api/version` (`versionInfo`), обновить `admin.test.js`.
   - `docs/admin.md`, `docs/ci_cd.md`, `AGENTS.md`, `Documents/AGENT_MEMORY.md`.

## Проверка
- `dotnet build` (проверить `AssemblyInformationalVersion = 0.0.223+<sha>` до коммита),
  `dotnet test`, `cd tests/ui && npm test`.
- Установить хук, закоммитить (сообщение получит `[v0.0.N]`), Deploy test.
- Live `/api/version` на 7778/7777? test: `version=0.0.224`, `commitShort` совпадает с `deployed.sha`;
  бейдж на `/` и `/admin.html` показывает `v0.0.224 · <sha7>`; overview окружений — версии с хэшем.
- `Data/*.json` не коммитить; prod отдельно не деплоить.

## Live-проверка (`2026-12-19`, коммит `2f93fd5`)
- Первый коммит с хуком получил версию в сообщении: `2f93fd5 feat(version): ... [v0.0.224]`.
- Deploy test прошёл (`deployed.sha = 2f93fd56b71a5d3b78a599eefc923c5649bb830b`), все 4 сервиса active.
- `GET /api/version` на test 7778 и constructors 5181: `{"version":"0.0.224","commit":"2f93fd56b71a5d3b78a599eefc923c5649bb830b","commitShort":"2f93fd5","assemblyVersion":"0.0.224.0"}`.
- `GET /api/admin/overview` (X-Admin-Key): корень `0.0.224 / 2f93fd5`, тестовые игра и конструктор `0.0.224 / 2f93fd5`; prod-окружение не деплоилось — `1 / None` (ожидаемо).
- Статика 7778: `/` подключает `version.js?v=20261219-version`; `/version.js` содержит fallback `0.0.0`, `data-commit`, `commitShort`; `admin.html` — `admin.js?v=20261219-version`, `version.js?v=20261219-version`.
- Следующий docs-коммит получит `[v0.0.225]`, и Deploy test покажет `0.0.225` — версия растёт автоматически.
