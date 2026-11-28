namespace BlueDotBrigade.Weevil.Gui.IO
{
	using System;
	using System.Diagnostics;
	using System.Globalization;
	using System.IO;
	using BlueDotBrigade.Weevil.Diagnostics;
	using BlueDotBrigade.Weevil.Gui.Diagnostics;
	using BlueDotBrigade.Weevil.IO;
	using BlueDotBrigade.Weevil.Windows.Dialogs.Storage;

	/// <summary>
	/// What the Open As dialog offers for one log: the storage mode it suggests, and the warning for each choice (#1028).
	/// </summary>
	/// <remarks>
	/// RAM is suggested when the log's estimated memory fits in the available memory, less <see cref="Reserve"/>; otherwise Disk (decision 2 of the #1028 plan).
	/// When either figure is unknown, RAM is suggested, as Weevil opened every log before.
	/// </remarks>
	internal sealed class OpenAsAdvice
	{
		/// <summary>
		/// The memory kept free for Weevil's window and headroom.
		/// </summary>
		public static readonly StorageUnit Reserve = new StorageUnit(StorageUnit.BytesPerGigabyte);

		/// <param name="fileName">The log's name, as the window shows it.</param>
		/// <param name="fileSize">The log's size.</param>
		/// <param name="estimate">The memory the log needs in RAM (<see cref="Engine.EstimateMemory"/>), or <see langword="null"/> when it could not be estimated.</param>
		/// <param name="availableMemory">The computer's available physical memory, or <see langword="null"/> when it could not be read.</param>
		/// <param name="isOnNetworkDrive">The log is read over the network.</param>
		public OpenAsAdvice(string fileName, StorageUnit fileSize, StorageUnit? estimate, StorageUnit? availableMemory, bool isOnNetworkDrive)
		{
			this.FileName = fileName ?? string.Empty;
			this.FileSize = fileSize;
			this.Estimate = estimate;
			this.AvailableMemory = availableMemory;
			this.IsOnNetworkDrive = isOnNetworkDrive;
		}

		/// <summary>
		/// Works out the advice for a log on disk: its size, the memory it needs in RAM, and whether it is on the network.
		/// </summary>
		/// <remarks>
		/// It reads up to 1 MB of the log, so call it off the UI thread. A log that cannot be read is advised as if empty: the open itself reports why.
		/// </remarks>
		public static OpenAsAdvice Read(string logPath)
		{
			StorageUnit fileSize;
			StorageUnit? estimate;

			try
			{
				fileSize = new StorageUnit(new FileInfo(logPath).Length);
				estimate = Engine.EstimateMemory(logPath);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				Log.Default.Write(LogSeverityType.Warning, e, "The memory the log needs could not be estimated.");
				fileSize = StorageUnit.Zero;
				estimate = null;
			}

			return new OpenAsAdvice(Path.GetFileName(logPath), fileSize, estimate, ComputerSnapshot.ReadAvailableMemory(), IsNetworkPath(logPath));
		}

		/// <summary>
		/// Works out the advice for the file selected in the Open As dialog (#1215).
		/// </summary>
		/// <remarks>
		/// Call it off the UI thread. A file in a zip, or one that OneDrive keeps online only, is not read:
		/// the first is not extracted until it is opened, and reading the second would download it.
		/// Its memory is then estimated from its size alone (#1209), as the proof of concept did, so a large one still suggests Disk and warns about RAM.
		/// </remarks>
		public static OpenAsAdvice Read(BrowserItem file)
		{
			Debug.Assert(!file.Location.IsComputer, "A file is never This PC.");

			if (file.Location.IsInArchive || file.IsOnlineOnly)
			{
				return new OpenAsAdvice(
					file.Name,
					new StorageUnit(file.Size ?? 0),
					file.Size is { } size ? Engine.EstimateMemory(new StorageUnit(size)) : null,
					ComputerSnapshot.ReadAvailableMemory(),
					isOnNetworkDrive: !file.Location.IsInArchive && IsNetworkPath(file.Location.FileSystemPath));
			}

			return Read(file.Location.FileSystemPath);
		}

		public string FileName { get; }

		public StorageUnit FileSize { get; }

		public StorageUnit? Estimate { get; }

		public StorageUnit? AvailableMemory { get; }

		public bool IsOnNetworkDrive { get; }

		/// <summary>
		/// The log is expected to fit in RAM, or it cannot be told.
		/// </summary>
		public bool FitsInRam =>
			this.Estimate is not { } estimate ||
			this.AvailableMemory is not { } available ||
			estimate.Bytes + Reserve.Bytes <= available.Bytes;

		public StorageMode DefaultMode => this.FitsInRam ? StorageMode.Ram : StorageMode.Disk;

		public string FileDescription => $"{this.FileName} ({Format(this.FileSize)})";

		public string RamDescription =>
			this.Estimate is { } estimate && this.AvailableMemory is { } available
				? $"Faster. Needs about {Format(estimate)} of the {Format(available)} free."
				: "Faster. Keeps the whole log in memory.";

		public static string DiskDescription => "Keeps about 22 bytes per record in memory, and reads the log each time it is needed.";

		/// <summary>
		/// The warning the window shows for <paramref name="storageMode"/>, or an empty string. A warning never stops the open.
		/// </summary>
		public string GetWarning(StorageMode storageMode)
		{
			if (storageMode == StorageMode.Ram && !this.FitsInRam && this.Estimate is { } estimate && this.AvailableMemory is { } available)
			{
				return $"This log needs about {Format(estimate)} of memory, and {Format(available)} is free. " +
				       "Weevil may become slow, or run out of memory. Disk keeps only the record table in memory.";
			}

			if (storageMode == StorageMode.Disk && this.IsOnNetworkDrive)
			{
				return "This log is on a network drive. On disk, every filter reads it over the network: expect it to be several times slower than on a local drive.";
			}

			return string.Empty;
		}

		/// <summary>
		/// Whether the log is read over the network: a UNC path, or a mapped network drive.
		/// </summary>
		/// <remarks>
		/// A zipped log is read from its copy in the user's local application data (#1253), so it is never on a network drive.
		/// </remarks>
		public static bool IsNetworkPath(string path)
		{
			try
			{
				// A relative path from the command line is relative to the working folder, which may be a share.
				var fullPath = Path.GetFullPath(path);

				// \\server\share, or the long form \\?\UNC\server\share. Not \\?\C:\ or \\.\, which are local.
				if (fullPath.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}

				if (fullPath.StartsWith(@"\\", StringComparison.Ordinal) &&
				    !fullPath.StartsWith(@"\\?\", StringComparison.Ordinal) &&
				    !fullPath.StartsWith(@"\\.\", StringComparison.Ordinal))
				{
					return true;
				}

				var root = Path.GetPathRoot(fullPath);

				return !string.IsNullOrEmpty(root) && new DriveInfo(root).DriveType == DriveType.Network;
			}
			catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
			{
				return false;
			}
		}

		/// <summary>
		/// A size as the window shows it: "1.2 GB", or "350 MB" below a gigabyte.
		/// </summary>
		public static string Format(StorageUnit size)
		{
			return size.GigaBytes >= 1
				? string.Format(CultureInfo.CurrentCulture, "{0:0.0} GB", size.GigaBytes)
				: string.Format(CultureInfo.CurrentCulture, "{0:0} MB", System.Math.Ceiling(size.MegaBytes));
		}
	}
}
