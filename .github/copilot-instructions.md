# Weevil: AI Agent Instructions

## Repository Identity

Weevil is a .NET 10 log analysis platform.

- Primary UI is a WPF desktop application (`BlueDotBrigade.Weevil.Gui`).
- The repository includes core libraries, a CLI tool, PowerShell modules, plugins, and a WiX installer.
- Log file operations are always non-destructive; the original file is never modified.
- Persisted state is stored in XML sidecar files. A `.idx` cache of the line index and record table is also saved beside the log, and is always safe to delete ([OpeningALog.md](../Doc/Design/OpeningALog.md)).

## Directory Structure
```
Src/BlueDotBrigade.Weevil.Core        # Core log parsing, filtering, and analysis logic
Src/BlueDotBrigade.Weevil.Common      # Shared infrastructure used across projects
Src/BlueDotBrigade.Weevil.Gui         # WPF desktop application
Src/BlueDotBrigade.Weevil.Cli         # Command-line interface
Src/BlueDotBrigade.Weevil.PowerShell  # PowerShell tooling
Src/BlueDotBrigade.Weevil.Plugins     # Plugin infrastructure
Src/BlueDotBrigade.Weevil.Installer   # WiX installer
Src/BlueDotBrigade.Weevil.TestTools   # Shared test helpers and utilities
Src/BlueDotBrigade.Weevil.Windows     # Windows-specific platform abstractions
Src/BlueDotBrigade.Weevil.Windows.Dialogs  # The generic Open As dialog; references nothing but WPF
Tst/                                  # Unit tests, feature tests, and functional tests
Doc/                                  # Supporting documentation; Doc/README.md says what goes where
Dep/Scripts                           # Developer scripts, such as setting up a developer's computer
Dep/TestHarnesses                     # Console programs that measure Weevil's RAM and speed, outside Weevil.sln
```
## Architectural Rules

- Prefer small, targeted changes. Avoid broad refactors unless explicitly required.
- Do not introduce unnecessary abstractions or expand method semantics beyond what is needed.
- Preserve existing filter semantics; changes to filter logic require explicit approval.
- Maintain XML sidecar compatibility; do not change serialization formats without a migration plan.
- Avoid introducing tight coupling between the core library and plugins.
- Never modify the original log file; all operations must remain non-destructive.
- Preserve UI responsiveness; do not block the UI thread.
- Maintain existing WPF data-binding patterns.
- GUI ViewModels (`BlueDotBrigade.Weevil.Gui`) use the **Metalama.Patterns.Observability** aspect-oriented framework to implement `INotifyPropertyChanged`. Classes decorated with `[Observable]` (e.g. `FilterViewModel`, `MainWindowViewModel`, `StatusBarViewModel`) get `PropertyChanged` woven in at build time for plain auto-properties — do **not** add manual `OnPropertyChanged` calls or backing fields. Use `[NotObservable]` to opt out a specific member. **Caveat:** Metalama suppresses `PropertyChanged` when the new value equals the current; if a binding must refresh on every assignment (even to the same value), the auto-property approach is insufficient and a manual property is required. A ViewModel whose values live elsewhere, where Metalama can't see them change, also raises `PropertyChanged` itself: `RowViewModel` reads its pin and comment from Core's store ([RecordGrid.md](../Doc/Design/RecordGrid.md)).
- The majority of business logic must reside in `Core` so the application can run headless. Weevil's UI layer is interchangeable — it could be a WPF application, CLI, PowerShell module, or a test framework like Reqnroll.
  - The WPF application is a thin layer over `Core`. Logic that the CLI, PowerShell or a test would also need belongs in `Core`, for example flagging records or putting a comment on the selected records.
  - A ViewModel may hold logic that exists only to make the screen work, for example reading the clipboard, showing a message, editing the filter box or building rows. Keep that logic out of `Core`.
  - Every UI is a facade: a feature the WPF application offers should also be reachable from the CLI, PowerShell or a test, through `Core`.
- Keep WPF out of every project but the WPF ones: `BlueDotBrigade.Weevil.Gui`, `BlueDotBrigade.Weevil.Windows`, `BlueDotBrigade.Weevil.Windows.Dialogs` and their tests. `Core`, `Common`, the CLI, PowerShell, `TestTools` and a plugin's `IPlugin` assembly target `net10.0` without WPF, because:
  - many environments that build, test and run Weevil can't run WPF, such as Claude Code's cloud sessions, GitHub Codespaces and Linux CI runners;
  - every feature must be callable from the CLI, PowerShell and the WPF application alike.
- `BlueDotBrigade.Weevil.Windows.Dialogs` is a generic control that other Blue Dot Brigade applications will share (#1157, #1333). It references nothing but WPF: no Weevil project, no MaterialDesign, no Metalama. Its change notification is written by hand, and it reports what it would log through its host. Weevil's own options and plugin interfaces for it belong in `BlueDotBrigade.Weevil.Windows` or the GUI.
- A plugin's WPF parts, such as its own options in the Open As dialog (`IOpenAsOptionsProvider`, #1216), go in a separate assembly in `Plugins\Wpf`, which only the WPF application loads. `Core` loads only the assemblies directly in `Plugins`, and skips one that fails to load. See `Src/BlueDotBrigade.Weevil.Plugins/ReadMe.md`.
- Apply the DRY (Don't Repeat Yourself) principle to code, configuration, and documentation. Avoid duplicating logic, data, or rules across multiple locations.
- Prefer simplifying repository configuration so all .csproj files are configured consistently when feasible (avoid special-case project settings unless required).
- When reorganizing Weevil build outputs, preserve a debugging workflow where both the GUI and CLI run against the latest built assemblies and include plugins from `WEEVIL_PLUGINS_PATH` in Visual Studio 2026, whether or not the debugger is attached.
- **Simplify developer setup**: Automate setup processes to ensure contributors can easily get started without needing extensive documentation. This is crucial as contributors may skip documentation.

## Design Principles

Favor simple, clear designs. Apply established principles and patterns only when they meaningfully improve the structure of the code:

- Low coupling / high cohesion
- SOLID design principles
- .NET flavour of the Gang of Four design patterns
- MVVM best practices (for GUI code)

These concepts should **not** be applied if they will make the source code unnecessarily complicated.

## Build and Test Commands

CI builds and tests using .NET 10, Debug configuration, x64 platform on Windows.
```
dotnet restore Weevil.sln

dotnet build Weevil.sln --configuration Debug -p:Platform=x64 --no-restore

dotnet test Weevil.sln --configuration Debug -p:Platform=x64 --no-build
```
> **Note:** The GUI project contains post-build scripts and must be built on Windows. All projects using `InternalsVisibleTo` restrict it to DEBUG builds, so CI always uses `--configuration Debug`. If the build fails in this workspace, likely cause is a running Weevil instance; close any running Weevil instances before attempting a build.

## Testing Expectations

- A fix for a filed bug must include a regression test that names the bug; see `.github/instructions/tests.instructions.md`.
- Prefer behavior-oriented tests over implementation-specific assertions.
- Scenario-based tests use the Reqnroll framework (BDD style).
- Unit tests use the MSTest framework.
- Place the bulk of feature tests in `Tst/BlueDotBrigade.Weevil.Core-FeatureTests`.
- Add GUI feature tests only for genuine end-user journeys or UI-specific behavior.
- Test method naming convention: `GivenCondition_WhenAction_ThenExpectedResult`.
- For test code in Tst projects, use `BlueDotBrigade.Weevil.TestTools.Data.R` to create fake records to keep tests readable, and prefer `FluentAssertions` over `MSTest Assert` where equivalent assertions exist.
- In Tst projects, unit test class names must use the `{ClassUnderTest}Tests` convention, and the .cs file name must match the test class name exactly.

## Global Coding Conventions

- **SonarCloud findings:** follow [SonarCloud.md](../Doc/Guides/SonarCloud.md), which sets the goal and says where a finding that won't be fixed is recorded.
- Follow Microsoft .NET Framework Design Guidelines for naming.
- Methods use verb or verb-phrase names. Properties use noun or adjective names.
- Interfaces are prefixed with `I` and describe a capability or contract.
- Math calculators round computed values to 3 decimal places using `System.Math.Round(..., 3)`.
- In namespaces named `Math` (e.g., `BlueDotBrigade.Weevil.Math`), use fully qualified `System.Math.*` calls to avoid collision with the namespace name.
- Documentation and code comments must be clear and concise. Avoid visual noise that obscures intent.
- **Namespace alignment**: Place new classes in the same namespace you would expect to find them in the .NET Core library. For example: diagnostic and telemetry types belong in `BlueDotBrigade.Weevil.Diagnostics` (mirrors `System.Diagnostics`); SQL client implementation types belong in `BlueDotBrigade.Weevil.Data.SqlClient` (mirrors `Microsoft.Data.SqlClient`). This convention makes the codebase easier to navigate for developers already familiar with .NET Core.
- A fix that clears an analyzer rule's last warning (#1260) also makes the rule an error: `dotnet_diagnostic.<Id>.severity = error` in `.editorconfig`, and no entry in `Weevil.ruleset` that turns it off, so the build refuses a new violation, as for IDE0008 (#1270) and IDE0009 (#1272). See [NamingRulesInBuild.md](../Doc/LessonsLearned/NamingRulesInBuild.md).
- **.NET first:** before writing a helper, use what .NET 10 provides, such as `ArgumentNullException.ThrowIfNull`, `ArgumentException.ThrowIfNullOrEmpty`, `ArgumentOutOfRangeException.ThrowIfNegative` or `ObjectDisposedException.ThrowIf`. Add no library, such as a guard library, for what .NET already does ([NullHandling.md](../Doc/Guides/NullHandling.md)).
- **A helper looks like .NET:** a helper .NET can't replace follows .NET's own patterns. For example, a guard is a static `ThrowIf…` method on the type it checks; it takes the parameter's name from `[CallerArgumentExpression]` and keeps null analysis working with `[NotNull]` and `[DoesNotReturn]`.
- **Nullable reference types are on in every project in Weevil.sln** (`Directory.Build.props`), and their warnings are build errors. Annotate what the code does: `?` where null is accepted or returned.
- **Avoid the `!` operator in Src;** each one there has a comment that says why. A test may use `!` right after an assertion that proves the value isn't null, which FluentAssertions 7 can't tell the compiler, and `null!` to pass null on purpose to a public member, to check that it rejects or accepts null.
- **Check arguments for null at run time only in members callable from outside the assembly:** public and protected members of public types, including an internal type's implementation of a public interface or override of a public member, which outside callers reach too. A check that validates more than null, such as `ArgumentException.ThrowIfNullOrWhiteSpace` on a path, stays wherever it is, because it rejects empty and white-space input too.

## Documentation Conventions

- Use **user stories** to capture feature requests.
- Use **EARS syntax** to capture formalized requirements.
- Use **Gherkin scenarios** to capture test specifications.
- For documentation aimed at Weevil users (e.g. Help), prefer clear and concise explanations in plain English for engineers who may be new to the product.
- `Doc/Design/` describes the current implementation. `Doc/Research/` and `Doc/Plans/` are dated records that may be out of date; do not treat them as instructions.
- Save implementation plans in `Doc/Plans/`, named `<IssueNumber>-<ShortName>.md`, starting with the status note defined in `Doc/README.md`. Keep the status current.
- Before acting on a plan, read its status note. Do not start, resume or re-implement a plan unless the user asks you to in the current conversation.
- When you find behaviour that was not obvious and is worth remembering, suggest a note for `Doc/LessonsLearned/`.

## Development Workflow

1. Write a high-level plan.
2. Break the plan into user stories.
3. Implement one user story at a time: create its GitHub issue first, then implement it. Commits reference the issue (see below).
4. Write formal requirements once an epic is complete: every user story is implemented, the user and you are satisfied with the result, and all automated tests pass. Write each requirement in EARS syntax as a GitHub issue that references the user stories it formalizes.

## Reviewing Changes

This rule is for the agent that makes a change, whether GitHub Copilot, Codex or Claude Code. An agent asked to review a pull request is its reviewer, and the rest of this rule does not apply to it.

- When you make a non-trivial change, have at least two agents review it before you open its pull request:
  - a **reviewer** looks for defects, broken rules and missing tests;
  - a **sceptic** tries to disprove each finding. When the reviewer finds nothing, the sceptic tries to show what it missed.
- Each starts with a fresh context, so neither inherits your reasoning. If you cannot start other agents, run each role as a separate pass that judges only the diff, not your earlier reasoning.
- Fix what survives the sceptic, and say in the pull request what the review found.
- A trivial change, such as a typo, a comment or a formatting fix, needs no review agents.

## GitHub Issues and Pull Requests

- An epic (label `epic`) groups related work. User stories, tasks and bugs are its sub-issues. A user story may also stand alone, without an epic.
- Name a branch after its issue: `BugFix/<IssueNumber>-<ShortName>` for a bug, `Feature/<IssueNumber>-<ShortName>` for anything else. Keep the capitals: Windows ignores case in branch names, so `feature/` and `Feature/` would clash.
- Start each commit message with its kind and end it with the issue number, for example `Fix : <What changed>. #<IssueNumber>`:
  - `New :` adds a feature or behaviour.
  - `Fix :` fixes a bug.
  - `Doc :` mostly improves documentation: a `.md` file or comments in source code.
  - `Refactor :` neither fixes a bug nor adds behaviour. It improves the code, or prepares for an upcoming change.
- Link a pull request to the user story, task or bug it delivers, never to an epic or a milestone: put `Closes #<number>` in the description.
- Milestones group issues by release. Assign issues to a milestone, not pull requests.

## Do Not Modify

- `.github/agents/` — contains agent-specific instructions; do not read or modify.
- Original log files opened by the application.
- Generated WiX installer artifacts.

## About These Instructions

- GitHub Copilot, Codex and Claude Code share these instructions. Edit this file and the files in `.github/instructions/`; never put instructions in a `CLAUDE.md` or `AGENTS.md` file, which only point to them.
- Each file in `.github/instructions/` needs a `CLAUDE.md` that imports it, in the folder its `applyTo` covers, so Claude Code reads it too. See `Doc/LessonsLearned/AiAgentInstructionFiles.md`.
