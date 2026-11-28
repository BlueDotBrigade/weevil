namespace BlueDotBrigade.Weevil.Configuration.Sidecar.v2
{
	using System;
	using System.Collections.Generic;
	using System.Collections.Immutable;
	using System.Linq;
	using System.Runtime.Serialization;
	using BlueDotBrigade.Weevil.Collections.Generic;
	using Data;
	using Diagnostics;
	using IO;
	using Navigation;
	using Runtime.Serialization;

	internal class SidecarLoader
	{
		private readonly IFile _file;
		private readonly string _filePath;

		private WeevilSidecar? _sidecar;

		public SidecarLoader(string filePath)
		{
			_file = new File();
			_filePath = filePath;
		}

		public bool Load()
		{
			return TryLoad(out _sidecar);
		}

		internal bool TryLoad(out WeevilSidecar sidecarData)
		{
			var canLoad = false;
			sidecarData = new WeevilSidecar();

			try
			{
				if (_file.Exists(_filePath))
				{
					sidecarData = TypeFactory.LoadFromXml<WeevilSidecar>(_filePath) ?? throw new SerializationException("The sidecar's root element is empty.");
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

		public void Load(AnnotationStore? annotations, Dictionary<string, string> fileParserConfiguration, out string? sourceFileRemarks, List<string> inclusiveFilterHistory, List<string> exclusiveFilterHistory, List<Section> tableOfContents, List<Region> regions, List<Bookmark> bookmarks)
		{
			if (_sidecar is null)
			{
				throw new InvalidOperationException("The sidecar must be loaded before its data can be read.");
			}

			sourceFileRemarks = _sidecar.CommonData.UserRemarks;

			// Every entry is loaded, including lines not in memory: an open from a start line, or a cleared line (#1013).
			if (annotations != null && _sidecar.CommonData.Records != null)
			{
				foreach (RecordInfo recordInfo in _sidecar.CommonData.Records)
				{
					annotations.Load(recordInfo.RelatesTo.LineNumber, recordInfo.Comment, recordInfo.IsPinned);
				}
			}

			if (_sidecar.CommonData.Context != null)
			{
				fileParserConfiguration.AddRange(_sidecar.CommonData.Context);
			}

			if (_sidecar.CommonData.FilterHistory != null)
			{
				if (_sidecar.CommonData.FilterHistory.InclusiveFilters != null)
				{
					inclusiveFilterHistory.AddRange(_sidecar.CommonData.FilterHistory.InclusiveFilters
						.OrderBy(x => x.SortOrder).Select(x => x.Value));
				}

				if (_sidecar.CommonData.FilterHistory.ExclusiveFilters != null)
				{
					exclusiveFilterHistory.AddRange(_sidecar.CommonData.FilterHistory.ExclusiveFilters
						.OrderBy(x => x.SortOrder).Select(x => x.Value));

				}
			}

			if (_sidecar.CommonData.TableOfContents != null)
			{
				foreach (SectionInfo sectionInfo in _sidecar.CommonData.TableOfContents)
				{
					tableOfContents.Add((new Section
					{
						Name = sectionInfo.Name,
						Level = sectionInfo.Level,
						ByteOffset = sectionInfo.RelatesTo.ByteOffset,
						LineNumber = sectionInfo.RelatesTo.LineNumber,
					}));
				}
			}

			if (_sidecar.CommonData.Regions != null)
			{
				foreach (RegionInfo regionInfo in _sidecar.CommonData.Regions)
				{
					regions.Add(
						new Region(
							regionInfo.Name,
							regionInfo.Minimum,
							regionInfo.Maximum));
				}
			}

			if (_sidecar.CommonData.Bookmarks != null)
			{
				foreach (BookmarkInfo bookmarkInfo in _sidecar.CommonData.Bookmarks)
				{
					bookmarks.Add(
						new Bookmark(
							bookmarkInfo.Id,
							bookmarkInfo.Name,
							bookmarkInfo.Record.LineNumber));
				}
			}
		}

		public void Save(SidecarData newData, bool deleteBackup)
		{
			var backupFilePath = $"{_filePath}~";

			Log.Default.Write(LogSeverityType.Debug, $"Sidecar data is being saved... File={_filePath}");

			TryLoad(out WeevilSidecar oldData);

			WeevilSidecar mergedSidecar = PackSidecar(oldData, newData);

			Serialize(mergedSidecar, deleteBackup, backupFilePath);

			Log.Default.Write(LogSeverityType.Information, $"Sidecar data has been saved. File={_filePath}");
		}

		private void Serialize(WeevilSidecar sidecar, bool deleteBackup, string backupFilePath)
		{
			sidecar.Header.SchemaVersion = new Version(4, 2);
			sidecar.Header.SavedAt = DateTime.Now;

			TypeFactory.SaveAsXml(sidecar, _filePath);

			if (deleteBackup)
			{
				if (_file.Exists(backupFilePath))
				{
					_file.Delete(backupFilePath);
				}
			}
		}

		private static RecordInfo ToRecordInfo(int lineNumber, SidecarData newData)
		{
			return new RecordInfo()
			{
				Id = lineNumber,
				RelatesTo = Locate(new RelatesTo { LineNumber = lineNumber }, newData.ByteOffsetOfLine),
				Comment = newData.Annotations.GetComment(lineNumber),
				IsPinned = newData.Annotations.IsPinned(lineNumber),
			};
		}

		private static bool IsAnnotated(int lineNumber, IAnnotations annotations)
		{
			return !string.IsNullOrWhiteSpace(annotations.GetComment(lineNumber)) || annotations.IsPinned(lineNumber);
		}

		/// <summary>
		/// Returns a copy of the location, with the byte offset of its line when that is known.
		/// </summary>
		private static RelatesTo Locate(RelatesTo location, Func<int, long>? byteOffsetOfLine)
		{
			var byteOffset = byteOffsetOfLine?.Invoke(location.LineNumber) ?? -1;

			return new RelatesTo
			{
				LineNumber = location.LineNumber,
				ByteOffset = byteOffset >= 0 ? byteOffset : location.ByteOffset,
			};
		}

		private static WeevilSidecar PackSidecar(WeevilSidecar oldData, SidecarData newData)
		{
			var snapshot = new WeevilSidecar();
			
			var masterRecords = new Dictionary<int, RecordInfo>();

			// Is there any data from the past that we need to keep?
			if (oldData.CommonData?.Records.Count > 0)
			{
				// No new data?
				// ... then just save what we had before
				// ... otherwise merge the old with the new
				if (newData.Records.Count == 0)
				{
					foreach (RecordInfo oldRecord in oldData.CommonData.Records)
					{
						oldRecord.RelatesTo = Locate(oldRecord.RelatesTo, newData.ByteOffsetOfLine);
						masterRecords.Add(oldRecord.RelatesTo.LineNumber, oldRecord);
					}
				}
				else
				{
					foreach (RecordInfo oldRecord in oldData.CommonData.Records)
					{
						var lineNumber = oldRecord.RelatesTo.LineNumber;

						if (newData.Records.TryIndexOfLineNumber(lineNumber, out _))
						{
							if (IsAnnotated(lineNumber, newData.Annotations))
							{
								masterRecords.Add(lineNumber, ToRecordInfo(lineNumber, newData));
							}
						}
						else
						{
							oldRecord.RelatesTo = Locate(oldRecord.RelatesTo, newData.ByteOffsetOfLine);
							masterRecords.Add(oldRecord.RelatesTo.LineNumber, oldRecord);
						}
					}
				}
			}

			// Find new data that needs to be saved. The pass walks the scope, so annotations on cleared lines are not saved,
			// and reads only line numbers, so it creates no record (#1137).
			for (var position = 0; position < newData.Records.Count; position++)
			{
				var lineNumber = newData.Records.GetLineNumber(position);

				if (IsAnnotated(lineNumber, newData.Annotations) && !masterRecords.ContainsKey(lineNumber))
				{
					masterRecords.Add(lineNumber, ToRecordInfo(lineNumber, newData));
				}
			}

			snapshot
				.CommonData
				.Records
				.AddRange(masterRecords.Select(x => x.Value));

			if (newData.Context != null)
			{
				snapshot.CommonData.Context.AddRange(newData.Context);
			}

			if (newData.FilterTraits?.IncludeHistory != null)
			{
				snapshot.CommonData.FilterHistory.InclusiveFilters =
					GetFilterHistorySnapshot(newData.FilterTraits.IncludeHistory);
			}

			if (newData.FilterTraits?.ExcludeHistory != null)
			{
				snapshot.CommonData.FilterHistory.ExclusiveFilters =
					GetFilterHistorySnapshot(newData.FilterTraits.ExcludeHistory);
			}

			if (newData.TableOfContents?.Sections != null)
			{
				foreach (Section section in newData.TableOfContents.Sections)
				{
					snapshot.CommonData.TableOfContents.Add(new SectionInfo
					{
						Name = section.Name,
						Level = section.Level,
						RelatesTo = Locate(
							new RelatesTo
							{
								ByteOffset = section.ByteOffset,
								LineNumber = section.LineNumber,
							},
							newData.ByteOffsetOfLine),
					});
				}
			}

			if (newData.Regions != null)
			{
				foreach (Region region in newData.Regions)
				{
					snapshot.CommonData.Regions.Add(new RegionInfo
					{
						Name = region.Name,
						Minimum = Locate(region.Minimum, newData.ByteOffsetOfLine),
						Maximum = Locate(region.Maximum, newData.ByteOffsetOfLine),
					});
				}
			}

			if (newData.Bookmarks != null)
			{
				foreach (Bookmark bookmark in newData.Bookmarks)
				{
					snapshot.CommonData.Bookmarks.Add(new BookmarkInfo
					{
						Id = bookmark.Id,
						Name = bookmark.Name,
						Record = Locate(bookmark.Record, newData.ByteOffsetOfLine),
					});
				}
			}

			snapshot.CommonData.UserRemarks = newData.SourceFileRemarks;

			return snapshot;
		}

		private static List<Filter> GetFilterHistorySnapshot(IEnumerable<string> filterHistory)
		{
			var snapshot = new List<Filter>();

			var sortOrder = 0;

			foreach (var filter in filterHistory)
			{
				sortOrder++;

				snapshot.Add(new Filter
				{
					SortOrder = sortOrder,
					Value = filter,
				});
			}

			return snapshot;
		}
	}
}