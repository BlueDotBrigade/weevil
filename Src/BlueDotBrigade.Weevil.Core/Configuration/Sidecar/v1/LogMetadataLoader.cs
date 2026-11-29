namespace BlueDotBrigade.Weevil.Configuration.Sidecar.v1
{
	using System;
	using System.Runtime.Serialization;
	using Data;
	using Diagnostics;
	using IO;
	using Runtime.Serialization;

	internal class LogMetadataLoader : ISidecarLoader
	{
		private readonly IFile _file;
		private readonly string _filePath;
		private LogMetadata? _metadata;

		public LogMetadataLoader(string filePath)
		{
			_filePath = filePath;
			_file = new File();
		}

		public bool Load()
		{
			var canLoad = false;

			try
			{
				if (_file.Exists(_filePath))
				{
					FixNamespaceCompatibilityIssues(_file, _filePath);

					_metadata = TypeFactory.LoadFromXml<LogMetadata>(_filePath) ?? throw new SerializationException("The sidecar's root element is empty.");
					canLoad = true;
				}
			}
			catch (SerializationException e)
			{
				Log.Default.Write(
					LogSeverityType.Error,
					e,
					"Sidecar data could not be loaded. The file format may not be compatible with this version of Weevil.");
			}

			return canLoad;
		}

		public void Apply(RecordList allRecords, IAnnotations annotations)
		{
			if (_metadata is null)
			{
				throw new InvalidOperationException("The sidecar must be loaded before its data can be applied.");
			}

			foreach (Label label in _metadata.Labels)
			{
				if (allRecords.TryRecordOfLineNumber(label.LineNumber, out IRecord record))
				{
					if (!string.IsNullOrWhiteSpace(annotations.GetComment(record.LineNumber)))
					{
						Log.Default.Write(
							LogSeverityType.Warning,
							$"Overwriting current user comment with the value found in the sidecar. LineNumber={label.LineNumber}");
					}
					annotations.SetComment(record.LineNumber, label.Name ?? string.Empty);
				}
				else
				{
					Log.Default.Write(
						LogSeverityType.Warning,
						$"Sidecar references a record that cannot be found in this log file. LineNumber={label.LineNumber}");
				}
			}
		}

		public void Save(bool deleteBackup, RecordList allRecords)
		{
			throw new NotSupportedException("A deprecated schema cannot be used to save sidecar data.");
		}

		private static void FixNamespaceCompatibilityIssues(IFile file, string filePath)
		{
#pragma warning disable S5332 // XML namespace names, not web addresses: changing them would break existing sidecars (#1364).
			const string NewSchemaName = @"http://schemas.datacontract.org/2004/07/BlueDotBrigade.Weevil.Configuration.Sidecar.v1";

			var xmlContent = file.ReadAllText(filePath);
			xmlContent = xmlContent.Replace("http://schemas.datacontract.org/2004/07/BlueDotBrigade.Weevil.Data.Document", NewSchemaName);
			xmlContent = xmlContent.Replace("http://schemas.datacontract.org/2004/07/BlueDotBrigade.Weevil.Document", NewSchemaName);
#pragma warning restore S5332

			file.WriteAllText(filePath, xmlContent);
		}
	}
}
