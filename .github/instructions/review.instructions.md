---
applyTo: "**"
excludeAgent: "coding-agent"
---

# Review Instructions

## Purpose

These instructions guide Copilot during pull request reviews. Every review should help maintain correctness, performance, and safety across the Weevil codebase.

## Behavioral Correctness

- Flag any change that expands the semantics of an existing method beyond its original contract.
- Flag changes to filter or selection logic that could affect which records are displayed to the user.
- Flag changes to the `CoreEngine` composition or manager interactions that could alter observable behavior.
- Confirm that pinned and bookmarked record override logic is preserved when filter changes are present.
- Confirm that the `IRecord` contract and `Record` immutability are not weakened.

## UI Responsiveness

- Flag any code placed on the UI thread that performs I/O, filtering, or other long-running operations.
- Confirm that background operations marshal results back to the UI thread through `IUiDispatcher`, as `gui.instructions.md` describes.
- Flag removal or bypass of the `UiResponsivenessMonitor`.

## Regression Tests

- Flag a fix for a filed bug that does not include a regression test.
- Confirm that the regression test would have caught the original defect, and that it names the bug: `[WorkItem(N)]` or `@Bug:N`.
- Flag tests that repeat a behaviour already tested at another level, or that test implementation details.
- Flag feature additions that have no accompanying tests.
- Confirm that test method names follow the `GivenCondition_WhenAction_ThenExpectedResult` pattern.

## Plugin Coupling

- Flag any new direct dependency introduced from `BlueDotBrigade.Weevil.Core` or `BlueDotBrigade.Weevil.Common` toward `BlueDotBrigade.Weevil.Plugins`.
- Confirm that extensibility points use `ICoreExtension` or `IPlugin` interfaces.

## Running Headless

- Flag a new WPF or Windows-only dependency in `Core`, `Common`, the CLI, PowerShell, `TestTools`, or a plugin's `IPlugin` assembly. Only `BlueDotBrigade.Weevil.Gui`, `BlueDotBrigade.Weevil.Windows`, `BlueDotBrigade.Weevil.Windows.Dialogs` and their tests may use WPF.
- Flag a reference from `BlueDotBrigade.Weevil.Windows.Dialogs` to a Weevil project, MaterialDesign or Metalama: the generic Open As dialog knows nothing about Weevil (#1333).
- Flag a feature added only to the WPF application whose logic the CLI, PowerShell or a test would also need: it belongs in `Core`.

## XML Sidecar Compatibility

- Flag any change to sidecar serialization classes that removes or renames persisted properties without a migration strategy.
- Confirm that existing sidecar versions can still be deserialized after the change.

## Log File Safety

- Flag any code path that opens the source log file for writing.
- Confirm that all operations on the log file remain non-destructive.

## Performance

- Flag changes that introduce multiple full enumeration passes over large record collections in the hot path.
- Flag unnecessary per-record allocations in filtering or parsing logic.

## Math Namespace

- Flag any use of unqualified `Math.*` calls inside the `BlueDotBrigade.Weevil.Math` namespace; they must use `System.Math.*`.
- Confirm that statistics calculators round results to 3 decimal places using `System.Math.Round(value, 3)`.
- Confirm that `Calculate()` returns `null` when the input collection is empty.

## Security

- Flag any change that logs record content at a severity level above Debug.
- Flag hard-coded credentials, connection strings, or secrets of any kind.

## Code Quality

- Flag broad refactors when the issue only requires a narrow fix.
- Flag new abstractions or base classes introduced without a clear need.
- Flag loosened access modifiers (`internal` → `public`) made solely to support test access; tests should use `InternalsVisibleTo` in Debug builds instead.
- Flag an analyzer rule that `.editorconfig` makes an error being lowered, turned off in `Weevil.ruleset`, or suppressed in code without a reason (#1270, #1272). `Doc/Research/.editorconfig` keeps them warnings on purpose, for the research projects.
- Flag over-application of design patterns (SOLID, Gang of Four, MVVM) where the added abstraction provides no clear benefit and makes the code unnecessarily complicated.
- Flag a helper or library that duplicates an API .NET 10 provides, such as a `Guard.ThrowIfNull` in place of `ArgumentNullException.ThrowIfNull`.
- Flag a run-time null check in an internal or private member that no public interface or override exposes, which nullable reference types already cover; a missing check in a member that one does expose; and a `!` in Src without a comment that gives the reason. A check that validates more than null, such as `ThrowIfNullOrWhiteSpace`, stays in any member.

## Documentation Conventions

- Flag feature requests that are not captured as user stories.
- Flag formalized requirements that do not use EARS syntax.
- Flag test specifications that are not written as Gherkin scenarios.
