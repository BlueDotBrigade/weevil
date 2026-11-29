namespace BlueDotBrigade.Weevil
{
	using System;
	using System.Collections.Generic;
	using System.Diagnostics;
	using System.Diagnostics.CodeAnalysis;
	using System.IO;
	using System.Runtime.CompilerServices;
	using System.Threading;
	using Analysis;
	using Data;
	using Filter;
	using Filter.Expressions;
	using Navigation;
	using Reports;

	[DebuggerDisplay("InstanceId={_coreEngine.InstanceId}, Records={_coreEngine.Count}, Context={_coreEngine.Context.ToString()}")]
	public class Engine : IEngine
	{
		public static readonly IEngine Surrogate;

		private CoreEngine _coreEngine;

		// Keeps another Weevil from opening the log, until disposed (#1254): null when none could be created, and for the Surrogate.
		private IO.LogLock? _lock;

		internal Engine(CoreEngine coreEngine, IO.LogLock? logLock)
		{
			_coreEngine = coreEngine;
			_lock = logLock;
			SubscribeTo(_coreEngine);
		}

		/// <inheritdoc />
		public event EventHandler<ResultsChangedEventArgs>? FilterResultsChanged;

		/// <inheritdoc />
		public event EventHandler<HistoryChangedEventArgs>? FilterHistoryChanged;

		[SuppressMessage("Performance", "CA1810:Initialize reference type static fields inline", Justification = "Method required to build complex instance.")]
		static Engine()
		{
			var filePath = CreateEmptyLog(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify));

			// Without a lock: every instance of Weevil shows the same empty file.
			Surrogate = new Engine(new CoreEngine.CoreEngineBuilder(filePath).Build(), logLock: null);
		}


		/// <summary>
		/// Creates the empty log that <see cref="Surrogate"/> shows, unless it is already there, and returns its path.
		/// </summary>
		/// <remarks>
		/// It goes in Weevil's folder in the user's local application data. On Linux, .NET finds that folder in XDG_DATA_HOME, or else in ~/.local/share; on macOS, in ~/Library/Application Support.
		/// When that folder can't be used, for example in a container with no home folder, where .NET answers /.local/share, it goes in a new folder in temp, one per run.
		/// Never in a fixed folder in temp, which on Linux and macOS every user shares: another user could create it first, with their own EmptyFile.log in it (#1360).
		/// </remarks>
		/// <param name="localAppData">The user's local application data folder, or empty when .NET found none.</param>
		internal static string CreateEmptyLog(string localAppData)
		{
			if (!string.IsNullOrEmpty(localAppData))
			{
				try
				{
					return CreateEmptyLogIn(Path.Combine(localAppData, "Weevil"));
				}
				catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
				{
					Diagnostics.Log.Default.Write(Diagnostics.LogSeverityType.Warning, exception, $"The empty log can't be created in the user's folder. Folder={localAppData}");
				}
			}

			// A random name, and on Linux and macOS only its owner can use it.
			var filePath = CreateEmptyLogIn(Directory.CreateTempSubdirectory("Weevil.").FullName);

			Diagnostics.Log.Default.Write(Diagnostics.LogSeverityType.Warning, $"The empty log was created in a new folder in temp. Path={filePath}");

			return filePath;
		}

		private static string CreateEmptyLogIn(string directoryPath)
		{
			Directory.CreateDirectory(directoryPath);

			var filePath = Path.Combine(directoryPath, "EmptyFile.log");

			if (!File.Exists(filePath))
			{
				File.WriteAllText(filePath, string.Empty);
			}

			// Opened once here, so one that can't be read, such as one left by an earlier run as root, falls back to temp too.
			using (File.OpenRead(filePath))
			{
			}

			return filePath;
		}

		public static bool IsRealInstance(IEngine instance)
		{
			var isSurrogate = instance?.Equals(Surrogate) ?? false;

			return !isSurrogate;
		}

		public IRecord this[int index] => _coreEngine[index];

		public RecordList Records => _coreEngine.Records;

		public LogFileMetrics Metrics => _coreEngine.Metrics;

		public IFilter Filter => _coreEngine.Filter;

		public INavigate Navigate => _coreEngine.Navigate;

		public ISelect Selector => _coreEngine.Selector;

		public IAnalyze Analyzer => _coreEngine.Analyzer;

		public IRegionManager Regions => _coreEngine.Regions;

		public IBookmarkManager Bookmarks => _coreEngine.Bookmarks;

		public IAnnotations Annotations => _coreEngine.Session.Annotations;

		public IRecordState RecordState => _coreEngine.RecordState;

		/// <inheritdoc />
		public IO.StorageMode StorageMode => _coreEngine.StorageMode;

		/// <inheritdoc />
		public IO.LogPart Part => _coreEngine.Part;

		public int Count => _coreEngine.Count;

		public ContextDictionary Context => _coreEngine.Context;

		public string SourceFileRemarks
		{
			get
			{
				return _coreEngine.SourceFileRemarks;
			}
			set
			{
				_coreEngine.SourceFileRemarks = value;
			}
		}

		public string SourceFilePath => Engine.IsRealInstance(this)
			? _coreEngine.SourceFilePath
			: string.Empty;

		public string SourceDirectory => Engine.IsRealInstance(this)
			? _coreEngine.SourceDirectory
			: string.Empty;

		/// <summary>
		/// The file read, which <see cref="SourceFilePath"/> names as the analyst knows it (#1312).
		/// </summary>
		internal string FilePath => _coreEngine.FilePath;

		public bool HasBeenCleared => _coreEngine.HasBeenCleared;

		public void Save()
		{
			_coreEngine.Save();
		}

		public void Save(bool deleteSidecarBackup)
		{
			_coreEngine.Save(deleteSidecarBackup);
		}

		public static IEngineBuilder UsingPath(string sourceFilePath)
		{
			return new EngineBuilder(sourceFilePath);
		}

		public static IEngineBuilder UsingPath(string sourceFilePath, int startAtLineNumber)
		{
			return new EngineBuilder(sourceFilePath, startAtLineNumber);
		}

		/// <summary>
		/// Throws when another instance of Weevil, or another engine in this one, has the log open (#1254), so a caller can check before work an open would waste,
		/// such as extracting a log from a zip.
		/// </summary>
		/// <remarks>
		/// It changes nothing, and opening the log checks again. A lock left by a Weevil that crashed is not a refusal.
		/// </remarks>
		/// <param name="sourceFilePath">The file that would be opened: for a log in a zip, the path it is extracted to.</param>
		/// <exception cref="IO.LogInUseException">The log is open. The message names who has it.</exception>
		public static void ThrowIfInUse(string sourceFilePath)
		{
			IO.LogLock.ThrowIfHeld(sourceFilePath);
		}

		/// <summary>
		/// Releases the log's lock, so another instance of Weevil can open it (#1254). Nothing else changes: save first.
		/// </summary>
		public void Dispose()
		{
			Interlocked.Exchange(ref _lock, null)?.Dispose();
		}

		/// <summary>
		/// Returns <see langword="true"/> when this engine holds the lock of the log at <paramref name="filePath"/>.
		/// </summary>
		internal bool IsLocking(string filePath)
		{
			return Volatile.Read(ref _lock)?.IsFor(filePath) == true;
		}

		/// <summary>
		/// Hands this engine's lock to the engine that replaces it, when both read <paramref name="filePath"/>: otherwise <see langword="null"/>.
		/// </summary>
		internal IO.LogLock? TakeLock(string filePath)
		{
			IO.LogLock? logLock = Volatile.Read(ref _lock);

			return logLock?.IsFor(filePath) == true && Interlocked.CompareExchange(ref _lock, null, logLock) == logLock
				? logLock
				: null;
		}

		/// <summary>
		/// Estimates the memory the log needs when opened in <see cref="IO.StorageMode.Ram"/>, so a caller can suggest RAM or Disk before opening it (#1028).
		/// </summary>
		/// <remarks>
		/// The log's size plus 34 bytes per record, counting lines, which are never fewer than records. The line count comes from the saved line index when there is one,
		/// otherwise from the log's first megabyte, so the estimate can err either way.
		/// It reads at most the index's header and 1 MB of the log, so call it off the UI thread: on a network drive that takes a noticeable moment.
		/// It covers the log's content and records, not the application, nor a log that is already open.
		/// </remarks>
		/// <param name="sourceFilePath">The log to estimate.</param>
		/// <exception cref="FileNotFoundException">The log does not exist.</exception>
		/// <exception cref="IOException">The log cannot be read.</exception>
		/// <exception cref="UnauthorizedAccessException">The log cannot be read.</exception>
		public static IO.StorageUnit EstimateMemory(string sourceFilePath)
		{
			return IO.MemoryEstimator.Estimate(sourceFilePath);
		}

		/// <summary>
		/// Estimates the memory a log of <paramref name="logSize"/> needs when opened in <see cref="IO.StorageMode.Ram"/>, from its size alone,
		/// for a log that can't be read yet, such as one in a zip, or one a cloud service keeps online only (#1209).
		/// </summary>
		/// <remarks>
		/// The size plus 34 bytes per record, assuming lines of 100 bytes. Most logs' lines are longer, so the estimate errs high, towards Disk. It reads nothing.
		/// </remarks>
		public static IO.StorageUnit EstimateMemory(IO.StorageUnit logSize)
		{
			return IO.MemoryEstimator.Estimate(logSize);
		}

		/// <summary>
		/// Lists the parts of a log that can be opened on their own, from its sidecar, so a caller can offer them before the log opens (#1212, #1213).
		/// </summary>
		/// <remarks>
		/// The log's level-1 sections, in the order of its table of contents, then its named regions. Each section runs from its line to the line before
		/// the next level-1 section, or to the end of the log, so it holds the sections nested in it. Open one with
		/// <see cref="IEngineBuilder.UsingSection"/> or <see cref="IEngineBuilder.UsingRegion"/>.
		/// It reads only the sidecar, <c>&lt;log&gt;.xml</c>, so the log need not be there. A log without a sidecar has none.
		/// Call it off the UI thread: the sidecar may be on a network drive.
		/// </remarks>
		/// <param name="sourceFilePath">The log, beside which its sidecar is read.</param>
		/// <exception cref="NotSupportedException">The sidecar is not compatible with this version of Weevil.</exception>
		public static IReadOnlyList<IO.LogPart> ReadParts(string sourceFilePath)
		{
			return CoreEngine.CoreEngineBuilder.ReadParts(sourceFilePath);
		}

		public void Clear(ClearOperation clearOperation)
		{
			// Saved first: once cleared, a record's comment and pin are no longer in memory to be saved (#1004).
			if (Engine.IsRealInstance(this))
			{
				try
				{
					_coreEngine.Save();
				}
				catch (Exception exception) when (IO.FileHelper.IsNeverWritable(exception))
				{
					// A read-only folder, file or drive: no later save could keep the unsaved comments and pins on the records cleared either,
					// so Clear still narrows the records, as 2.x did (#1246). A lock or a full disk may pass, so it still fails Clear, and nothing is lost.
					Diagnostics.Log.Default.Write(Diagnostics.LogSeverityType.Warning, exception, "The sidecar can't be written, so the records are cleared without saving it first.");
				}
			}

			// Clear resets the filter without telling subscribers, as IEngine documents; the engine itself still hears of it.
			UnsubscribeFrom(_coreEngine);

			try
			{
				_coreEngine.Clear(clearOperation);
			}
			finally
			{
				SubscribeTo(_coreEngine);
			}
		}

		public void Reload()
		{
			(CoreEngine.CoreEngineBuilder builder, SelectionManager.Snapshot selection, FilterType filterType, IFilterCriteria filterCriteria) = Release();

			// The engine without records keeps the elapsed times the filter compared, so @Elapsed keeps its results (#1224).
			CoreEngine released = _coreEngine;

			Replace(builder.Build());

			// Only for the same log: in a log that changed or grew, they belong to other records, so the filter measures as it did before.
			ElapsedTimes? comparedElapsedTimes = _coreEngine.HasReadSameLogAs(released)
				? released.Filter.ComparedElapsedTimes
				: null;

			// Before the filter, which then narrows the selection as any filter does (#1062).
			_coreEngine.Selector.Restore(selection);

			try
			{
				// Not a filter the user asked for, so not counted as one (#1185).
				_coreEngine.Filter.ApplyInternal(filterType, filterCriteria, comparedElapsedTimes);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				// The log changed or went away again once read: end like a Reload that could not read it, keeping the filter for the next one (#1025).
				DeleteLineIndexIfChanged();
				// The log changed, so the elapsed times kept for it no longer apply (#1224).
				Replace(_coreEngine.WithoutRecords(filterType, filterCriteria, comparedElapsedTimes: null));
				throw;
			}
			catch (InvalidExpressionException)
			{
				// An expression that took too long on the reloaded log (#1363). The records shown before are already freed (#1126),
				// so end like a Reload that could not read the log: none shown, rather than those the filter hides, and the filter kept.
				Replace(_coreEngine.WithoutRecords(filterType, filterCriteria, comparedElapsedTimes));
				throw;
			}
		}

		/// <summary>
		/// Deletes the saved line index when a read found the log changed since this engine read it, so the next Reload or open rebuilds it (#1025).
		/// </summary>
		/// <remarks>
		/// The index checks only the start and end of the log, so it can still match a log changed in the middle.
		/// </remarks>
		private void DeleteLineIndexIfChanged()
		{
			if (_coreEngine.Source?.HasChanged == true)
			{
				IO.SavedIndex.Delete(_coreEngine.FilePath);
			}
		}

		/// <summary>
		/// Keeps what Reload carries over, then lets go of the records, so the engine holds none of them while it reads the log again (#1126).
		/// Meanwhile, and if reading the log fails, this engine shows the same log without records.
		/// </summary>
		/// <remarks>
		/// A method of its own, because a Debug build keeps a method's temporaries, such as the old filter, until it returns.
		/// </remarks>
		[MethodImpl(MethodImplOptions.NoInlining)]
		private (CoreEngine.CoreEngineBuilder Builder, SelectionManager.Snapshot Selection, FilterType FilterType, IFilterCriteria FilterCriteria) Release()
		{
			DeleteLineIndexIfChanged();

			// The session, the flags, the storage mode and the part of the log carry across Reload (#1013, #1025, #1219).
			CoreEngine.CoreEngineBuilder builder = CoreEngine
				.FromPath(_coreEngine.FilePath)
				.UsingStateOf(_coreEngine)
				.UsingStorage(_coreEngine.StorageMode);

			// A section or region whose name is gone fails Reload here, while the engine still holds the records.
			builder.CheckPart();

			(CoreEngine.CoreEngineBuilder builder, SelectionManager.Snapshot, FilterType FilterType, IFilterCriteria Criteria) kept = (builder, _coreEngine.Selector.TakeSnapshot(), _coreEngine.Filter.FilterType, _coreEngine.Filter.Criteria);

			// Not the Surrogate's engine, which every engine shares: after a failed read, this engine still saves to and reloads its own log.
			Replace(_coreEngine.WithoutRecords());

			return kept;
		}

		/// <summary>
		/// Moves the subscriptions to the new engine's filter, so callers subscribe to this engine only once (#1011).
		/// </summary>
		private void Replace(CoreEngine coreEngine)
		{
			UnsubscribeFrom(_coreEngine);
			_coreEngine = coreEngine;
			SubscribeTo(_coreEngine);
		}

		private void SubscribeTo(CoreEngine coreEngine)
		{
			coreEngine.Filter.ResultsChanged += OnFilterResultsChanged;
			coreEngine.Filter.HistoryChanged += OnFilterHistoryChanged;
		}

		private void UnsubscribeFrom(CoreEngine coreEngine)
		{
			coreEngine.Filter.ResultsChanged -= OnFilterResultsChanged;
			coreEngine.Filter.HistoryChanged -= OnFilterHistoryChanged;
		}

		private void OnFilterResultsChanged(object? sender, ResultsChangedEventArgs e)
		{
			FilterResultsChanged?.Invoke(sender, e);
		}

		private void OnFilterHistoryChanged(object? sender, HistoryChangedEventArgs e)
		{
			// The sender stays the history list, which callers use to tell the include history from the exclude history.
			FilterHistoryChanged?.Invoke(sender, e);
		}

		public void GenerateReport(ReportType report, string destinationFolder)
		{
			_coreEngine.GenerateReport(report, destinationFolder);
		}
	}
}