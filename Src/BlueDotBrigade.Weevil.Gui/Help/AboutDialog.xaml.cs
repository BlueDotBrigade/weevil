namespace BlueDotBrigade.Weevil.Gui.Help
{
	using System;
	using System.Diagnostics;
	using System.IO;
	using System.Timers;
	using System.Windows;
	using System.Windows.Input;
	using BlueDotBrigade.Weevil.Diagnostics;
	using BlueDotBrigade.Weevil.Gui.Diagnostics;
	using BlueDotBrigade.Weevil.Gui.Input;
	using BlueDotBrigade.Weevil.Gui.Threading;
	using BlueDotBrigade.Weevil.IO;
	using File = BlueDotBrigade.Weevil.IO.File;

	/// <summary>
	/// Interaction logic for AboutView.xaml
	/// </summary>
	public partial class AboutDialog : Window
	{
		private const string BuildConfiguration =
#if DEBUG
			"Debug";
#else
			"Release";
#endif

		private static readonly TimeSpan DefaultTimerPeriod = TimeSpan.FromMilliseconds(200);

		internal static readonly DependencyProperty DetailsProperty =
			DependencyProperty.Register(
				nameof(Details), typeof(string),
				typeof(AboutDialog));

		internal static readonly DependencyProperty LicenseProperty =
			DependencyProperty.Register(
				nameof(License), typeof(string),
				typeof(AboutDialog));

		private readonly IUiDispatcher _uiDispatcher;
		private readonly string _weevilDisplayVersion;
		private readonly string _thirdPartyNoticesPath;
		private readonly string? _sourceFilePath;
		private readonly Timer _timer;

		internal AboutDialog(
			IUiDispatcher uiDispatcher,
			string weevilDisplayVersion, 
			string licensePath, 
			string thirdPartyNoticesPath, 
			string? sourceFilePath)
		{
			_uiDispatcher = uiDispatcher;
			_weevilDisplayVersion = weevilDisplayVersion;
			_thirdPartyNoticesPath = thirdPartyNoticesPath;
			_sourceFilePath = sourceFilePath;

			this.Details = GetHeader(_weevilDisplayVersion) + Environment.NewLine +
			    Environment.NewLine +
				"Loading metrics...";

			this.License = new File().ReadAllText(licensePath);
			this.DataContext = this;

			this.Owner = Application.Current.MainWindow;

			InitializeComponent();

			_timer = new Timer
			{
				Interval = DefaultTimerPeriod.TotalMilliseconds,
				AutoReset = false,
			};
			_timer.Elapsed += OnTimerElapsed;
			_timer.Start();
		}

		private void OnTimerElapsed(object? sender, ElapsedEventArgs e)
		{
			_uiDispatcher.Invoke(() =>
			{
				this.Details = GetHeader(_weevilDisplayVersion) + Environment.NewLine +
				               GetMetrics(_sourceFilePath);
			});
		}

		internal string Details
		{
			get => (string)GetValue(DetailsProperty);
			set => SetValue(DetailsProperty, value);
		}

		internal string License
		{
			get => (string)GetValue(LicenseProperty);
			set => SetValue(LicenseProperty, value);
		}

		private static string GetHeader(string weevilDisplayVersion)
		{
			return
				$"Weevil: {weevilDisplayVersion}" + Environment.NewLine +
				$"Weevil's core engine is powered by open source software." + Environment.NewLine +
				$"Build Configuration: {BuildConfiguration}" + Environment.NewLine;
		}

		private static string GetMetrics(string? sourceFilePath)
		{
			var result = string.Empty;

			StorageUnit sourceFileSize = GetFileSize(sourceFilePath);
			var computerSnapshot = ComputerSnapshot.Create();
			var process = Process.GetCurrentProcess();
			StorageUnit weevilRamUsed = TaskManager.GetPrivateWorkingSet(process);
			StorageUnit totalRamAvailable = weevilRamUsed + computerSnapshot.RamTotalFree;
			var workingSet = new StorageUnit(process.WorkingSet64);
			var workingSetPercentUsage = ((float)workingSet.Bytes / (float)totalRamAvailable.Bytes) * 100.0;
			var privateMemory = new StorageUnit(process.PrivateMemorySize64);

			result +=
				$"Common Language Runtime: {Environment.Version}" + Environment.NewLine +
				$"Operating System: {computerSnapshot.OsName}" + Environment.NewLine +
				$"CPU: {computerSnapshot.CpuName}" + Environment.NewLine +
				$"RAM Installed: {computerSnapshot.RamTotalInstalled.GigaBytes:0.0} GB" + Environment.NewLine +
				Environment.NewLine +
				$"RAM Available: {computerSnapshot.RamTotalFree.GigaBytes:0.0} GB" + Environment.NewLine +
				$"RAM Used by Weevil {workingSet.MegaBytes:#,###,##0} MB ({workingSetPercentUsage:0.0} %) " + Environment.NewLine +
				$"Weevil's Total Memory Footprint: {privateMemory.MegaBytes:#,###,##0} MB " + Environment.NewLine +
				Environment.NewLine;

			if (sourceFileSize.Bytes > 0)
			{
				if (sourceFileSize.MegaBytes < 1)
				{
					result += $"Source File Size: {sourceFileSize.Bytes:#,###,##0} Bytes" + Environment.NewLine +
					          Environment.NewLine;
				}
				else
				{
					result += $"Source File Size: {sourceFileSize.MegaBytes:#,###,##0} MB" + Environment.NewLine +
					          Environment.NewLine;
				}
			}

			result += $"Process ID: {process.Id}";
			return result;
		}

		private static StorageUnit GetFileSize(string? sourceFilePath)
		{
			StorageUnit fileSize = StorageUnit.Zero;

			try
			{
				if (!string.IsNullOrEmpty(sourceFilePath))
				{
					if (new File().Exists(sourceFilePath))
					{
						fileSize = new StorageUnit(new FileInfo(sourceFilePath).Length);
					}
				}
			}
			catch (Exception e)
			{
				Log.Default.Write(
					LogSeverityType.Error,
					e,
					"Source file size could not be determined.");
			}

			return fileSize;
		}

		public ICommand ShowThirdPartyNoticesCommand => new UiBoundCommand(() => WindowsProcess.Start(
			WindowsProcessType.DefaultApplication, 
			_thirdPartyNoticesPath));
	}
}
