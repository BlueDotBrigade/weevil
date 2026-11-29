namespace BlueDotBrigade.Weevil.Configuration.Sidecar
{
	using System;
	using System.Collections.Generic;
	using System.IO;
	using Data;
	using Diagnostics;
	using IO;
	using Navigation;

	internal class SidecarManager : IPersist
	{
		private const string MetadataFileExtension = "xml";

		private readonly IFile _file;
		private readonly string _sidecarFilePath;

		public SidecarManager(string logFilePath)
		{
			_sidecarFilePath = string.IsNullOrEmpty(logFilePath)
				 ? throw new ArgumentNullException(nameof(logFilePath))
				 : $"{logFilePath}.{MetadataFileExtension}";
			_file = new IO.File();
		}

		/// <summary>
		/// Reads the sidecar beside the log, if there is one, into the session's stores and the context.
		/// </summary>
		public void Load(
			RecordList? allRecords,
			AnnotationStore? annotations,
			out ContextDictionary context,
			out string? sourceFileRemarks,
			out List<string> inclusiveFilterHistory,
			out List<string> exclusiveFilterHistory,
			out List<Section> tableOfContents,
			out List<Region> regions,
			out List<Bookmark> bookmarks)
		{
			context = new ContextDictionary();
			sourceFileRemarks = string.Empty;
			inclusiveFilterHistory = new List<string>();
			exclusiveFilterHistory = new List<string>();
			tableOfContents = new List<Section>();
			regions = new List<Region>();
			bookmarks = new List<Bookmark>();

			if (_file.Exists(_sidecarFilePath))
			{
				// The following local variables are required because
				// ... the C# compiler does not support referencing `out` parameters from a delegate.
				List<string> inclusiveHistory = inclusiveFilterHistory;
				List<string> exclusiveHistory = exclusiveFilterHistory;
				ContextDictionary contextProperties = context;
				var actualSourceFileRemarks = sourceFileRemarks;
				List<Section> toc = tableOfContents;
				List<Region> regionsRef = regions;
				List<Bookmark> bookmarkRef = bookmarks;

				var loaders = new List<IExecute>
				{
					Executor.Create(
						new v2.SidecarLoader(_sidecarFilePath),
						x => x.Load(),
						x => x.Load(
							annotations,
							contextProperties,
							out actualSourceFileRemarks, 
							inclusiveHistory, 
							exclusiveHistory, 
							toc,
							regionsRef,
							bookmarkRef)),

					Executor.Create(
						new v1.LogMetadataLoader(_sidecarFilePath),
						x => x.Load(),
						x =>
						{
							if (allRecords != null && annotations != null)
							{
								x.Apply(allRecords, annotations);
							}
						}),
				};

				var sidecarLoaded = false;

				foreach (IExecute loader in loaders)
				{
					if (loader.CanExecute())
					{
						sidecarLoaded = true;
						loader.Execute();
						break;
					}
				}

				if (sidecarLoaded == true)
				{
					sourceFileRemarks = actualSourceFileRemarks; // HACK: Remove this hack to get around passing variables to anonymous methods.
				}
				else
				{
					var message = "This file's sidecar is not compatible with this version of the application.";
					Log.Default.Write(
						LogSeverityType.Warning,
						message);
					throw new NotSupportedException(message);
				}
			}
			else
			{
				Log.Default.Write(
					LogSeverityType.Warning,
					"The source file does not appear to have a sidecar.");
			}
		}

		/// <summary>
		/// Reads the regions the sidecar lists, without the log's records: none when the log has no sidecar (#1213).
		/// </summary>
		/// <exception cref="NotSupportedException">The sidecar is not compatible with this version of Weevil.</exception>
		public List<Region> LoadRegions()
		{
			Load(null, null, out _, out _, out _, out _, out _, out List<Region> regions, out _);
			return regions;
		}

		/// <summary>
		/// Reads the sections the sidecar's table of contents lists, without the log's records: none when the log has no sidecar (#1212).
		/// </summary>
		/// <exception cref="NotSupportedException">The sidecar is not compatible with this version of Weevil.</exception>
		public List<Section> LoadSections()
		{
			Load(null, null, out _, out _, out _, out _, out List<Section> sections, out _, out _);
			return sections;
		}

		public void Save(SidecarData data, bool deleteBackup)
		{
			// Skip save operation if the file is from a compressed archive (in temp directory)
			if (FileHelper.IsInTemporaryDirectory(_sidecarFilePath))
			{
				Log.Default.Write(
					LogSeverityType.Information,
					$"Skipping sidecar save for file from compressed archive. File={_sidecarFilePath}");
				return;
			}

			var backupFilePath = $"{_sidecarFilePath}~";

			Log.Default.Write(LogSeverityType.Debug, $"Sidecar data is being saved... File={_sidecarFilePath}");

			BackupPreviousSidecar(backupFilePath);

			new v2.SidecarLoader(_sidecarFilePath).Save(data, deleteBackup);

			Log.Default.Write(LogSeverityType.Information,
					$"Sidecar data has been saved. File={_sidecarFilePath}");
		}

		private void BackupPreviousSidecar(string backupFilePath)
		{
			if (_file.Exists(_sidecarFilePath))
			{
				if (_file.Exists(backupFilePath))
				{
					_file.Delete(backupFilePath);
				}

				_file.Copy(_sidecarFilePath, backupFilePath);
			}
		}
	}
}