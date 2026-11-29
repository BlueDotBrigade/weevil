namespace BlueDotBrigade.Weevil.Diagnostics
{
	using System;
	using System.IO;

	/// <summary>
	/// Tracks telemetry session lifecycle and active time based on meaningful activity.
	/// </summary>
	/// <remarks>
	/// Ended sessions are first written to the local XML outbox. Upload happens only in the background
	/// when safe entry points such as log open trigger the upload worker.
	/// </remarks>
	public sealed class TelemetrySessionLifecycle : ITelemetryMetricRecorder
	{
		private readonly object _gate;
		private readonly Func<DateTime> _utcNow;
		private readonly Func<bool> _isTelemetryEnabled;
		private readonly TelemetryActiveUsageAccumulator _activeUsageAccumulator;
		private readonly ITelemetrySessionStore _sessionStore;
		private readonly ITelemetryUploadWorker _uploadWorker;
		private ITelemetryClient _client;
		private StartupContext _startupContext;
		private static readonly TimeSpan DefaultActivityLeaseDuration = TimeSpan.FromMinutes(15);

		public TelemetrySessionLifecycle() : this(() => DateTime.UtcNow, DefaultActivityLeaseDuration)
		{
		}

		public TelemetrySessionLifecycle(
			Func<DateTime> utcNow,
			TimeSpan activityLeaseDuration,
			ITelemetrySessionStore? sessionStore = null,
			ITelemetryUploadWorker? uploadWorker = null,
			Func<bool>? isTelemetryEnabled = null)
		{
			_gate = new object();
			_utcNow = utcNow ?? throw new ArgumentNullException(nameof(utcNow));
			_isTelemetryEnabled = isTelemetryEnabled ?? (() => true);
			_activeUsageAccumulator = new TelemetryActiveUsageAccumulator(activityLeaseDuration);
			_sessionStore = sessionStore ?? new TelemetrySessionXmlStore();
			_client = NullTelemetryClient.Instance;
			_uploadWorker = uploadWorker ?? new TelemetryUploadWorker(GetConfiguredClient, _sessionStore);
			_startupContext = StartupContext.Default;
		}

		public static TelemetrySessionLifecycle Shared { get; } = new TelemetrySessionLifecycle(
			() => DateTime.UtcNow,
			DefaultActivityLeaseDuration,
			isTelemetryEnabled: TelemetryConsent.IsEnabled);

		public TelemetrySession? CurrentSession { get; private set; }

		public TelemetrySession? LastEndedSession { get; private set; }

		/// <summary>
		/// Configures the telemetry client used to upload session data.
		/// </summary>
		/// <param name="client">
		/// The client to use. Passing <see langword="null"/> restores the no-op default.
		/// </param>
		// Intentional broad exception catching: telemetry failures must never propagate to the user workflow.
#pragma warning disable CA1031
		public void Configure(ITelemetryClient? client)
		{
			try
			{
				lock (_gate)
				{
					_client = client ?? NullTelemetryClient.Instance;
				}
			}
			catch (Exception exception)
			{
				TrySilentlyLogWarning(exception, "Telemetry configure failed.");
			}
		}
#pragma warning restore CA1031

		// Intentional broad exception catching: telemetry failures must never propagate to the user workflow.
#pragma warning disable CA1031
		public void StartSession(
			string application,
			Version? version,
			string sourceFilePath,
			long installedRamMb = 0,
			string installedCpu = "",
			long logFileSizeBytes = -1)
		{
			try
			{
				if (string.IsNullOrWhiteSpace(sourceFilePath))
				{
					return;
				}

				TelemetrySession? endedSession;

				lock (_gate)
				{
					DateTime now = _utcNow();
					endedSession = EndCurrentSessionInternal(now);

					this.CurrentSession = new TelemetrySession
					{
						SessionId = Guid.NewGuid(),
						Application = string.IsNullOrWhiteSpace(application) ? "Weevil" : application,
						Source = _startupContext.Source,
						Version = version ?? new Version(0, 0),
						IsDebugging = _startupContext.IsDebugging,
						SessionStartUtc = now,
						SessionEndUtc = now,
						// Given when the path is not a file to measure, such as a log opened from a zip (#1312).
						LogFileSizeBytes = logFileSizeBytes >= 0 ? logFileSizeBytes : TryGetFileSize(sourceFilePath),
                      InstalledRamMb = installedRamMb,
						InstalledCpu = string.IsNullOrWhiteSpace(installedCpu) ? "" : installedCpu,
                      SchemaVersion = "1.0",
					};
					_activeUsageAccumulator.Reset(now);
				}

				if (endedSession != null)
				{
					TrySaveEndedSessionIfEnabled(endedSession);
				}

				// Trigger a background upload of any pending sessions. The upload itself tolerates a
				// paused Azure SQL instance by retrying after a delay, so there is no separate wake-up step.
				TryTriggerUploadIfEnabled();
			}
			catch (Exception exception)
			{
				TrySilentlyLogWarning(exception, "Telemetry start session failed.");
			}
		}
#pragma warning restore CA1031

		// Intentional broad exception catching: telemetry failures must never propagate to the user workflow.
#pragma warning disable CA1031
		public TelemetrySession? EndSession()
		{
			TelemetrySession? endedSession = null;

			try
			{
				lock (_gate)
				{
					endedSession = EndCurrentSessionInternal(_utcNow());
				}

				if (endedSession != null)
				{
					TrySaveEndedSessionIfEnabled(endedSession);
				}
			}
			catch (Exception exception)
			{
				TrySilentlyLogWarning(exception, "Telemetry end session failed.");
			}

			return endedSession;
		}
#pragma warning restore CA1031

		// Intentional broad exception catching: telemetry failures must never propagate to the user workflow.
#pragma warning disable CA1031
		public void RecordSessionHeartbeat()
		{
			try
			{
				RecordActivity(TelemetryActivityKind.Unknown);
			}
			catch (Exception exception)
			{
				TrySilentlyLogWarning(exception, "Telemetry heartbeat recording failed.");
			}
		}
#pragma warning restore CA1031

		// Intentional broad exception catching: telemetry failures must never propagate to the user workflow.
#pragma warning disable CA1031
		public void Increment(string metricKey)
		{
			try
			{
				if (string.IsNullOrWhiteSpace(metricKey))
				{
					return;
				}

				lock (_gate)
				{
					if (this.CurrentSession is null)
					{
						return;
					}

					DateTime now = _utcNow();
					_activeUsageAccumulator.Renew(now);
					this.CurrentSession.SessionActiveMinutes = _activeUsageAccumulator.ActiveMinutes;
					this.CurrentSession.Increment(metricKey);
				}
			}
			catch (Exception exception)
			{
				TrySilentlyLogWarning(exception, $"Telemetry metric increment failed for '{metricKey}'.");
			}
		}
#pragma warning restore CA1031

		// Intentional broad exception catching: telemetry failures must never propagate to the user workflow.
#pragma warning disable CA1031
		public void RecordActivity(TelemetryActivityKind activityKind)
		{
			try
			{
				lock (_gate)
				{
					RecordActivityInternal(_utcNow());
				}
			}
			catch (Exception exception)
			{
				TrySilentlyLogWarning(exception, $"Telemetry activity recording failed for '{activityKind}'.");
			}
		}
#pragma warning restore CA1031

		// Intentional broad exception catching: telemetry failures must never propagate to the user workflow.
#pragma warning disable CA1031
		public void RecordNavigationAction()
		{
			try
			{
				RecordActivity(TelemetryActivityKind.RecordSelectionChanged);
			}
			catch (Exception exception)
			{
				TrySilentlyLogWarning(exception, "Telemetry navigation action recording failed.");
			}
		}
#pragma warning restore CA1031

		// Intentional broad exception catching: telemetry failures must never propagate to the user workflow.
#pragma warning disable CA1031
		public void RecordRecordAction()
		{
			try
			{
				RecordActivity(TelemetryActivityKind.RecordAnnotationChanged);
			}
			catch (Exception exception)
			{
				TrySilentlyLogWarning(exception, "Telemetry record action recording failed.");
			}
		}
#pragma warning restore CA1031

		// Intentional broad exception catching: telemetry failures must never propagate to the user workflow.
#pragma warning disable CA1031
		public void RecordDashboardOpen()
		{
			try
			{
				Increment(TelemetryMetrics.DashboardOpened);
			}
			catch (Exception exception)
			{
				TrySilentlyLogWarning(exception, "Telemetry dashboard open recording failed.");
			}
		}
#pragma warning restore CA1031

		// Intentional broad exception catching: telemetry failures must never propagate to the user workflow.
#pragma warning disable CA1031
		public void RecordHelpOpen()
		{
			try
			{
				Increment(TelemetryMetrics.HelpOpened);
			}
			catch (Exception exception)
			{
				TrySilentlyLogWarning(exception, "Telemetry help open recording failed.");
			}
		}
#pragma warning restore CA1031

		// Intentional broad exception catching: telemetry failures must never propagate to the user workflow.
#pragma warning disable CA1031
		public void RecordGraphOpen()
		{
			try
			{
				Increment(TelemetryMetrics.GraphOpened);
			}
			catch (Exception exception)
			{
				TrySilentlyLogWarning(exception, "Telemetry graph open recording failed.");
			}
		}
#pragma warning restore CA1031

		// Heartbeat only: keeps the active-usage window alive. Metric counts are recorded via Increment(...).
		private void RecordActivityInternal(DateTime now)
		{
			if (this.CurrentSession is null)
			{
				return;
			}

			_activeUsageAccumulator.Renew(now);
			this.CurrentSession.SessionActiveMinutes = _activeUsageAccumulator.ActiveMinutes;
		}

		private TelemetrySession? EndCurrentSessionInternal(DateTime endedAtUtc)
		{
			if (this.CurrentSession is null)
			{
				return null;
			}

			_activeUsageAccumulator.Renew(endedAtUtc);

			this.CurrentSession.SessionEndUtc = endedAtUtc;
			this.CurrentSession.SessionActiveMinutes = System.Math.Round(_activeUsageAccumulator.ActiveMinutes, 3);

			this.LastEndedSession = this.CurrentSession;
			this.CurrentSession = null;
			_activeUsageAccumulator.Clear();

			return this.LastEndedSession;
		}

		private ITelemetryClient GetConfiguredClient()
		{
			lock (_gate)
			{
				return _client;
			}
		}

		private bool IsTelemetryEnabled()
		{
			try
			{
				return _isTelemetryEnabled();
			}
			catch (Exception exception)
			{
				TrySilentlyLogWarning(exception, "Telemetry consent evaluation failed.");
				return false;
			}
		}

		private void TrySaveEndedSessionIfEnabled(TelemetrySession session)
		{
			if (!IsTelemetryEnabled())
			{
				return;
			}

			TrySaveEndedSession(session);
		}

		private void TryTriggerUploadIfEnabled()
		{
			if (!IsTelemetryEnabled())
			{
				return;
			}

			_uploadWorker.TriggerUpload();
		}

		// Intentional broad exception catching: telemetry persistence failures must never propagate to the user workflow.
#pragma warning disable CA1031
		private void TrySaveEndedSession(TelemetrySession session)
		{
			try
			{
				_sessionStore.Save(TelemetrySessionMapper.ToDto(session));
			}
			catch (Exception exception)
			{
				TrySilentlyLogWarning(exception, "Telemetry XML save failed.");
			}
		}
#pragma warning restore CA1031

		public void ConfigureStartupContext(string source, bool isDebugging)
		{
			lock (_gate)
			{
				_startupContext = new StartupContext(
					string.IsNullOrWhiteSpace(source) ? "unknown" : source,
					isDebugging);
			}
		}

		private static long TryGetFileSize(string sourceFilePath)
		{
			try
			{
				return new FileInfo(sourceFilePath).Length;
			}
			catch (Exception exception) when (
				exception is UnauthorizedAccessException ||
				exception is IOException ||
				exception is NotSupportedException ||
				exception is ArgumentException)
			{
				return 0;
			}
		}

		// Intentional broad exception catching: logging failures must never propagate to the user workflow.
#pragma warning disable CA1031
		private static void TrySilentlyLogWarning(Exception exception, string message)
		{
			try
			{
				Log.Default.Write(LogSeverityType.Warning, exception, message);
			}
			catch
			{
				// Nothing to do.
			}
		}
#pragma warning restore CA1031

		private sealed class StartupContext
		{
			public StartupContext(string source, bool isDebugging)
			{
				this.Source = source;
				this.IsDebugging = isDebugging;
			}

			public static StartupContext Default => new StartupContext("unknown", false);

			public string Source { get; }

			public bool IsDebugging { get; }
		}
	}
}