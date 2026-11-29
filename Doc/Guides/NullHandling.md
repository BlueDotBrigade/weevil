# Null Handling

How Weevil keeps null where it belongs (#1278). It follows .NET 10's own practice.

## Two Tools, Two Jobs

| | Nullable annotations (`string` vs `string?`) | `ArgumentNullException.ThrowIfNull` |
|---|---|---|
| When | Compile time | Run time |
| Where | Every member | Members callable from outside the assembly: public and protected members of public types, and internal types' implementations of public interfaces or overrides of public members |
| Stops | Code that might pass null, before it builds | Null that arrives anyway: from a plugin without nullable, reflection or `null!` |

- **Nullable reference types are on in every project in Weevil.sln**, set once in `Directory.Build.props`, and their warnings are build errors. The research projects keep them as warnings; a few of them, and `Dep/TestHarnesses/FilterTiming`, turn nullable off.
- **Internal and private members have no run-time null checks**, unless a public interface or override exposes them: an internal `NavigationManager` that implements the public `INavigate` still checks its arguments, because `Engine.Navigate` hands it to outside callers. Elsewhere the compiler proves the callers can't pass null. A check that validates more than null, such as `ArgumentException.ThrowIfNullOrWhiteSpace(path)`, stays wherever it is, because it rejects empty and white-space input too.
- **Annotate what the code does.** A parameter that accepts null, or a member that returns it, gets `?`. Attributes such as `[NotNullWhen(true)]` and `[MemberNotNull]` tell the compiler what a method guarantees.
- **Avoid `!` in Src,** which silences a warning without fixing it. Each one there has a comment that says why. A test may use `!` right after an assertion that proves the value isn't null, which FluentAssertions 7 can't tell the compiler, and `null!` to pass null on purpose to a public member, to check that it rejects or accepts null.

## Run-Time Checks

.NET's exception types have the checks built in. Use them, not hand-written `if … throw`, which CA1510 and CA1512 report as build errors:

```csharp
ArgumentNullException.ThrowIfNull(engine);
ArgumentException.ThrowIfNullOrEmpty(path);
ArgumentOutOfRangeException.ThrowIfNegative(count);
ObjectDisposedException.ThrowIf(_isDisposed, this);
```

Each names the parameter by itself (`[CallerArgumentExpression]`), and tells the compiler the value is valid afterwards.

Text.Analyzers turns .NET's analyzers off in a project that references it, so Common, the only project that references it, sets `EnableNETAnalyzers` back to `true`.

## Helpers

Write a helper only for a check .NET lacks, and shape it like .NET's: a static `ThrowIf…` method on the type it checks, with `[CallerArgumentExpression]`, `[NotNull]` and `[DoesNotReturn]`.

Weevil doesn't use a guard library. The .NET Community Toolkit's `CommunityToolkit.Diagnostics` package, formerly `Microsoft.Toolkit.Diagnostics`, has a `Guard` class (`Guard.IsNotNull`, `Guard.IsInRange`, `Guard.HasSizeGreaterThan`). .NET 10 covers every check Weevil makes, and CA1510 and CA1512 ask for .NET's methods by name. Reconsider only if Weevil needs, in many places, checks .NET lacks.

## Plugins

Public signatures in Common, Core and the plugin interfaces carry nullable annotations. A plugin with nullable turned on sees warnings where it passes null to a member that doesn't accept it.
