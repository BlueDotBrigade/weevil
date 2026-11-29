# Multi-Threaded Code

> Notes from #1358, 2026-11-29. Add a section when another lesson about threads comes up.

## A Flag That One Thread Sets and Another Reads

### The Problem

When one thread changes a field and another thread reads it, the reader may never see the change. The compiler and the CPU are allowed to keep a copy of the field, for example in a register, because code running on one thread couldn't tell the difference.

This loop never ends in a Release build on .NET 10, even after another thread sets `_stop`:

```csharp
private bool _stop;

// Background thread
while (!_stop)
{
    count++;
}

// UI thread, later
_stop = true;
```

The JIT read `_stop` once, before the loop, and kept that copy.

### `volatile`

`volatile` tells the compiler and the CPU: read this field from memory every time, and write it to memory at once. With it, the loop above stops as soon as `_stop` is set.

```csharp
private volatile bool _stop;
```

`FileBrowserModel` uses one. The Open As dialog sets `_isClosed` when it closes, and a background thread that looks for the recent folders checks it before each folder:

```csharp
private volatile bool _isClosed;

public void Dispose() => _isClosed = true;      // UI thread

foreach (var text in saved)                     // background thread
{
    if (_isClosed)
    {
        break;
    }

    ...
}
```

### When to Use It

Use `volatile` for a single simple field, such as a `bool`, an `int` or a reference, when:
- one thread writes it, and other threads only read it;
- each read stands alone: nothing is decided from two reads, or from a read followed by a write.

Don't use it when:
- a change must be read and written in one step, such as `count++`, or "set it if no one else has". `volatile` doesn't make that atomic, so two threads can still both win.
- several fields must change together.
- a thread must wait until the flag is set. Polling a flag in a loop wastes a CPU.

C# doesn't allow `volatile` on a `long` or a `double`. Use `Volatile.Read` and `Volatile.Write`, or `Interlocked`, instead.

### Practical Alternatives

| Need | Use |
|---|---|
| The same guarantee, for one read or write, or on any field | `Volatile.Read(ref _field)` and `Volatile.Write(ref _field, value)` |
| Read and change in one step | `Interlocked.Increment`, `Interlocked.Exchange`, `Interlocked.CompareExchange` |
| Several fields together, or any "check, then act" | `lock`: the simplest correct choice when in doubt |
| "Stop", passed to methods that take a token, such as `Task.Run` or Core's methods | `CancellationToken`, from a `CancellationTokenSource` that is disposed afterwards |
| A thread waits for the signal, rather than checking now and then | `TaskCompletionSource`, `SemaphoreSlim` or `ManualResetEventSlim` |

`FileBrowserModel` used a `CancellationTokenSource` as its flag, but never passed its token to any method. A `volatile bool` does the same job and has nothing to dispose.

## A Disposed `CancellationTokenSource` Refuses Its Token

Once a `CancellationTokenSource` is disposed:
- its `Token` property and its `Cancel()` method throw `ObjectDisposedException`;
- a token read **before** it was disposed still works: `IsCancellationRequested`, `ThrowIfCancellationRequested()` and `Register()` don't throw;
- the source's own `IsCancellationRequested` still works.

So read the token once, while the source is alive, and dispose the source only when nothing can call `Cancel()` any more. `BusyState.Operation` reads its token in its constructor, and disposes its source once the operation has ended and is no longer current.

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
