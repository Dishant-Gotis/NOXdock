# NOXdock Changelog & Development Log

> Canonical versioned engineering log for **NOXdock**.
> Update this file on **every completed milestone or meaningful change**: record the version tag (`vX.Y.Z`), date, summary, modified modules/files, exact build/test verification executed, and known limitations or open items.

## Format Convention

- Versions follow semantic pre-1.0 milestones (`v0.0.x` = bootstrap & spikes, `v0.1.x` = resident shell & settings, `v0.2.0`–`v0.7.0` = MVP modules & v0.7 Alpha/MVP release, `v0.8.0`–`v0.11.0` = P1/P2 utilities & two-way AI bridge, `v1.0.0` = public release).
- Never record unrun checks or fabricated test results; write exact commands and observed counts/outcomes.

---

## [Unreleased] — Next: `v0.1.0` (Resident Shell, Settings Window & System Tray Spike)

### Planned next
- Implement Windows system tray icon, background resident process lifecycle, global hotkey listener (`RegisterHotKey`), and dedicated Settings window (`v0.1.0`).

---

## [v0.0.3] — 2026-11-28 — Authentic Top-Screen Dynamic Island (Notch & Hover Expansion)

### Summary
Replaced the temporary standard bordered window with the authentic top-screen Windows **Dynamic Island** matching the UI baseline from `refrence/` (Screenshots 145433, 145447) and the user's reference images:
- **Collapsed Notch (Image 3):** 220×36 DIP pitch black (`#000000`) pill pinned flush against the top-center edge of the primary monitor with rounded bottom corners (`CornerRadius="0 0 16 16"`) and centered twin glowing white status dots ("eyes").
- **Hover Expansion & Debounced Collapse:** Seamless transition on `PointerEntered` to the 620×200 DIP expanded island with a 350ms debounce on `PointerExited` and window deactivation handling to eliminate edge-flicker.
- **Expanded Dynamic Island (Images 2 & 4):** Pitch black with bottom ambient gradient (`#000000` → `#0C0305` → `#280A10`), top status row (WiFi icon, uppercase date `SAT 28 NOV`, twin dots with pin toggle, `-10% · 23:58:58` status pill, digital time `2:54 PM`, overflow `•••`), giant Segoe UI/Inter clock (`2:54`), 3 quick summary cards (Connectivity `Connect in Settings`, Media `Nothing playing` with crimson icon, Focus countdown `25:00 Focus, ready` with play button), and bottom module rail (`+`, active `[⌂ HOME]` pill, module icons, audio volume).
- **Frameless Non-Focus-Stealing Window:** Frameless transparent topmost window with `WindowDecorations="None"`, `ExtendClientAreaToDecorationsHint="True"`, `ExtendClientAreaTitleBarHeightHint="0"`, `TransparencyLevelHint="Transparent"`, `Topmost="True"`, `ShowInTaskbar="False"`, and `ShowActivated="False"`.

### Changes
- **Dynamic Island Views & Styles ([src/NOXdock.App/Views/MainWindow.axaml](src/NOXdock.App/Views/MainWindow.axaml)):**
  - Configured frameless, topmost, transparent top-screen Avalonia 12 window markup with explicit collapsed notch and expanded island views.
  - Added vector SVG paths for WiFi, Music, Focus Play, Home, and Audio icons.
- **Top-Center Window Coordinator ([src/NOXdock.App/Views/MainWindow.axaml.cs](src/NOXdock.App/Views/MainWindow.axaml.cs)):**
  - Implemented DPI-aware top-center monitor screen alignment (`CenterAtScreenTop`) using `Screens.ScreenFromWindow(this) ?? Screens.Primary`.
  - Added `PointerEntered` hover expand, `PointerExited` with 350ms `DispatcherTimer` debounce collapse, and `Deactivated` loss-of-focus collapse.
  - Added click-to-expand on the collapsed notch (`OnNotchPointerPressed`).
- **Island Shell ViewModel ([src/NOXdock.App/ViewModels/MainWindowViewModel.cs](src/NOXdock.App/ViewModels/MainWindowViewModel.cs)):**
  - Added `IsExpanded`, `IsPinned`, `ActiveModuleId`, `FormattedTime`, `FormattedAmPm`, `FormattedDate`, and `BatterySummary` properties.
  - Added real-time 1-second clock updates using `DispatcherTimer` and `TimeProvider`.
  - Added commands: `ExpandCommand`, `CollapseCommand`, `ToggleExpandedCommand`, `TogglePinCommand`, and `SelectModuleCommand`.
- **Headless Unit Tests ([tests/NOXdock.App.Tests/MainWindowHeadlessTests.cs](tests/NOXdock.App.Tests/MainWindowHeadlessTests.cs)):**
  - Updated headless test suite to verify initial collapsed notch dimensions (`220×36`), expansion to Dynamic Island dimensions (`620×200`), collapse back to notch, clock formatting, and module selection.

### Verification Log
- `dotnet format --verify-no-changes`: Passed cleanly across all 8 projects (`0 Warning(s), 0 Error(s)`).
- `dotnet build -c Release`: Built `NOXdock.slnx` cleanly (`0 Warning(s), 0 Error(s)`).
- `dotnet test --solution NOXdock.slnx -c Release`: All 7 tests passed across all 4 test projects (`NOXdock.Infrastructure.Tests`, `NOXdock.Platform.Windows.Tests`, `NOXdock.Core.Tests`, `NOXdock.App.Tests` in `1s 991ms`).
- Binary output: Verified executable at `artifacts/bin/NOXdock.App/release/NOXdock.App.exe`.

---

## [v0.0.2] — 2026-11-28 — Solution Skeleton, Locked CPM Packages, Tests & Hardened CI

### Summary
Scaffolded NOXdock's `.NET 10` + `Avalonia 12.2.0` modular monolith solution, centralized & locked package dependencies, established strict analyzer/formatting rules, added 4 initial xUnit v3 / Avalonia Headless test suites, configured hardened Windows GitHub Actions CI, and excluded local `/NOXdock-project/` and `/refrence/` folders in `.gitignore`.

### Changes
- **Git Hygiene:**
  - Updated [.gitignore](.gitignore) to exclude `/NOXdock-project/` and `/refrence/` locally while keeping root code, CI, `.agents/`, and [CHANGELOG.md](CHANGELOG.md) tracked.
  - Added [.gitattributes](.gitattributes) for consistent LF/CRLF and binary PNG/ICO handling.
- **MSBuild Policy, CPM & Pinning (Resolves `O-003`):**
  - Added [global.json](global.json) (`10.0.403` SDK + `Microsoft.Testing.Platform` test runner), [Directory.Build.props](Directory.Build.props) (`LangVersion=14`, `Nullable=enable`, `TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, `AnalysisLevel=latest-recommended`, `GenerateDocumentationFile=true`, `Deterministic=true`, `RestorePackagesWithLockFile=true`, `UseArtifactsOutput=true`), [src/Directory.Build.props](src/Directory.Build.props), [tests/Directory.Build.props](tests/Directory.Build.props), and [.editorconfig](.editorconfig).
  - Added [Directory.Packages.props](Directory.Packages.props) with Central Package Management and `packages.lock.json` files: `Avalonia* 12.2.0`, `AvaloniaUI.DiagnosticsSupport 2.2.3` (Debug only), `CommunityToolkit.Mvvm 8.4.2`, `Microsoft.Extensions.* 10.0.15`, `Microsoft.Extensions.TimeProvider.Testing 10.11.1`, `Microsoft.Windows.CsWin32 0.3.371`, and `xunit.v3 3.2.2` *(explicitly matched to `Avalonia.Headless.XUnit 12.2.0` after observing a `MissingMethodException` discovery ABI break on `xunit.v3 4.0.3`)*.
- **Solution & Modular Monolith Projects ([NOXdock.slnx](NOXdock.slnx)):**
  - `src/NOXdock.Core`: `IslandShellState` enum, `ModuleDescriptor` record, and `IPlatformEnvironment` abstraction (`net10.0`, zero UI/Windows dependencies).
  - `src/NOXdock.Infrastructure`: `AddNOXdockInfrastructure()` DI registration (`TimeProvider.System`).
  - `src/NOXdock.Platform.Windows`: `WindowsEnvironmentProbe` implementing `IPlatformEnvironment` + `AddNOXdockWindowsPlatform()`.
  - `src/NOXdock.App`: Avalonia `12.2.0` desktop entrypoint (`Program.cs`), Generic Host DI composition root (`App.axaml.cs`), compiled bindings (`MainWindow.axaml`), and CommunityToolkit.Mvvm `8.4.2` partial-property `MainWindowViewModel`.
- **Automated Test Suites & CI:**
  - Added [NOXdock.Core.Tests](tests/NOXdock.Core.Tests/), [NOXdock.Infrastructure.Tests](tests/NOXdock.Infrastructure.Tests/), [NOXdock.Platform.Windows.Tests](tests/NOXdock.Platform.Windows.Tests/), and [NOXdock.App.Tests](tests/NOXdock.App.Tests/) (`[AvaloniaFact]` headless UI + compiled command + Core dependency isolation checks).
  - Added SHA-pinned, least-privilege [.github/workflows/ci.yml](.github/workflows/ci.yml) (`permissions: {}` root / `contents: read` job, `persist-credentials: false`, `--locked-mode` restore, `dotnet format --verify-no-changes`, Debug+Release builds, `dotnet test --solution NOXdock.slnx`) and [.github/dependabot.yml](.github/dependabot.yml).

### Verification Log
- `dotnet restore NOXdock.slnx --locked-mode`: Restored all 8 projects cleanly using `packages.lock.json`.
- `dotnet format NOXdock.slnx --no-restore --verify-no-changes --verbosity minimal`: Exited `0` (clean).
- `dotnet build NOXdock.slnx -c Debug --no-restore`: `0 Warning(s), 0 Error(s)`.
- `dotnet build NOXdock.slnx -c Release --no-restore`: `0 Warning(s), 0 Error(s)`.
- `dotnet test --solution NOXdock.slnx -c Release --no-build --output Normal`: `total: 6, succeeded: 6, failed: 0, skipped: 0` (`NOXdock.Core.Tests`, `NOXdock.Infrastructure.Tests`, `NOXdock.Platform.Windows.Tests`, `NOXdock.App.Tests` in `6s 652ms`).

---

## [v0.0.1] — 2026-11-28 — Workspace, Specs, Design Baseline & Engineering Guardrails

### Summary
Established NOXdock's complete pre-implementation baseline: curated workspace skills/rules, `.gitignore`, visual reference intake from [`refrence/`](refrence/), long-term versioned development plan, and updated two-way AI agent bridge specifications.

### Changes
- **Workspace & Agent Tooling Setup:**
  - Created [.agents/skills/](.agents/skills/) with 38 audited, stack-aligned skills (`avalonia`, `desktop-mvvm`, `mvvm-toolkit*`, `modern-csharp`, `csharp`, `csharp-async`, `csharp-refactoring`, `microsoft-extensions`, `dotnet-pinvoke`, `winmd-api-search`, `dotnet-timezone`, `directory-build-organization`, `convert-to-cpm`, `analyzer-config`, `format`, `build-fix`, `analyzing-dotnet-performance`, `xunit`, `test-anti-patterns`, `assertion-quality`, `test-driven-development`, `systematic-debugging`, `verification-before-completion`, `ui-visual-validator`, `clean-code-guard`, `codebase-design`, `what-could-break`, `sharp-edges`, `threat-modeling`, `architecture-decision-records`, `github-actions-hardening`, `git-commit-message`, `writing-plans`, `agents-md`, `powershell-windows`, `windows-shell-reliability`) and preserved MIT licenses in [.agents/licenses/](.agents/licenses/).
  - Added [.agents/rules/noxdock-workspace.md](.agents/rules/noxdock-workspace.md), [.agents/README.md](.agents/README.md), and root [AGENTS.md](AGENTS.md).
- **Specification Alignment (Two-Way Developer Activity Bridge):**
  - Updated [NOXdock-project/idea.md](NOXdock-project/idea.md) (§ 5.12 & § 12 item 6), [NOXdock-project/docs/PRODUCT_SPEC.md](NOXdock-project/docs/PRODUCT_SPEC.md) (§ 14), [NOXdock-project/docs/WINDOWS_INTEGRATION.md](NOXdock-project/docs/WINDOWS_INTEGRATION.md) (§ 11), [NOXdock-project/docs/SECURITY_PRIVACY.md](NOXdock-project/docs/SECURITY_PRIVACY.md) (§ 4 Local IPC), and [NOXdock-project/docs/DECISIONS.md](NOXdock-project/docs/DECISIONS.md) (`ADR-009` & `O-007`) to cover live multi-session monitoring (Antigravity, Claude Code, Codex CLI, MCP), inline **Approve / Deny / Reply**, `--hook` / `--mcp` bridge modes over current-user Named Pipe, `"ask"` fail-safe fallbacks, and closed-app notification/focus fallback.
- **Visual Baseline & Development Governance:**
  - Reviewed all 21 UI reference screenshots in [refrence/](refrence/) covering attached/floating island notch states, ambient module bottom glows, bottom rail (`+`, active pill, mute, `...` popover, All Apps launcher), Home, Music, Focus tick ruler & Modes, Tray, Clipboard rows, Note split scratchpad, Agenda horizontal timeline, Mail counter, Claude/Developer card, and dedicated dark Settings window.
  - Added root [.gitignore](.gitignore) for `.NET 10`, Avalonia, IDE artifacts, local logs/secrets, and generated WinMD caches.
  - Created long-term versioned plan [NOXdock-project/docs/DEVELOPMENT_PLAN.md](NOXdock-project/docs/DEVELOPMENT_PLAN.md) (`v0.0.1` through `v1.0.0`) and this log ([CHANGELOG.md](CHANGELOG.md)).

### Verification Log
- `dotnet --list-sdks`: Verified `.NET 10.0.403` SDK available locally.
- Skills audit: Validated all 38 `SKILL.md` frontmatter names/descriptions, relative links, PowerShell AST syntax (`Invoke-WinMdQuery.ps1`, `Update-WinMdCache.ps1`), and `CacheGenerator.csproj` restore/build against `net10.0` (`0 Warning(s), 0 Error(s)`).
- Visual audit: Inspected all 21 `.png` screenshots in [refrence/](refrence/).
- Application code status: Documentation & workspace setup only; no C# solution/projects generated yet (`v0.0.2` next).
