Canary UTF-8: » ← %DB

# POST-FEAT-006b — PlcLadderView Mobile Polish & Inline Delay Hint

- **Spec Version:** `v1.2`
- **Status:** `IMPLEMENTED` *(G5 passed 2026-12-25; commit chain `b87b4a8 -> 2ea4628 (P1) -> 997bc78 (P2) -> e36a427 (P3)`, `173/173` Passed, `0` Core / `0` JSON / `0` Android / `0` WPF edits; `INFO-L3b-3` & `INFO-L3b-2` closed)*
- **Priority:** `P1`
- **Platform Scope:** `WiringSim.Avalonia` + `WiringSim.Tests` *(**`0` `WiringSim.Core` files**, **`0` `WiringSim.Android` files**, **`0` `WiringSim` (WPF) files**; note explicitly that `TextSanitizer.cs` lives in `WiringSim.Avalonia/Services/TextSanitizer.cs`, **NOT** `WiringSim.Core`)*
- **Mandatory Reference:** [00_PROJECT_INVARIANTS.md](./00_PROJECT_INVARIANTS.md) (`v1.11`, baseline ratcheted `168 -> 173/173` Unit Tests Passed)
- **Prior Carve-Out Reference:** [POST-FEAT-006-Layout-UX.md](./POST-FEAT-006-Layout-UX.md) (`v1.3 IMPLEMENTED`, §10.4–§10.5 `INFO-L3b-3` & `INFO-L3b-2`)
- **Template Followed:** [TEMPLATE_FEATURE_SPEC.md](./TEMPLATE_FEATURE_SPEC.md) (`v1.1`, 10-section structure)
- **Created / Updated:** `2026-12-25` (`v1.2`)

---

## 1. Objective & Scope

Resolve all four mobile/Android UI polish defects carved out of `POST-FEAT-006` (`INFO-L3b-3`) in `PlcLadderView.*`, plus the optional inline validation hint (`INFO-L3b-2`) in `AvaloniaPropertySheetBuilder.AddInlineDelayEditor`, across **three sequential batches (`P1 -> P2 -> P3`)** while keeping `0` changes to `WiringSim.Core`, `WiringSim.Android`, and `WiringSim` (WPF), preserving Default Light theme and Warm Drafting Light / Warm Dark token parity (`S69`/`S72`), and ratcheting the test baseline monotonically from **`168/168` -> `170` (`P1`) -> `172` (`P2`) -> `173/173` (`P3`)**:

- **`REQ-01` (`INFO-L3b-3a` — Batch `P1`: Glyph Hygiene, Centralized `TextSanitizer`, & `TextBox` Font):**
  - Eliminate all five NO-GLYPH tofu boxes verified against the bundled TTF `cmap` tables (`Inter-Regular/SemiBold/Bold.ttf` and `JetBrainsMono-Regular/Bold.ttf`):
    1. Network collapse button `btnCollapse` (`PlcLadderView.axaml.cs:1154`: `"▸"` `U+25B8` / `"▾"` `U+25BE`).
    2. Network title arrow in `tbTitle` (`PlcLadderView.axaml.cs:1196-1198`, displaying `→` `U+2192` from `PresetCircuitFactory.cs:659,431,502`) caused by missing `TextBox` `Inter` font style in `App.axaml`.
    3. Floating contact/inline edit chip `editChip` (`PlcLadderView.axaml.cs:2256`: `"▾ Sửa"` `U+25BE` / `"✎ Sửa"` `U+270E`).
    4. Bottom toolbar `"Open Br"` button (`PlcLadderView.axaml:225`, `PlcLadderView.axaml.cs:3350`, `Str.Plc.AvOpenBranch`: `"⑂ Open Br"` / `"⑂ Mở nhánh"` `U+2442`).
    5. Bonus discovered during Step 0: Network duplicate button `btnDup` (`PlcLadderView.axaml.cs:1234`: `"⧉"` `U+29C9`).
  - Centralize display-label sanitization in `WiringSim.Avalonia/Services/TextSanitizer.cs` via `CleanDisplayLabel(string? text)` without breaking existing `Clean(string? text)` callers on 2D canvases (`CONSTRAINT C1`).
- **`REQ-02` (`INFO-L3b-3b` — Batch `P1`: Zero Hardcoded Vietnamese Literals / `DEV-09` Hygiene):**
  - Eliminate all four bare Vietnamese string literals in `PlcLadderView.axaml.cs` (`L2256`, `L1198`, `L1388`, `L2893-2895`) under locked **`[VERIFY-44] = (A)` Option A-strict** (`0` JSON edits, `0` new `DEV`, reusing verified `Str.Plc.ToggleInstructions`, `Str.Plc.CtxRenameNet`, and `Str.Plc.CtxInlineEdit`).
- **`REQ-03` (`INFO-L3b-3c` — Batch `P2`: Responsive Top & Bottom Toolbars):**
  - Add `SizeChanged` -> `ApplyResponsiveLayout(double width, double height)` to `PlcLadderView.axaml.cs`. Reflow `PlcHeaderBorder` cleanly at `< 1150 dp` (including `~851 dp` landscape and `< 640 dp` portrait) into a compact 2-row Grid so `BtnDownload` never clips to `"Dow"` and the top toolbar has zero horizontal scrollbar. Normalize `BottomToolbarBorder` button heights to `36 dp` and hide horizontal scrollbar chrome (`HorizontalScrollBarVisibility="Hidden"`) while keeping smooth touch swipe.
- **`REQ-04` (`INFO-L3b-3d` — Batch `P2`: `NodeEditorOverlay` Ligature-Free Glyphs, Wrapping Chips & Height Clamp):**
  - Replace JetBrains Mono ligature-triggering strings (`"--||--"`, `"--|/|--"`, `"--|P|--"`, `"--|N|--"`) with canonical ligature-free glyphs (`"-| |-"`, `"-|/|-"`, `"-|P|-"`, `"-|N|-"`) in `ContactSwitchChipsHost` and `TxtNodeEditTitle`; convert `QuickTagChipsHost` and `QuickConstChipsHost` to `<WrapPanel Orientation="Horizontal">` inside bounded vertical `ScrollViewer`s so `"OL2_TRIP"` wraps cleanly with ellipsis; clamp modal card `MaxHeight` to `Math.Max(240, height - 40)` for `~393 dp` landscape screens.
- **`REQ-05` (`INFO-L3b-2` — Batch `P3`: Inline Delay Validation Hint):**
  - Display an inline `DangerRed` hint `TextBlock` beneath `delayBox` in `AvaloniaPropertySheetBuilder.AddInlineDelayEditor` (`L2073-2120`) on invalid/non-finite input, reusing the already-localized `prompt` parameter (`0` JSON edits, `MinHeight >= 42 dp` preserved).

---

## 2. Out of Scope

- **NO edits** to `WiringSim.Android/` (including `ic_launcher.xml` and `MainActivity.cs` — `0` Android files invariant).
- **NO edits** to `WiringSim/` (Windows WPF).
- **NO edits** to `WiringSim.Core/` (including `PlcScanScheduler.cs`, `PlcCompilerAndRuntime.cs`, `CircuitSerializer.cs`, `PresetCircuitFactory.cs`, `PlcInstructionCatalog.cs`).
- **NO edits** to `WiringSim.Core/Resources/Strings.en.json` or `WiringSim.Core/Resources/Strings.vi.json` per locked G1/G4 decision **`[VERIFY-44] = (A)` Option A-strict** (`1096/1096` keys, `1098` lines, UTF-8 without BOM, `4/4` immutable `Str.Plc.*` KEY/VALUE locks, `44` `S60`-locked orphan keys / `45` actual unreferenced keys in non-test code; Option B / `DEV-19` is rejected after `Str.Plc.ToggleInstructions` passed G2 verification in both EN and VI).
- **NO edits** to `SchematicView.axaml(.cs)`, `AvaloniaSchematicCanvas.cs`, `AvaloniaWiringCanvas.cs`, `MainView.axaml(.cs)`, `VfdKeypadDialog`, or any of the `18` `ComponentRenderer` partials.
- **NO work** on `FEAT-007..009` or `WiringSim.SnapshotRunner/`.
- **NO edits** to `specs/00_PROJECT_INVARIANTS.md` during implementation batches `P1..P3` (`v1.11` ratchet `168 -> 173` + English-only policy documentation happens only at close).
- **NO modification, skipping, or deletion** of any existing test in the `168/168` baseline.

---

## 3. Detailed Behavior & Edge Cases (`BH-01..BH-07`)

| ID | Context / Input Condition | Expected Behavior | Edge Cases & Constraints |
|---|---|---|---|
| **`BH-01`** | Display sanitization via `WiringSim.Avalonia/Services/TextSanitizer.cs` (`P1`, **CONSTRAINT C1**) | (1) Preserve `public static string Clean(string? text)` signature and behavior for all `20` existing callers, adding ONLY definitely missing glyphs (`U+29C9` `⧉`, `U+21C4` `⇄`, `U+21C5` `⇅`; note `U+2442`, `U+25B8`, `U+25BE`, `U+270E` are already covered by `U+2300..U+27BF`). Do **NOT** convert `→` (`U+2192`), `←` (`U+2190`), or `↔` (`U+2194`) to ASCII inside `Clean()` so 2D canvas/schematic labels rendered in `Inter` remain untouched. (2) Add `public static string CleanDisplayLabel(string? text)`: runs an ASCII zero-allocation fast-path returning `text` untouched when no unsupported symbol, `U+2190..U+21FF`, `U+2980..U+29FF`, repeated spaces, or duplicate `"CW "`/`"CCW "` prefix is present; otherwise calls `Clean(text)`, maps `U+2192`→`"->"`, `U+2190`→`"<-"`, `U+2194`→`"<->"`, strips remaining `U+2190..U+21FF` and `U+2980..U+29FF`, collapses repeated spaces, trims, and strips redundant leading `"CW "`/`"CCW "` when the remainder already contains `"CW"`/`"CCW"` (case-insensitive). (3) Delegate `AvaloniaPropertySheetBuilder.SanitizeDisplayLabel(string? raw)` to `TextSanitizer.CleanDisplayLabel(raw)` while keeping exact signature `private static string SanitizeDisplayLabel(` (`S76` tripwire). | `U+00BB` (`»`) is preserved verbatim by both `Clean()` and `CleanDisplayLabel()`. `●` (`U+25CF`) in `AddCloseBranchDot` (`PlcLadderView.axaml.cs:2670`) is unaffected because `AddCloseBranchDot` does not pass `"●"` through `TextSanitizer` and `U+25CF` exists in both `Inter` and `JetBrainsMono`. Null/empty inputs return `string.Empty`. |
| **`BH-02`** | `TextBox` `Inter` font style & vector `AppIcon` replacements (`P1`, **CONSTRAINT C6**) | (1) Add `<Style Selector="TextBox"><Setter Property="FontFamily" Value="avares://WiringSim.Avalonia/Assets/Fonts#Inter" /></Style>` inside `Application.Styles` in `WiringSim.Avalonia/App.axaml` (right after `TextBlock` and `Button` styles at `L104-112`) and explicitly set `FontFamily = AppFonts.Inter` on `tbTitle` (`PlcLadderView.axaml.cs:1196`) so `→` (`U+2192` in Preset #5/#6 network titles) renders crisply in `Inter-SemiBold.ttf` instead of falling back to Android system Roboto SemiBold. (2) Add 4 non-colliding `StreamGeometry` keys (24×24 viewbox, stroke 1.75px matching existing icons) to `WiringSim.Avalonia/Assets/AppIcons.axaml`: `Icon.ChevronRight`, `Icon.ChevronDown`, `Icon.Copy`, `Icon.OpenBranch`. (3) Replace NO-GLYPH text characters in `PlcLadderView`: `btnCollapse` (`L1154`) -> `AppIcon.FromResource(net.IsCollapsed ? "Icon.ChevronRight" : "Icon.ChevronDown", size: 13, foreground: ComponentRenderer.CreateSolid(pal.CardHeaderFg))`; `btnDup` (`L1234`) -> `AppIcon.FromResource("Icon.Copy", size: 14, foreground: ComponentRenderer.CreateSolid(pal.CardHeaderFg))`; `editChip` (`L2256`) -> reuse verified existing `Icon.Design` (`AppIcons.axaml:15`, same as `PlcLadderView.DataBlocks.cs:518`) on WCAG-compliant `inlineTokens["AccentPrimaryFillBrush"]` background (`#1D5FA8` Light `6.45:1` / `#245D99` Dark `6.77:1`, fixing the existing Dark-mode `2.37:1` contrast failure of `#FFFFFF` on `pal.SelectionBlue` `#6DAEE8`); `BtnOpenBranch` (`PlcLadderView.axaml:224-226`) -> `<StackPanel Orientation="Horizontal" Spacing="4">` with `<controls:AppIcon Data="{StaticResource Icon.OpenBranch}" Width="14" Height="14" />` + `<TextBlock x:Name="TxtOpenBranch" Text="Open Br" VerticalAlignment="Center" />`, and `RefreshLocalizedTexts()` (`L3350`) sets `TxtOpenBranch.Text = TextSanitizer.Clean(LocalizationManager.Get("Str.Plc.AvOpenBranch"))` (stripping `⑂` `U+2442` -> `"Open Br"` / `"Mở nhánh"` with `0` JSON edits). | Keep `TxtCloseBranch` (`» Close Br` / `» Đóng nhánh`) intact (`»` `U+00BB` is present in all 5 bundled TTFs and locked by `S48`/`S63`). `TextBox` instances with explicit `FontFamily="...#JetBrains Mono"` (DB/pin editors) continue overriding the global `TextBox` style with `JetBrains Mono`. |
| **`BH-03`** | Elimination of hardcoded Vietnamese literals (`P1`, `[VERIFY-44]=A` Option A-strict, `DEV-09`) | Remove all 4 bare Vietnamese string literals in `PlcLadderView.axaml.cs`: (1) `L2256` (`editChip`): icon-only `AppIcon.FromResource("Icon.Design", size: 12, foreground: Brushes.White)` on `inlineTokens["AccentPrimaryFillBrush"]` (compact `28 × 22` pill centered below inline node via `nl.X + nl.Width * 0.5 - 14`) with `ToolTip.Tip` set to `LocalizationManager.Get("Str.Plc.CtxInlineEdit")` (verified EN=`"Inline edit"`, VI=`"Sửa nhanh tại chỗ"` at `Strings.en/vi.json:732`); zero `"Sửa"`, zero `▾`/`✎`. (2) `L1198` (`tbTitle.Watermark`): `LocalizationManager.Get("Str.Plc.CtxRenameNet")` (verified EN=`"Rename network..."`, VI=`"Đổi tiêu đề Network..."`). (3) `L2893-2895` (`OpenGraphNodeEditor` pin watermarks): language-neutral `"T#3s / %MD12"`, `"5 / %MW10"`, `$"{pin.DefaultDataType} / Tag (%MW/%MD)"` (removes `"hoặc"`). (4) `L1388` (empty-network hint button): **LOCKED to Option A-strict** — `Content = "+ " + LocalizationManager.Get("Str.Plc.ToggleInstructions")` (verified at `Strings.en/vi.json:467`: EN=`"Instructions"` -> `"+ Instructions"`, VI=`"Thư viện lệnh"` -> `"+ Thư viện lệnh"`). Option B (`DEV-19` / `Str.Plc.AvEmptyNetworkHint`) is **rejected** because `Str.Plc.ToggleInstructions` is verified present in both EN and VI. Hardcoding an English literal is **explicitly forbidden**. | Switching EN ↔ VI at runtime triggers `RefreshLocalizedTexts()`; if `TabLadderPanel.IsVisible && _plc is not null`, `RefreshLocalizedTexts()` must also refresh ladder labels (rebuild networks UI) so network watermarks and empty-network hints reflect the newly selected language immediately. |
| **`BH-04`** | `tbTitle` Undo-safe dirty tracking (`P1`, **CONSTRAINT C3**) | Because `BH-02` renders `net.Title` directly in `AppFonts.Inter` (which contains `U+2192` `→`), `tbTitle.Text` equals `net.Title` verbatim without lossy transformation. Focusing and blurring `tbTitle` without user edits sees `t == net.Title` and pushes **zero** spurious Undo snapshots. If any future fallback ever transforms `tbTitle.Text` before display (e.g., stripping an unknown emoji in a user-imported `.json`), store `string initialDisplayedTitle = tbTitle.Text ?? string.Empty;` and compare `t != initialDisplayedTitle` before calling `PushUndoSnapshot()` and updating `net.Title`. | Preserves full Undo/Redo determinism (`MaxUndoSteps = 50`) and prevents `MarkDirty()` / `HasPendingDownload = true` false positives when tapping a network header. |
| **`BH-05`** | Responsive top & bottom toolbars (`P2`, `[VERIFY-45]=A`) | Subscribe to `SizeChanged` in `PlcLadderView()` constructor (mirroring `MainView.axaml.cs:91`) invoking `ApplyResponsiveLayout(double width, double height)`: (1) **Top toolbar (`PlcHeaderBorder`, `L97-186`):** organize controls into two named `WrapPanel`/`StackPanel` groups inside a `<Grid x:Name="PlcHeaderGrid" RowDefinitions="Auto,Auto" ColumnDefinitions="Auto,*" ColumnSpacing="6">`: **Group 0 (`PlcHeaderNavPanel`)** = `BtnBack`, `TxtPlcHeader`, `CpuStateBadge`, vertical divider, `BtnTabLadder`, `BtnTabTags`, `BtnTabDataBlocks`, `BtnTabIo`; **Group 1 (`PlcHeaderActionPanel`)** = `BtnCompile`, `BtnDownload`, `BtnOnline`, `BtnCpuRun`, `BtnCpuStop`, `BtnThemeToggle`. At `width >= 1150 dp`: place both groups on Row 0 (Columns 0 & 1, `RowSpacing = 0`, single row). At `width < 1150 dp` (including `~851 dp` landscape and `< 640 dp` portrait): place Group 0 on Row 0 (ColSpan 2) and Group 1 on Row 1 (ColSpan 2, `RowSpacing = 5`), with `0` horizontal scrollbar on the top toolbar at `~851 dp` landscape (`BtnDownload` fully visible, never clipped to `"Dow"`). At `width < 640 dp` portrait: allow each row's `WrapPanel` (or compact padding `6,0` + `FontSize = 11.5`) to stay cleanly within `~393 dp` without clipping `BtnDownload`. (2) **Bottom toolbar (`BottomToolbarBorder`, `L212-294`):** normalize `BtnOpenBlockPicker`, `BtnDeleteSelection`, and `BtnAddNetwork` `Height` from `38` -> `36` (uniform `36 dp` compact toolbar height preserving vertical room for `NetworksVerticalScroll` on `~393 dp` landscape), and set `HorizontalScrollBarVisibility="Hidden"` on its `ScrollViewer` (smooth touch-pan without visible scrollbar chrome). | Must preserve `x:Name="BtnTabTags"` as a `Button` (`MainView.OpenPlcLadderForComponent`), all `11` required `x:Name`s and `28` instruction `Tag`s (`CrossPlatformSyncTests`), and 4-edge `ApplySafeAreaInsets` on `TabDataBlocksPanel`, `DbEditorOverlay`, `DbFieldEditorOverlay` (`S40`). Also apply `insets` to `NodeEditorOverlay` and `BlockPickerOverlay` without altering the 3 locked single-line `S40` statements. |
| **`BH-06`** | `NodeEditorOverlay` ligature-free glyphs, wrapping tag chips & height clamp (`P2`, `[VERIFY-46]=A`, **CONSTRAINT C2**) | (1) In `OpenGraphNodeEditor` (`PlcLadderView.axaml.cs:2842-2848`), replace `contactOptions` labels `"--||--"`, `"--|/|--"`, `"--|P|--"`, `"--|N|--"` with canonical ligature-free labels `"-| |-"`, `"-|/|-"`, `"-|P|-"`, `"-|N|-"` (identical to canvas `FormatInlineGlyph` and bottom toolbar; avoids `JetBrainsMono-Bold.ttf` `hyphen_hyphen.liga` / `bar_bar_hyphen.liga`). (2) Update `TxtNodeEditTitle` (`L2814`): for inline nodes (`meta?.IsInlineGlyph == true`), render clean `FormatInlineGlyph(node.Kind)` with `FontFamily = AppFonts.JetBrainsMono` (e.g., `"-| |-"` / `"-|/|-"`, or `"-| |- (NO)"` via `node.Kind`), instead of proportional `"|   | (--||--)"`; for function boxes keep `meta.BoxHeader` (`TON`, `CTU`, `RS`, etc.). (3) In `PlcLadderView.axaml:543-548`, convert `QuickTagChipsHost` and `QuickConstChipsHost` from single-row horizontal `StackPanel` (`MaxHeight="40"` / `"36"`) to `<WrapPanel Orientation="Horizontal">` inside bounded vertical `ScrollViewer`s (`VerticalScrollBarVisibility="Auto"`, `HorizontalScrollBarVisibility="Disabled"`, `MaxHeight="96"` for tags, `MaxHeight="68"` for constants). Widen `AddChipButton(StackPanel host, ...)` -> `AddChipButton(Panel host, ...)`, add `Margin = new Thickness(0, 0, 5, 5)`, `MaxWidth = 210`, and `TextTrimming = TextTrimming.CharacterEllipsis` on the inner `TextBlock` so `"OL2_TRIP" (%I0.3)` wraps cleanly and never clips. (4) Name modal card `Border`s (`BlockPickerCard`, `NodeEditorCard`, `DbConfirmOverlayCard`) and clamp `MaxHeight = Math.Max(240.0, height - 40.0)` inside `ApplyResponsiveLayout` so `Save`/`Cancel` buttons remain reachable on `~393 dp` tall landscape phones. | Preserve `x:Name="QuickTagChipsHost"`, `x:Name="ContactSwitchChipsHost"`, `x:Name="DynamicPinEditorsHost"` (`CrossPlatformSyncTests`), and preserve `S52` short-circuit (`if (_editingGraphNode is null || _editingGraphNode.Kind == cKind) return;` before `SwitchContactKind(`). Applies uniformly to ALL Ladder node editors (contacts, coils, timers, counters, RS/SR, math, move, compare). |
| **`BH-07`** | `AddInlineDelayEditor` inline validation hint (`P3`, `INFO-L3b-2`, `[VERIFY-47]=A`) | In `AvaloniaPropertySheetBuilder.AddInlineDelayEditor` (`AvaloniaPropertySheetBuilder.cs:2073-2120`), add a `TextBlock` directly below `root.Children.Add(row);` initialized with `IsVisible = false`, `FontSize = 11`, `Foreground = palette.DangerRed`, `TextWrapping = TextWrapping.Wrap`, `Margin = new Thickness(2, -4, 0, 0)`. Keep `delayBox.MinHeight = TouchButtonMinHeight` (`42`) and `applyBtn.MinHeight = TouchButtonMinHeight` (`42`). When `applyBtn.Click` fails `double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) && double.IsFinite(val)`: keep the previous valid value unchanged, set `hintText.Text = prompt`, `hintText.IsVisible = true`, and `delayBox.BorderBrush = palette.DangerRed`. On `delayBox.TextChanged` or a valid apply: set `hintText.IsVisible = false` and restore `delayBox.BorderBrush = palette.ButtonBorder`. Valid numeric values outside `[minSeconds, maxSeconds]` continue to clamp via `Math.Clamp(val, minSeconds, maxSeconds)` and apply cleanly. | Reuses existing localized `prompt` (`Str.Menu.CustomDelayPrompt` / `Str.Menu.Ah3CustomPrompt`) -> **`0` JSON edits**. Comma decimal input (`"2,5"`) continues converting via `.Replace(',', '.')`. Preserves `S76` (`InvariantCulture`, `Replace(',', '.')`, `TouchButtonMinHeight = 42`, `0` banned hex, `0` `isVi ?`). |

---

## 4. API Contracts & File Allowlist

### 4.1. Existing Contracts Preserved (No Breaking Changes)
- `WiringSim.Avalonia.Services.TextSanitizer.Clean(string? text)` — signature unchanged; `→`/`←`/`↔` preserved for 2D canvas/schematic callers (`ComponentRenderer.cs:616`, `SchematicRenderer.cs:78`).
- `WiringSim.Avalonia.Helpers.AvaloniaPropertySheetBuilder.SanitizeDisplayLabel(string? raw)` — **exact signature `private static string SanitizeDisplayLabel(` preserved** (`S76` tripwire at `LayoutAndMobileUxTests.cs:372`).
- `WiringSim.Avalonia.Views.PlcLadderView`:
  - Public API unchanged: `CloseRequested`, `ProgramModified`, `PlcStateChanged`, `BindPlc(PlcControllerComponent)`, `RefreshLiveState()`, `OpenNodePinEditorById(string, string)`.
  - Required `x:Name` controls preserved: `BtnTabTags` (must remain a `Button` for `MainView.OpenPlcLadderForComponent` at `MainView.axaml.cs:677`), `BtnUndo`, `BtnRedo`, `BtnOpenBranch`, `BtnCloseBranch`, `BtnOpenBlockPicker`, `BtnDeleteSelection`, `BtnAddNetwork`, `BtnThemeToggle`, `QuickTagChipsHost`, `DynamicPinEditorsHost`, `ContactSwitchChipsHost` (`CrossPlatformSyncTests:365-370`), `BtnTabDataBlocks`, `TabDataBlocksPanel`, `DbEditorOverlay`, `DbFieldEditorOverlay` (`S40`), `TxtNewTagName`, `TxtNewTagComment` with exact `S64` attribute order (`PlcLadderView.axaml:302,313`).
  - All `28` instruction `Tag` attributes preserved in `PlcLadderView.axaml` (`CrossPlatformSyncTests:378-392`).
- `ApplySafeAreaInsets` 4-edge single-line statements preserved (`S40`), `BindPlc` & `OpenGraphNodeEditor` `chip.Click` short-circuit preserved (`S52`), `GetPalette()` / `OnToggleThemeClick` preserved (`S69`/`S72`), `RefreshLocalizedTexts()` `S64` (`S64_I18n_Dev09Closure_ZeroInlineIsViStrings_Remain`) checks preserved.
- **Verified P1/P2 Pre-Check Signatures & Contrast Audit (Read-Only G2):**
  - `Str.Plc.ToggleInstructions` (`Strings.en/vi.json:467`): EN = `"Instructions"`, VI = `"Thư viện lệnh"` (**PASS** — Option A-strict unlocked).
  - `Str.Plc.CtxInlineEdit` (`Strings.en/vi.json:732`): EN = `"Inline edit"`, VI = `"Sửa nhanh tại chỗ"` (**PASS** — usable for `editChip` `ToolTip.Tip`).
  - `AppIcon.FromResource` (`WiringSim.Avalonia/Controls/AppIcon.cs:87`): `public static AppIcon FromResource(string resourceKey, double size = 18, IBrush? foreground = null, double strokeThickness = 1.75)`; XML namespace in `PlcLadderView.axaml:3` is `xmlns:controls="clr-namespace:WiringSim.Avalonia.Controls"`.
  - `IsInlineGlyph`: `PlcInstructionMeta.IsInlineGlyph` (`bool`, `PlcInstructionCatalog.cs:15`), `PlcInstructionCatalog.IsInlineGlyph(LadderElementKind kind)` (`PlcInstructionCatalog.cs:305-306`), and `LadderNodeLayout.IsInlineGlyph` (`bool`, `LadderGraphLayoutEngine.cs:37`). In `OpenGraphNodeEditor`, `var meta = PlcInstructionCatalog.Get(node.Kind);` is already in scope, so `meta?.IsInlineGlyph == true` directly gates `FormatInlineGlyph(node.Kind)` (`PlcLadderView.axaml.cs:2722`).
  - `editChip` WCAG 2.1 AA contrast audit (`Brushes.White` `#FFFFFF` foreground):
    - Current `pal.SelectionBlue`: Light `#1D5FA8` = **`6.45:1`** (PASS); Dark `#6DAEE8` = **`2.37:1`** (**FAIL `< 4.5:1`**).
    - **Required P1 fix:** Use `inlineTokens["AccentPrimaryFillBrush"]` (`#1D5FA8` Light = **`6.45:1`**, `#245D99` Dark = **`6.77:1`**) with `Brushes.White`, matching `DbFieldsHost` edit button (`PlcLadderView.DataBlocks.cs:524`).
  - Exact `S64` `[Fact]` name (`WiringSim.Tests/LocalizationTests.cs:134`): `S64_I18n_Dev09Closure_ZeroInlineIsViStrings_Remain`.

### 4.2. New / Extended Signatures
```csharp
// WiringSim.Avalonia/Services/TextSanitizer.cs
public static string CleanDisplayLabel(string? text);

// WiringSim.Avalonia/Views/PlcLadderView.axaml.cs
private void OnViewSizeChanged(object? sender, SizeChangedEventArgs e);
private void ApplyResponsiveLayout(double width, double height);
private static void AddChipButton(Panel host, string text, string bgHex, string fgHex, string borderHex, Action onClick);
```

### 4.3. Per-Batch File Allowlist (Sequential `P1 -> P2 -> P3`, `0` Core, `0` Android, `0` WPF)

> **SDD Discipline:** Total implementation Allowlist is **`7` files** (all `MODIFY`, `0` `CREATE`, `0` `WiringSim.Core`, `0` `WiringSim.Android`, `0` `WiringSim` WPF, `0` `Strings.*.json` edits). Each batch executes the 5-step audit pipeline (`Antigravity -> SHA256 Evidence -> Gemini A1–A6 -> Qwen Layer 1 -> Separate Commit`) plus `G5-smoke-lite` before advancing.
> **Line-Number Hint Rule:** All line numbers recorded in this spec are **reference hints only** (captured at `HEAD = 40d73d9`). Every `P1`/`P2`/`P3` implementation and audit step MUST locate targets by exact symbol name / `x:Name` against the current source file.

| Batch | Action | Relative Path | Purpose | Target Baseline |
|---|---|---|---|---|
| **`P1`** | `MODIFY` | `WiringSim.Avalonia/Services/TextSanitizer.cs` | Add missing glyphs (`U+29C9`, `U+21C4`, `U+21C5`) to `Clean()`, add `CleanDisplayLabel(string?)` with arrow mapping, CW/CCW dedup & ASCII zero-alloc fast-path (`BH-01`). | `170/170` (`+S77, S78`) |
| **`P1`** | `MODIFY` | `WiringSim.Avalonia/App.axaml` | Add global `TextBox` `FontFamily="avares://WiringSim.Avalonia/Assets/Fonts#Inter"` style (`BH-02`). | `170/170` |
| **`P1`** | `MODIFY` | `WiringSim.Avalonia/Assets/AppIcons.axaml` | Add 4 non-colliding `StreamGeometry` keys: `Icon.ChevronRight`, `Icon.ChevronDown`, `Icon.Copy`, `Icon.OpenBranch` (`BH-02`). | `170/170` |
| **`P1`** | `MODIFY` | `WiringSim.Avalonia/Helpers/AvaloniaPropertySheetBuilder.cs` | Delegate `SanitizeDisplayLabel` to `TextSanitizer.CleanDisplayLabel` while preserving exact `private static string SanitizeDisplayLabel(` signature (`BH-01`, `S76`). | `170/170` |
| **`P1`** | `MODIFY` | `WiringSim.Avalonia/Views/PlcLadderView.axaml` | Replace `⑂ Open Br` (`U+2442`) on `BtnOpenBranch` with `Icon.OpenBranch` + `TxtOpenBranch` (`"Open Br"`) (`BH-02`). | `170/170` |
| **`P1`** | `MODIFY` | `WiringSim.Avalonia/Views/PlcLadderView.axaml.cs` | Replace `▸`/`▾`, `⧉`, `"▾ Sửa"`/`"✎ Sửa"` with vector `AppIcon`; switch `editChip` background to `inlineTokens["AccentPrimaryFillBrush"]` (WCAG `>= 6.45:1` Light/Dark) + `ToolTip.Tip` (`Str.Plc.CtxInlineEdit`); set `tbTitle.FontFamily = AppFonts.Inter` (Undo-safe `BH-04`); remove all 4 hardcoded VI literals (`L1198` -> `Str.Plc.CtxRenameNet`, `L1388` -> `"+ " + Str.Plc.ToggleInstructions`, `L2256`, `L2893-2895`); route `Str.Plc.AvOpenBranch` through `TextSanitizer.Clean` (`BH-02`, `BH-03`, `BH-04`). | `170/170` |
| **`P1`** | `MODIFY` | `WiringSim.Tests/LayoutAndMobileUxTests.cs` | Add `[Fact]` **`S77`** & **`S78`**. | `170/170` |
| **`P2`** | `MODIFY` | `WiringSim.Avalonia/Views/PlcLadderView.axaml` | Convert `PlcHeaderBorder` to responsive 2-row Grid (`PlcHeaderGrid`, `PlcHeaderNavPanel`, `PlcHeaderActionPanel`); normalize `BottomToolbarBorder` button heights to `36 dp` & `HorizontalScrollBarVisibility="Hidden"`; convert `QuickTagChipsHost` & `QuickConstChipsHost` to `<WrapPanel>` inside vertical `ScrollViewer`s; name modal card borders (`BH-05`, `BH-06`). | `172/172` (`+S79, S80`) |
| **`P2`** | `MODIFY` | `WiringSim.Avalonia/Views/PlcLadderView.axaml.cs` | Add `SizeChanged` -> `ApplyResponsiveLayout(width, height)` (`< 1150 dp` 2-row top bar, `< 640 dp` compact portrait, modal `MaxHeight` clamp); switch `ContactSwitchChipsHost` & `TxtNodeEditTitle` to ligature-free `"-| |-"`..`"-|N|-"`; widen `AddChipButton(Panel host, ...)` with `MaxWidth = 210` + `CharacterEllipsis` (`BH-05`, `BH-06`). | `172/172` |
| **`P2`** | `MODIFY` | `WiringSim.Tests/LayoutAndMobileUxTests.cs` | Add `[Fact]` **`S79`** & **`S80`**. | `172/172` |
| **`P3`** | `MODIFY` | `WiringSim.Avalonia/Helpers/AvaloniaPropertySheetBuilder.cs` | Add inline `DangerRed` validation hint `TextBlock` under `delayBox` in `AddInlineDelayEditor` (`BH-07`). | `173/173` (`+S81`) |
| **`P3`** | `MODIFY` | `WiringSim.Tests/LayoutAndMobileUxTests.cs` | Add `[Fact]` **`S81`**. | `173/173` |
| **Close** | `MODIFY` | `specs/POST-FEAT-006b-PlcLadderView-Mobile-Polish.md`, `specs/00_PROJECT_INVARIANTS.md` | Close spec (`IMPLEMENTED`), ratchet `00_PROJECT_INVARIANTS.md` to `v1.11` (`168 -> 173/173`), and record **CONSTRAINT C4** (English-only policy for all new `specs/*.md`, Antigravity prompts, reports, evidence, and `.ps1` scripts). | `173/173` |

---

## 5. Mandatory Test Matrix (`S77..S81`, Ratchet `168 -> 173/173`)

All five new tests are `[Fact]` methods in `WiringSim.Tests/LayoutAndMobileUxTests.cs` (`0` `[Theory]`, `+5` actual xUnit cases: `168 -> 170 -> 172 -> 173/173`, `0` Error, `0` C# Warning, keeping `2 XA0141`, `S30 = S49 = 0 B`, and `100%` of existing `168/168` tests unchanged):

| Test ID | Batch | Exact `[Fact]` Method Name | Verification Criteria (Given / When / Then) |
|---|---|---|---|
| **`S77`** | `P1` | `S77_PlcLadderView_AndTextSanitizer_ZeroNoGlyphCodePoints_AndCentralizedArrowCleanup` | Static/source-contract verification (`WiringSim.Tests` references `WiringSim.Core` only; runtime verification of `CleanDisplayLabel` is executed in `G5-smoke-lite P1`): (1) Verify `TextSanitizer.cs` defines `public static string CleanDisplayLabel(string? text)`, keeps `Clean(string? text)` without ASCII-mapping `→`/`←`/`↔` while adding `U+29C9`/`U+21C4`/`U+21C5`, maps `U+2192`->`"->"`, `U+2190`->`"<-"`, `U+2194`->`"<->"` and deduplicates `"CW "`/`"CCW "` inside `CleanDisplayLabel`, retains an ASCII zero-alloc fast-path, and `AvaloniaPropertySheetBuilder.SanitizeDisplayLabel` delegates to `TextSanitizer.CleanDisplayLabel`. (2) Strip comments from `PlcLadderView.axaml`, `PlcLadderView.axaml.cs`, `PlcLadderView.DataBlocks.cs`: assert **`0` occurrences** of NO-GLYPH code points `U+2442` (`⑂`), `U+25B8` (`▸`), `U+25BE` (`▾`), `U+270E` (`✎`), `U+270F` (`✏`), `U+29C9` (`⧉`), `U+21C4` (`⇄`), `U+21C5` (`⇅`). (3) Assert `App.axaml` sets `FontFamily` to `Inter` on `TextBox`, `AppIcons.axaml` defines `Icon.ChevronRight`, `Icon.ChevronDown`, `Icon.Copy`, `Icon.OpenBranch`, `Icon.Design`, `PlcLadderView.axaml.cs` calls `TextSanitizer.Clean(` on `Str.Plc.AvOpenBranch`, and `editChip` uses `AccentPrimaryFillBrush` (not `pal.SelectionBlue`). |
| **`S78`** | `P1` | `S78_PlcLadderView_ZeroHardcodedVietnameseLiterals_AndDev09Hygiene` | Strip comments (`/*...*/`, `//...`, `<!--...-->`) from `PlcLadderView.axaml`, `PlcLadderView.axaml.cs`, `PlcLadderView.DataBlocks.cs`: (1) Assert `0` occurrences of `"Sửa"`, `"Tiêu đề Network"`, `"Chạm vào đây"`, `"hoặc"`, and `0` `isVi ?`. (2) Run **case-sensitive** regex `[\u00C0-\u024F\u1E00-\u1EFF]` (explicitly WITHOUT `RegexOptions.IgnoreCase`, avoiding `U+017F`/`U+0130` ASCII case-folding false positives — G2 verified `0` false positives across all 3 files once the 4 VI literals are removed!). (3) Assert `S64` `TxtNewTagName` / `TxtNewTagComment` exact attribute order and `RefreshLocalizedTexts` remain intact. |
| **`S79`** | `P2` | `S79_PlcLadderView_ResponsiveToolbars_NoDownloadClip_AndSafeAreaPreserved` | Static check of `PlcLadderView.axaml` & `PlcLadderView.axaml.cs`: (1) Assert `SizeChanged` subscribes to responsive handler `ApplyResponsiveLayout(` with landscape `< 1150` and portrait `< 640` breakpoints reflowing `PlcHeaderNavPanel` and `PlcHeaderActionPanel` into a 2-row Grid (no horizontal `ScrollViewer` wrapping `PlcHeaderGrid`). (2) Assert `BottomToolbarBorder` uses `HorizontalScrollBarVisibility="Hidden"` and uniform `Height="36"` (no `Height="38"` mismatches). (3) Assert `x:Name="BtnTabTags"` (`Button`), `x:Name="BtnDownload"`, all `11` `CrossPlatformSyncTests` names, `28` instruction `Tag`s, and `ApplySafeAreaInsets` 4-edge checks (`S40`) are preserved. |
| **`S80`** | `P2` | `S80_PlcLadderView_NodeEditor_LigatureFreeContactGlyphs_AndWrappingTagChips` | Static check of `PlcLadderView.axaml` & `PlcLadderView.axaml.cs`: (1) Assert `OpenGraphNodeEditor` does NOT contain `"--||--"`, `"--|/|--"`, `"--|P|--"`, `"--|N|--"` and uses ligature-free `"-| |-"`, `"-|/|-"`, `"-|P|-"`, `"-|N|-"`; assert `TxtNodeEditTitle` avoids proportional `meta?.BoxHeader` + `meta?.Symbol` concatenation for inline nodes. (2) Assert `QuickTagChipsHost` and `QuickConstChipsHost` are `<WrapPanel` (not single-row `<StackPanel` inside `MaxHeight="40"`), `AddChipButton(Panel host,` applies `TextTrimming.CharacterEllipsis` and `MaxWidth`, and `ApplyResponsiveLayout` clamps modal card `MaxHeight`. (3) Assert `S52` short-circuit (`_editingGraphNode.Kind == cKind` before `SwitchContactKind(`) remains intact. |
| **`S81`** | `P3` | `S81_AvaloniaPropertySheet_AddInlineDelayEditor_ShowsInlineHintOnInvalidInput_PreservesTouchHeight` | Static check of `AvaloniaPropertySheetBuilder.cs` `AddInlineDelayEditor`: (1) Assert invalid-input branch sets hint `TextBlock` visible (`IsVisible = true`) using `prompt` and `palette.DangerRed` border/foreground, and clears on `TextChanged` and valid apply. (2) Assert `TouchButtonMinHeight >= 42`, `InvariantCulture`, `Replace(',', '.')`, `Math.Clamp`, `0` banned WCAG hex, `0` `isVi ?`, and `0` new unverified `Str.*` keys. |

---

## 6. `[VERIFY-43..47]` Decisions & Mandatory Constraints `C1..C6`

### 6.1. Locked G1 Decisions (`2026-12-25`, Layer 1 + Owner)

- **`[VERIFY-43]` `TextSanitizer` Centralization & `TextBox` Font Scope:**
  - *Locked Decision:* **`[x] (A)` with `CONSTRAINT C1` & `C3`** — Add `TextSanitizer.CleanDisplayLabel(string?)`, keep `TextSanitizer.Clean(string?)` safe for 2D canvas arrows (`→`/`←`/`↔` untouched; only add `U+29C9`, `U+21C4`, `U+21C5`), delegate `AvaloniaPropertySheetBuilder.SanitizeDisplayLabel` (keeping exact `S76` signature), add global `TextBox` `Inter` style in `App.axaml`, and switch `btnCollapse`, `btnDup`, `editChip`, `BtnOpenBranch` to vector `AppIcon` / `TextSanitizer.Clean`.
- **`[VERIFY-44]` `Strings.en.json` / `Strings.vi.json` Touch vs Zero-JSON-Edit Reuse:**
  - *Locked Decision (`G1` + `G4` signed `2026-12-25`):* **`[x] (A)` Option A-strict LOCKED (`0` JSON edits, `0` new `DEV`, `1096/1096` preserved)** — works cleanly across all 4 `PlcLadderView` sites and `INFO-L3b-2`:
    - `BtnOpenBranch`: `TextSanitizer.Clean(LocalizationManager.Get("Str.Plc.AvOpenBranch"))` (`"Open Br"` / `"Mở nhánh"`).
    - `editChip` (`L2256`): icon-only `Icon.Design` on `AccentPrimaryFillBrush` (`6.45:1` Light / `6.77:1` Dark) + `ToolTip.Tip` using verified `Str.Plc.CtxInlineEdit` (`"Inline edit"` / `"Sửa nhanh tại chỗ"`, `Strings.en/vi.json:732`).
    - `tbTitle` Watermark (`L1198`): verified `Str.Plc.CtxRenameNet` (`"Rename network..."` / `"Đổi tiêu đề Network..."`).
    - Pin watermarks (`L2893-2895`): language-neutral `"T#3s / %MD12"`, `"5 / %MW10"`, `$"{pin.DefaultDataType} / Tag (%MW/%MD)"`.
    - Empty-network hint button (`L1388`): `"+ " + LocalizationManager.Get("Str.Plc.ToggleInstructions")` (verified at `Strings.en/vi.json:467`: EN=`"Instructions"` -> `"+ Instructions"`, VI=`"Thư viện lệnh"` -> `"+ Thư viện lệnh"`).
    - `INFO-L3b-2`: reuses `prompt` (`Str.Menu.CustomDelayPrompt` / `Str.Menu.Ah3CustomPrompt`).
    - *Rejected:* Option B (`DEV-19` / append-only `Str.Plc.AvEmptyNetworkHint`) is permanently rejected (`DEV-19` unused).
- **`[VERIFY-45]` Top & Bottom Toolbar Responsive Layout:**
  - *Locked Decision:* **`[x] (A)`** — `SizeChanged` -> `ApplyResponsiveLayout(width, height)` with 2-row Grid on `PlcHeaderBorder` below `1150 dp` (`< 640 dp` compact portrait) eliminating `BtnDownload` clip and top horizontal scrollbar; normalized `36 dp` compact height + `HorizontalScrollBarVisibility="Hidden"` on `BottomToolbarBorder`.
- **`[VERIFY-46]` `%I0.2` Contact / Node Editor Modal Scope (`NodeEditorOverlay`):**
  - *Locked Decision:* **`[x] (A)` with `CONSTRAINT C2`** — Fix all Ladder element editors uniformly: ligature-free `"-| |-"`..`"-|N|-"` in `ContactSwitchChipsHost` & `TxtNodeEditTitle`, `<WrapPanel>` inside bounded vertical `ScrollViewer`s (`96 dp` / `68 dp`) for `QuickTagChipsHost` & `QuickConstChipsHost` (`MaxWidth = 210`, `CharacterEllipsis`), and dynamic modal `MaxHeight` clamping (`height - 40`).
- **`[VERIFY-47]` Include Optional `INFO-L3b-2` (`AddInlineDelayEditor` Inline Hint):**
  - *Locked Decision:* **`[x] (A)`** — Include as Batch `P3` (`0` JSON edits, reuses localized `prompt`, `MinHeight >= 42 dp`, adds `S81`, final ratchet `173/173`).

### 6.2. Mandatory Constraints (`C1..C6`)
- **`C1` (`TextSanitizer` Separation):** Keep `TextSanitizer.Clean(string?)` safe for 2D canvas arrows (`→`/`←`/`↔` untouched; only add definitely missing glyphs `U+29C9`, `U+21C4`, `U+21C5`); put arrow-to-ASCII mapping and CW/CCW deduplication in `CleanDisplayLabel(string?)`.
- **`C2` (Uniform `NodeEditorOverlay` Polish & Height Clamp):** Fix contact glyph ligatures, tag/constant chip wrapping + ellipsis, and modal `MaxHeight` clamping uniformly across all Ladder element types while preserving `S52`.
- **`C3` (`tbTitle` Undo Safety):** Keep `net.Title` unmutated on focus/blur (`Inter` renders `→` natively); never trigger spurious `PushUndoSnapshot()` or `MarkDirty()` when displaying an unmodified title.
- **`C4` (English-Only SDD Policy):** Record in `specs/00_PROJECT_INVARIANTS.md` (`v1.11` at close) that all new `specs/*.md`, Antigravity prompts, reports, evidence artifacts, and `.ps1` scripts must be written strictly in clear, plain English (without retro-translating existing Vietnamese specs).
- **`C5` (Strict Platform & Test Baselines):** Keep `0` `WiringSim.Core` files, `0` `WiringSim.Android` files, `0` `WiringSim` (WPF) files, `0` `Strings.*.json` edits, `S30 = S49 = 0 B`, and `0` edits to existing tests (`168/168` untouched).
- **`C6` (`AppIcons.axaml` Verified Keys Only):** Reuse verified existing `StreamGeometry` key `Icon.Design` and add only verified non-colliding new keys (`Icon.ChevronRight`, `Icon.ChevronDown`, `Icon.Copy`, `Icon.OpenBranch`).

---

## 7. Traceability Matrix (`REQ -> BH -> S`)

| Requirement (`REQ`) | Source Issue | Batch | Behaviors (`BH`) | Verification Test (`S`) |
|---|---|---|---|---|
| `REQ-01` | `INFO-L3b-3a` (NO-GLYPH boxes + `TextSanitizer`) | `P1` | `BH-01`, `BH-02`, `BH-04` | `S77` |
| `REQ-02` | `INFO-L3b-3b` (Hardcoded VI literals / `DEV-09`) | `P1` | `BH-03` | `S78` |
| `REQ-03` | `INFO-L3b-3c` (Top/bottom toolbars & `Download` clip) | `P2` | `BH-05` | `S79` |
| `REQ-04` | `INFO-L3b-3d` (`%I0.2` ligatures & `"OL2_TRIP"` clip) | `P2` | `BH-06` | `S80` |
| `REQ-05` | `INFO-L3b-2` (`AddInlineDelayEditor` silent invalid input) | `P3` | `BH-07` | `S81` |

---

## 8. Performance, Allocation & Touch-Target Budget

| Path / Surface | Allocation / Size Budget | Target | Verification |
|---|---|---|---|
| PLC Scan Hot Path (`S30`) & Drag-Close (`S49`) | **`0 B / scan`**, **`0 B / frame`** | `< 1 ms / scan`, `60–120 FPS` | Existing `S30` & `S49` (`WiringSim.Core` untouched) |
| `TextSanitizer.CleanDisplayLabel` (ASCII fast-path) | **`0 B` allocation** (returns input reference directly when no transform is needed) | O(N) single pass | `S77` fast-path check |
| `PlcLadderView.ApplyResponsiveLayout` | **0 per-frame allocation** (runs only on `SizeChanged`, never during pointer move or 10 Hz live monitor refresh) | `60–120 FPS` | `S79` + `G5-smoke-lite P2` |
| Horizontal Toolbars (`PlcHeaderBorder`, `BottomToolbarBorder`) | **Compact `36 dp` button height** | Preserves `>= 230 dp` vertical canvas viewport on `~393 dp` landscape phones | `S79` + `G5-smoke-lite P2` |
| Property Sheet / Delay Editor (`AvaloniaPropertySheetBuilder`) | **`MinHeight >= 42 dp`** (`TouchButtonMinHeight = 42`) | Comfortable mobile touch target | `S76` + `S81` |

---

## 9. Deviations (`DEV-xx`) & `INFO` Tracking

- **Inherited Register:** `DEV-01` through `DEV-18` (verified across `specs/FEAT-001..006*.md` and `specs/POST-FEAT-006-Layout-UX.md`).
- **New Deviations:** **`0`** (`[VERIFY-44] = (A)` Option A-strict locked; `DEV-19` unused / Option B rejected).
- **`INFO` Closure Tracking:**
  - `INFO-L3b-3` (`PlcLadderView.*` mobile polish: NO-GLYPH boxes, VI-in-EN, toolbar truncation/scrollbars, `%I0.2` modal glyphs/chips) -> **CLOSED** (`P1` `2ea4628` + `P2` `997bc78`, verified at G5 on `Pixel 4a (5G)` API 34).
  - `INFO-L3b-2` (`AddInlineDelayEditor` silent invalid input) -> **CLOSED** (`P3` `e36a427`, verified at G5 on `Pixel 4a (5G)` API 34).
  - **Out-of-Scope Carve-Out (`POST-FEAT-006c`):** Separate PLC compiler/runtime/editor findings **`PLC-01..PLC-10`** (audited in `D:\APPS\PLC_PT_And_BlockLogic_Audit.md`, including Timer `PT` shorthand/comma-decimal parsing, `%M10.0` edge collision, bare-int `"5"` -> `5 ms`, missing `HasPendingDownload` cue, and `"Selected [--||--]"` in `UpdateSelectionStatusBar`) are deferred to `POST-FEAT-006c`.

---

## 10. Gates (`G1..G5`), Smoke Plan, Changelog & G4 Sign-Off

### 10.1. `[VERIFY-43..47]` Decision Summary

| ID | Decision | Decided By | Date | Notes |
|---|---|---|---|---|
| `[VERIFY-43]` | `(A)` w/ `C1`, `C3` | Layer 1 & Owner | `2026-12-25` | `CleanDisplayLabel` + `TextBox` `Inter` style + vector `AppIcon` |
| `[VERIFY-44]` | `(A)` Option A-strict LOCKED (`0` JSON edits, `0` new `DEV`) | Layer 1 & Owner | `2026-12-25` | `L1388` = `"+ " + Str.Plc.ToggleInstructions` (`"+ Instructions"` / `"+ Thư viện lệnh"`); `DEV-19` unused |
| `[VERIFY-45]` | `(A)` | Layer 1 & Owner | `2026-12-25` | 2-row responsive top bar `< 1150 dp`, compact `36 dp` bottom bar w/ `Hidden` scrollbar |
| `[VERIFY-46]` | `(A)` w/ `C2` | Layer 1 & Owner | `2026-12-25` | Ligature-free `"-| |-"`..`"-|N|-"`, `<WrapPanel>` chips, modal `MaxHeight` clamp |
| `[VERIFY-47]` | `(A)` | Layer 1 & Owner | `2026-12-25` | Include `INFO-L3b-2` as Batch `P3` (`+S81`, `0` JSON edits) |

### 10.2. `G5-smoke-lite` (Per Batch) & Full `G5` Plan
- **`G5-smoke-lite P1`:** On real Android (`Pixel 4a (5G)`, `0B301JECB11228`, API 34), load Preset #6 (`PRESET_PLC_3MOTORS_SEQ`) and open `PLC1` Ladder Editor in **both EN & VI** and **both Light & Dark**: (1) verify `0` NO-GLYPH boxes on `btnCollapse`, `tbTitle` (`→` in NW1), `editChip` (verify crisp white `Icon.Design` on `AccentPrimaryFillBrush` `#1D5FA8` Light `6.45:1` / `#245D99` Dark `6.77:1`), `BtnOpenBranch`, and `btnDup`; (2) verify runtime `TextSanitizer.CleanDisplayLabel` behavior on device property sheet labels (`Flip H`/`Flip V` arrows, `Rotate CW`/`CCW` no duplicate prefix, `WireHeader` `<->`) and `TextSanitizer.Clean` on `Str.Plc.AvOpenBranch`; (3) verify `0` Vietnamese text when UI = EN (including `"+ Instructions"` on a newly added empty network, `"Rename network..."` title watermark, and Timer/Counter pin watermarks); (4) tap into `tbTitle` and tap away without typing — verify Undo button stays disabled (`0` spurious Undo snapshot).
- **`G5-smoke-lite P2`:** On `Pixel 4a (5G)` in **landscape (`~851 dp`)** and **portrait (`~393 dp`)**: (1) verify `BtnDownload` displays `"Download"` cleanly with `0` clipping and `0` horizontal scrollbar on top toolbar; (2) verify bottom instruction toolbar pans smoothly by touch with `0` scrollbar chrome and uniform `36 dp` height; (3) open `%I0.2` contact editor modal — verify crisp `"-| |-"`..`"-|N|-"` glyphs, `"OL2_TRIP" (%I0.3)` wrapped cleanly without clipping, and `Save`/`Cancel` buttons fully reachable; (4) test long-press `PLC1` -> `Open PLC Tag Table` to verify `BtnTabTags` jump still opens Tab 1.
- **`G5-smoke-lite P3`:** On `Pixel 4a (5G)`, long-press `TON` (`TimerOnDelayComponent`) and `AH3` (`RotaryTimerAh3Component`), enter `"abc"` and tap `Apply` -> verify previous delay is retained, red inline hint & red border appear, typing clears the hint/border, and `"2,5"` applies `2.5s` cleanly.
- **Full `G5` Gate (Before Close):** Full interactive smoke test on PC Windows WPF + Android `Pixel 4a (5G)` (API 34) Debug & Release APK (`APP_CRASH_LINES = 0`), recording API 35+ hardware availability honestly.

### 10.3. Approval Gates (`G1..G5`)
- `[x] G1` (`2026-12-25`) — `[VERIFY-43..47]` and Constraints `C1..C6` locked.
- `[x] G2` (`2026-12-25`) — Source, `AppIcons.axaml` (`54` keys + `4` non-colliding), `Strings.en/vi.json` (`Str.Plc.ToggleInstructions` & `Str.Plc.CtxInlineEdit` verified), `AppIcon.FromResource`, `IsInlineGlyph`, `editChip` WCAG contrast (`6.45:1` Light / `2.37:1` Dark -> `6.77:1` fix), `S64` exact `[Fact]` name, and 7-file Allowlist verified.
- `[x] G3` (`2026-12-25`) — Baseline verified (`168/168` Passed, `S30 = S49 = 0 B`, `0` Error / `0` C# Warning, `2 XA0141`).
- `[x] G4` (`2026-12-25`) — `File Allowlist` locked & spec promoted `v1.0 IN_REVIEW -> v1.1 APPROVED` (Option A-strict locked on `L1388`, `0` JSON edits, `0` new `DEV`).
- `[x] G5` (`2026-12-25`) — Full device smoke passed (`D:\APPS\POST_FEAT006b_G5_Full_Report.md`): PC Windows WPF Debug build (`8.3s`, `0` Warning / `0` Error), Android Release Signed APK (`62.5s`, `43.94 MB`, `0` Error / `2 XA0141`) installed via `adb -s 0B301JECB11228 install -r` -> `Success` on `Pixel 4a (5G)` API 34 (`pidof com.ddnsoftware.wiringsim` = `27191`, `TRUE_APP_CRASH_LINES = 0`; Owner confirmed P1, P2, P3, and Release quick check `"Kiểm nhanh tốt"`). Known hardware limitation: API 35+ device (`25113PN0EG`) not connected (unverified). Spec promoted `v1.1 APPROVED -> v1.2 IMPLEMENTED`, and `00_PROJECT_INVARIANTS.md` ratcheted to `v1.11` (`173/173` + English-only policy `C4`).

> **G4 Sign-Off Block (`SIGNED — v1.1 APPROVED`):**
> "I approve Gate G4 for `specs/POST-FEAT-006b-PlcLadderView-Mobile-Polish.md` **`v1.1 APPROVED`**, locking the 3-batch File Allowlist (`P1 -> P2 -> P3`, 7 files, `0` Android, `0` WPF, `0` Core), confirming `L1388` resolution = **Option A-strict (`0` JSON edits, `0` new DEV, reuse `Str.Plc.ToggleInstructions`)**, Constraints `C1..C6`, and baseline ratchet `168 -> 173/173` (`S77..S81`)."
> — **Owner:** Đặng Đình Nam · **Layer 1 Reviewer:** Qwen Web · **Date:** `2026-12-25`

### 10.4. Changelog
- **`v1.2` (`2026-12-25`, `IMPLEMENTED`):** Closed `POST-FEAT-006b` after passing Gate `G5` (`D:\APPS\POST_FEAT006b_G5_Full_Report.md`). Completed 3 sequential batches (`168 -> 173/173` Passed, `S30 = S49 = 0 B`, `0` Core / `0` JSON / `0` Android / `0` WPF edits): Spec `v1.1` (`b87b4a8`), Batch `P1` (`2ea4628`, `7` files `+380/-68`, `170/170`, Evidence `13/13` `SHA256 = 16C881DDB1262C30DE328EC208F4015BB9DAA768AC00B7293BB995DA2E4EC8A3`), Batch `P2` (`997bc78`, `3` files `+282/-42`, `172/172`, Evidence `12/12` `SHA256 = 25F412F5D886895A5C9704F606DFFBBF58C9DAEAA2F82096AF41B4CEB1BBE40D`), Batch `P3` (`e36a427`, `2` files `+92/-3`, `173/173`, Evidence `10/10` `SHA256 = 54F5A2A7ACFF691FEB34500F9CDC416BE9261930CBE5A30E2586FAB675B975DB`). Closed `INFO-L3b-3` (`P1`+`P2`) and `INFO-L3b-2` (`P3`). Marked `[x] G5` (PC WPF Debug pass, Android Release `43.94 MB` on `Pixel 4a (5G)` API 34, `PID = 27191`, `TRUE_APP_CRASH_LINES = 0`, API 35+ hardware unverified). Carved out separate read-only audit findings `PLC-01..PLC-10` (incl. Timer `PT` bug & `"Selected [--||--]"`) to `POST-FEAT-006c`.
- **`v1.1` (`2026-12-25`, `APPROVED`):** Gate G4 signed by Owner (Đặng Đình Nam) and Layer 1 Reviewer (Qwen Web). Applied 4 approved edits: (1) synced §3 `BH-03` with §6.1 locking `L1388` to Option A-strict (`"+ " + LocalizationManager.Get("Str.Plc.ToggleInstructions")`, verified EN=`"Instructions"` / VI=`"Thư viện lệnh"`, `0` JSON edits, `0` new `DEV`, Option B/`DEV-19` rejected) and `editChip` `ToolTip.Tip` (`Str.Plc.CtxInlineEdit`); (2) tightened §5 `S77` to static/source-contract verification with runtime `CleanDisplayLabel` verification in `G5-smoke-lite P1`; (3) recorded verified P1/P2 pre-check contracts (`Str.Plc.ToggleInstructions`, `Str.Plc.CtxInlineEdit`, `AppIcon.FromResource` signature, `IsInlineGlyph`, exact `S64` `[Fact]` name, and `editChip` Dark-mode `2.37:1` contrast fix using `AccentPrimaryFillBrush` `6.77:1`); (4) added explicit symbol/`x:Name` target-location rule over reference line hints in §4.3 & Appendix D. Marked `[x] G2`, `[x] G3`, `[x] G4`.
- **`v1.0` (`2026-12-25`, `IN_REVIEW`):** Initial pure-English draft based on `D:\APPS\POST_FEAT006b_Survey_Step0.md` and read-only G2 verification (`AppIcons.axaml` 54 keys, `Strings.en/vi.json` 1096 keys / 45 actual unreferenced / 44 `S60` orphans, case-sensitive `S78` scan confirming `0` false positives, exact AXAML/CS line spans, and transparent G4 decision point for `L1388`).

---

## Appendix A — Bundled Font Glyph Coverage & Verified `AppIcons.axaml` Mapping

### A.1. Bundled TTF `cmap` Coverage (`WiringSim.Avalonia/Assets/Fonts/`)

| Code Point | Char | Inter (R/SB/B) | JetBrainsMono (R/B) | Current Usage | Resolution (`P1`) |
|---|---|---|---|---|---|
| `U+25B8` | `▸` | False/False/False | True/True | `PlcLadderView.axaml.cs:1154` (`btnCollapse`) | Replace with `Icon.ChevronRight` |
| `U+25BE` | `▾` | False/False/False | True/True | `PlcLadderView.axaml.cs:1154,2256` (`btnCollapse`, `editChip`) | Replace with `Icon.ChevronDown` / `Icon.Design` |
| `U+270E` | `✎` | False/False/False | False/False | `PlcLadderView.axaml.cs:2256` (`editChip`) | Replace with `Icon.Design` |
| `U+2442` | `⑂` | False/False/False | False/False | `PlcLadderView.axaml:225`, `Strings.*.json:1081` (`Str.Plc.AvOpenBranch`) | Replace with `Icon.OpenBranch` + `TextSanitizer.Clean(...)` |
| `U+29C9` | `⧉` | False/False/False | False/False | `PlcLadderView.axaml.cs:1234` (`btnDup`) | Replace with `Icon.Copy` + add `U+29C9` to `TextSanitizer.Clean` |
| `U+2192` | `→` | True/True/True | True/True | `PresetCircuitFactory.cs:659,431,502` in unstyled `tbTitle` (`TextBox`) | Add `TextBox` `Inter` style in `App.axaml` + `tbTitle.FontFamily = AppFonts.Inter` |
| `U+21C4` / `U+21C5` | `⇄` / `⇅` | False/False/False | False/False | `Strings.*.json` (`Str.Menu.FlipH/V`) | Strip in `TextSanitizer.Clean` & `CleanDisplayLabel` |
| `U+00BB` | `»` | True/True/True | True/True | `PlcLadderView.axaml:228`, `L1642`, `Strings.*.json:475,1082` | Keep intact (`S48`/`S63` lock) |
| `U+2298` / `U+25CF` | `⊘` / `●` | True/True/True | True/True | `PlcLadderView.axaml.cs:1866,2670` | Keep intact (both fonts support; `●` bypasses `TextSanitizer`) |

### A.2. Verified `AppIcons.axaml` Keys (`54` Existing + `4` New Non-Colliding)
- **Existing `54` keys verbatim:** `Icon.Menu`, `Icon.Close`, `Icon.Back`, `Icon.Library`, `Icon.Design`, `Icon.Play`, `Icon.Pause`, `Icon.Stop`, `Icon.Undo`, `Icon.Redo`, `Icon.Rotate`, `Icon.Trash`, `Icon.Check`, `Icon.Alert`, `Icon.Plus`, `Icon.Minus`, `Icon.Forward`, `Icon.Reverse`, `Icon.SectionFile`, `Icon.FileNew`, `Icon.FileOpen`, `Icon.FileSave`, `Icon.FileSaveAs`, `Icon.Presets`, `Icon.SectionWire`, `Icon.WireOrtho`, `Icon.WireCurved`, `Icon.WireColor`, `Icon.WireGauge`, `Icon.FitScreen`, `Icon.Reset`, `Icon.SectionTools`, `Icon.Schematic`, `Icon.PlcLadder`, `Icon.PlcTags`, `Icon.PlcDb`, `Icon.PlcIo`, `Icon.Compile`, `Icon.Download`, `Icon.Online`, `Icon.Unlink`, `Icon.SectionSystem`, `Icon.ThemeDark`, `Icon.ThemeLight`, `Icon.Language`, `Icon.Update`, `Icon.CheckCircle`, `Icon.CatPower`, `Icon.CatSwitch`, `Icon.CatRelay`, `Icon.CatSensor`, `Icon.CatMeter`, `Icon.CatLoad`, `Icon.CatPlc`.
- **Reused in `P1`:** `Icon.Design` (`editChip` at `PlcLadderView.axaml.cs:2256`).
- **New non-colliding keys added in `P1` (`4`):** `Icon.ChevronRight`, `Icon.ChevronDown`, `Icon.Copy`, `Icon.OpenBranch`.

---

## Appendix B — Complete `TextSanitizer` Caller Routing (`20` Call Sites Across `6` Files)

| File | Line(s) | Current Method | Post-`P1` Method | Reason |
|---|---|---|---|---|
| `WiringSim.Avalonia/Controls/AvaloniaWiringCanvas.cs` | `L1736, L2350, L2363, L2445` | `Clean` | `Clean` (unchanged) | Status messages, safe with `Clean` |
| `WiringSim.Avalonia/Controls/ComponentRenderer.cs` | `L616` | `Clean` | `Clean` (unchanged, **C1**) | 2D canvas labels keep `→`/`←`/`↔` in `Inter` |
| `WiringSim.Avalonia/Controls/SchematicRenderer.cs` | `L78` | `Clean` | `Clean` (unchanged, **C1**) | 2D schematic labels keep `→`/`←`/`↔` in `Inter` |
| `WiringSim.Avalonia/Helpers/AvaloniaPropertySheetBuilder.cs` | `L2174` (inside `SanitizeDisplayLabel`) | `Clean` + local arrow/CW logic | `CleanDisplayLabel` (via `SanitizeDisplayLabel` wrapper) | Centralizes arrow & CW/CCW dedup while preserving `S76` |
| `WiringSim.Avalonia/Views/MainView.axaml.cs` | `L585, L586, L592, L593, L868, L904, L940, L1113, L1169` | `Clean` | `Clean` (unchanged) | Fault/update/preset text |
| `WiringSim.Avalonia/Views/SchematicView.axaml.cs` | `L143, L185, L189, L362` | `Clean` | `Clean` (unchanged) | Netlist badges/descriptions |
| `WiringSim.Avalonia/Views/PlcLadderView.axaml.cs` *(new caller in `P1`)* | `L3350` (`Str.Plc.AvOpenBranch`) | *(none)* | `Clean` | Strips `⑂` (`U+2442`) with `0` JSON edits |

---

## Appendix C — Tripwire Preservation Map

| Test / Lock | File:Line | Exact Guard to Preserve |
|---|---|---|
| **`S40`** | `WiringSim.Tests/PlcDataBlockEditorTests.cs:713-786` | `BtnTabDataBlocks`, `TabDataBlocksPanel`, `DbEditorOverlay`, `DbFieldEditorOverlay`; single-line 4-edge `insets.Left/Top/Right/Bottom` in `ApplySafeAreaInsets`; `OnThemeChanged(`; `RefreshDbLiveValuesInPlace(`. |
| **`S41` / `S42`** | `WiringSim.Tests/PlcDataBlockEditorTests.cs:807-892` | `diagBtn.Click += (_, _) => JumpToDiagnostic(capturedDiag);`; `PlcDataBlockEditorService.EnumerateDbMemberSuggestions(`. |
| **`S47` / `S48` / `S49`** | `WiringSim.Tests/PlcBranchAndLayoutTests.cs:480-618` | `12 [Fact]` intact; `0` `RebuildNetworksUi(` in `UpdateDragClosePreview(`; `RenderStubNode(`, `CreateCloseBranchArrowVisual(`, `OpenBranchStub` in `OpenGraphNodeEditor(`, `»` in `PlcLadderView.axaml.cs`; `S49 = 0 B`. |
| **`S52` / `S53`** | `WiringSim.Tests/UiStabilizationTests.cs:337-445` | `BindPlc(` calls `ShowTab(0)`, `0` `RebuildNetworksUi()`/`RebuildTagsUi()`/`RebuildDataBlocksUi()`, sets `_tagsTabDirty = true` & `_dataBlocksTabDirty = true`; `OpenGraphNodeEditor` short-circuits `_editingGraphNode.Kind == cKind` before `SwitchContactKind(`. |
| **`S60` / `S63`** | `WiringSim.Tests/LocalizationTests.cs:66-131,477-529` | `Strings.en/vi.json` (`1096/1096` keys, `1098` lines, UTF-8 no BOM, `44` locked orphan keys / `45` actual unreferenced in non-test code including `Str.Plc.CloseBranch`), `4` immutable `Str.Plc.*` KEY/VALUE locks (`Str.Plc.OpenBranch` = `"Open Branch »"` / `"Mở nhánh »"`, `Str.Plc.CloseBranch`, `Str.Plc.ErrOpenBranchNoOutput`, `Str.Plc.ErrEmptyParallel`). |
| **`S64`** | `WiringSim.Tests/LocalizationTests.cs:134-185` | Exact attribute order `x:Name="TxtNewTagName" Width="135" Watermark="Tag name (e.g. TIME 1)"` (`L302`) and `x:Name="TxtNewTagComment" Width="150" Watermark="Comment..."` (`L313`); `RefreshLocalizedTexts()` lines; `SchematicView.axaml.cs` untouched (`ThemeManager.ThemeChanged -= RefreshTheme;`); `0` `isVi ?`. |
| **`S69` / `S72`** | `WiringSim.Tests/ThemeAndRendererTests.cs:318-490` | `GetPalette()` -> `ThemeTokenCatalog.GetLadderPalette(`; `0` legacy WCAG hex (`#2DD4BF`, `#FDE047`, `#FCA5A5`); `OnToggleThemeClick` -> `AppSettingsService.SaveThemePreference(`. |
| **`S76`** | `WiringSim.Tests/LayoutAndMobileUxTests.cs:321-401` | `private static string SanitizeDisplayLabel(` retained in `AvaloniaPropertySheetBuilder.cs`; `InvariantCulture`; `Replace(',', '.')`; `TouchButtonMinHeight = 42`; all `33` device cases; `0` banned hex; `0` `isVi ?`. |
| **`CrossPlatformSyncTests`** | `WiringSim.Tests/CrossPlatformSyncTests.cs:350-405` | All `11` required `x:Name`s (`BtnUndo`, `BtnRedo`, `BtnOpenBranch`, `BtnCloseBranch`, `BtnOpenBlockPicker`, `BtnDeleteSelection`, `BtnAddNetwork`, `BtnThemeToggle`, `QuickTagChipsHost`, `DynamicPinEditorsHost`, `ContactSwitchChipsHost`) & all `28` instruction `Tag`s in `PlcLadderView.axaml`. |
| **`BtnTabTags` Jump** | `WiringSim.Avalonia/Views/MainView.axaml.cs:677` | `x:Name="BtnTabTags"` preserved as a `Button` inside `PlcLadderView.axaml`. |

---

## Appendix D — Per-Batch Allowlist Summary & Verified Line Spans

> **Line-Number Hint Rule:** Line spans below are reference hints captured at `HEAD = 40d73d9` only; `P1`/`P2`/`P3` edits and audits MUST locate targets by exact symbol name / `x:Name` against current source.

| File | Total Lines | Key Verified Line Spans | Batches |
|---|---|---|---|
| `WiringSim.Avalonia/Services/TextSanitizer.cs` | `112` | `L13-103` (`Clean`), `L105-111` (`IsUnsupportedSymbol`) | `P1` |
| `WiringSim.Avalonia/App.axaml` | `115` | `L103-113` (`Application.Styles`: `TextBlock`, `Button`, + new `TextBox`) | `P1` |
| `WiringSim.Avalonia/Assets/AppIcons.axaml` | `74` | `L15` (`Icon.Design` reused), `L1-74` (`54` keys + `4` new) | `P1` |
| `WiringSim.Avalonia/Helpers/AvaloniaPropertySheetBuilder.cs` | `2357` | `L1404, L1459` (delay callers), `L2073-2120` (`AddInlineDelayEditor`), `L2169-2214` (`SanitizeDisplayLabel`) | `P1`, `P3` |
| `WiringSim.Avalonia/Views/PlcLadderView.axaml` | `745` | `L97-186` (`PlcHeaderBorder`, `L126` `BtnTabTags`, `L154` `BtnDownload`), `L212-294` (`BottomToolbarBorder`, `L224-228` Open/Close Br), `L302,313` (`S64` tag boxes), `L412-572` (`BlockPickerOverlay`, `NodeEditorOverlay`, `L528` `ContactSwitchChipsHost`, `L543-547` `QuickTag/ConstChipsHost`), `L575-738` (`Db*Overlay`) | `P1`, `P2` |
| `WiringSim.Avalonia/Views/PlcLadderView.axaml.cs` | `3381` | `L293-302` (`ApplySafeAreaInsets`), `L1152-1255` (`btnCollapse`, `tbTitle`, `btnDup`), `L1386-1408` (empty-net hint), `L2254-2265` (`editChip`), `L2722-2737` (`FormatInlineGlyph`), `L2807-2911` (`OpenGraphNodeEditor`), `L2941-3020` (`BuildQuickTagAndConstChips`, `AddChipButton`), `L3345-3380` (`RefreshLocalizedTexts`) | `P1`, `P2` |
| `WiringSim.Tests/LayoutAndMobileUxTests.cs` | `431` | `L321-401` (`S76`), append `S77..S81` | `P1`, `P2`, `P3` |
