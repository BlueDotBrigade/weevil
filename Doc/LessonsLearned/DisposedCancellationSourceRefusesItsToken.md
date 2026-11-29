# A Disposed CancellationTokenSource Refuses Its Token

> Notes from #1358, 2026-11-29.

## Symptom

Once a `CancellationTokenSource` is disposed, reading its `Token` throws `ObjectDisposedException`, so disposing the source can break code that asks for the token later.

## Cause

Once a source is disposed:
- its `Token` property and its `Cancel()` method throw `ObjectDisposedException`;
- its own `IsCancellationRequested` still works.

A token read **before** the source was disposed still works as usual: `IsCancellationRequested`, `ThrowIfCancellationRequested()`, `Register()`, `CreateLinkedTokenSource()`, `Task.Delay` and `SemaphoreSlim.Wait` never throw `ObjectDisposedException`. If the source was cancelled before it was disposed, `ThrowIfCancellationRequested()` still throws `OperationCanceledException`, as it should. Only the token's `WaitHandle` throws `ObjectDisposedException`.

## Fix

Read the token once, while the source is alive, and dispose the source only when nothing can call `Cancel()` any more. `BusyState.Operation` reads its token in its constructor, and disposes its source once the operation has ended and is no longer current.

```csharp
internal Operation(...)
{
    this.CancellationToken = _cancellation.Token;    // still readable after the end
}

internal void Complete()                              // the operation has ended
{
    _cancellation.Dispose();
    _ended.TrySetResult();
}
```
