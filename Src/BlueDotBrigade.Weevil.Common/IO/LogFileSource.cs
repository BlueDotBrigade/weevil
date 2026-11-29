namespace BlueDotBrigade.Weevil.IO
{
	using System;
	using System.Buffers;
	using System.IO;
	using System.IO.Hashing;
	using System.Threading;
	using BlueDotBrigade.Weevil.Diagnostics;
	using Microsoft.Win32.SafeHandles;

	/// <summary>
	/// Reads a log's bytes back from the file, and checks that they are still the bytes that were parsed (#1025).
	/// </summary>
	/// <remarks>
	/// A <see cref="LogFileSourceBuilder"/> makes it while the log is parsed, so chunks on file can refer to it, and completes it at the end.
	/// <see cref="Create"/> makes a complete one from checksums saved with the log's index, for a log reopened without parsing (#1023).
	///
	/// Thread-safe once complete. Each read opens its own handle, which lets other applications read, write and delete the log, and closes it before returning.
	/// It never memory-maps the log, never retries and keeps no cache.
	///
	/// Every read that fails throws <see cref="LogFileChangedException"/>, so a caller catches one type (#1295):
	/// - A log that is shorter, or whose block read has another checksum, was truncated, replaced or corrupted.
	///   A checksum of each <see cref="BlockSize"/> block of the range parsed tells whether the log changed since.
	///   The first such read logs a warning and sets <see cref="HasChanged"/>; the log must then be reloaded. Later reads still check, and throw.
	/// - A log that can't be opened, for example because it was renamed or deleted, is <see cref="LogFileChangedException.IsUnreadable"/>, with what the read threw inside.
	///   The first such read logs a warning. Later reads try again, so a log renamed back is read again.
	///
	/// A log that is only longer than when it was opened has grown, which is normal: a warning is logged once, and reads go on.
	/// </remarks>
	public sealed class LogFileSource
	{
		/// <summary>
		/// The size of the blocks a checksum covers, and that a read reads whole: blocks start at multiples of it in the file.
		/// </summary>
		public const int BlockSize = 64 * 1024;

		private readonly long _lengthWhenOpened;

		private long _endOffset;

		// The checksum of each block from the one holding `StartOffset`, over its bytes within the range parsed: null until the source is complete.
		private ulong[]? _checksums;

		private int _hasGrown;
		private int _hasChanged;
		private int _hasBeenUnreadable;

		private long _bytesRead;

		// The file read: a copy, for a log extracted from a zip, whose path the analyst never chose (#1312).
		private readonly string _filePath;

		internal LogFileSource(string filePath, string? path, long startOffset, long lengthWhenOpened)
		{
			_filePath = filePath;
			this.Path = string.IsNullOrEmpty(path) ? filePath : path;
			this.StartOffset = startOffset;
			_endOffset = startOffset;
			_lengthWhenOpened = lengthWhenOpened;
		}

		/// <summary>
		/// The log, as the analyst knows it, which messages and <see cref="LogFileChangedException"/> name: for a log read from a copy,
		/// such as one extracted from a zip, the zip's path and the log's name, as <c>C:\Logs\Archive.zip\App.log</c> (#1312). Otherwise the file read.
		/// </summary>
		public string Path { get; }

		/// <summary>
		/// Where the range parsed starts in the file.
		/// </summary>
		public long StartOffset { get; }

		/// <summary>
		/// Where the range parsed ends in the file: the length of the log, when it was parsed to the end.
		/// </summary>
		/// <remarks>
		/// While the log is parsed, where the bytes parsed so far end.
		/// </remarks>
		public long EndOffset => Volatile.Read(ref _endOffset);

		/// <summary>
		/// A read found the log longer than when it was opened, and the blocks it read unchanged.
		/// </summary>
		public bool HasGrown => Volatile.Read(ref _hasGrown) == 1;

		/// <summary>
		/// A read found the log truncated, replaced or corrupted since it was parsed, so it must be reloaded.
		/// </summary>
		public bool HasChanged => Volatile.Read(ref _hasChanged) == 1;

		/// <summary>
		/// How many bytes have been read back from the log so far: whole blocks, by every reader.
		/// </summary>
		/// <remarks>
		/// A reader can count what it read by comparing the value before and after, though readers on other threads add to it too (#1027).
		/// </remarks>
		public long BytesRead => Interlocked.Read(ref _bytesRead);

		/// <summary>
		/// Creates a complete source from checksums saved when the log was parsed, so a log reopened from its saved index reads back through it without being parsed again (#1023).
		/// </summary>
		/// <param name="path">The log.</param>
		/// <param name="startOffset">Where the range parsed starts in the file.</param>
		/// <param name="endOffset">Where the range parsed ends in the file.</param>
		/// <param name="lengthWhenOpened">The log's length now, so a log parsed only in part is not taken for one that grew.</param>
		/// <param name="checksums">What <see cref="GetChecksums"/> returned for the same range: one checksum for each block it covers.</param>
		/// <param name="displayPath">The log as the analyst knows it, when <paramref name="path"/> is a copy: see <see cref="Path"/>.</param>
		public static LogFileSource Create(string path, long startOffset, long endOffset, long lengthWhenOpened, ReadOnlySpan<ulong> checksums, string? displayPath = null)
		{
			ArgumentException.ThrowIfNullOrEmpty(path);
			ArgumentOutOfRangeException.ThrowIfNegative(startOffset);
			ArgumentOutOfRangeException.ThrowIfLessThan(endOffset, startOffset);
			ArgumentOutOfRangeException.ThrowIfNegative(lengthWhenOpened);

			var blockCount = GetBlockCount(startOffset, endOffset);

			if (checksums.Length != blockCount)
			{
				throw new ArgumentException($"The range is expected to have one checksum for each of its {blockCount} blocks, but {checksums.Length} were given.", nameof(checksums));
			}

			// The full path, as the builder keeps, so reads still find the log if the working directory changes.
			var source = new LogFileSource(System.IO.Path.GetFullPath(path), displayPath, startOffset, lengthWhenOpened);
			source.Extend(endOffset);
			source.Complete(checksums.ToArray());

			return source;
		}

		/// <summary>
		/// Returns the checksum of each block of the range parsed, from the block that holds <see cref="StartOffset"/>, so they can be saved with the log's index (#1023).
		/// </summary>
		/// <exception cref="InvalidOperationException">The log is still being parsed.</exception>
		public ReadOnlySpan<ulong> GetChecksums()
		{
			return Volatile.Read(ref _checksums) ?? throw new InvalidOperationException("The log is still being parsed, so its checksums are not complete yet.");
		}

		/// <summary>
		/// Reads the bytes at <paramref name="fileOffset"/> into <paramref name="destination"/>, after checking the blocks that hold them.
		/// </summary>
		/// <remarks>
		/// When the read throws, what <paramref name="destination"/> holds is undefined.
		/// </remarks>
		/// <exception cref="InvalidOperationException">The log is still being parsed.</exception>
		/// <exception cref="LogFileChangedException">
		/// The log is shorter than the range parsed, or a block read has changed.
		/// Or, with <see cref="LogFileChangedException.IsUnreadable"/>, the log or its folder is gone, the log can no longer be opened for reading,
		/// or another application holds it without sharing reading. A read never waits for it.
		/// </exception>
		public void Read(long fileOffset, Span<byte> destination)
		{
			var checksums = Volatile.Read(ref _checksums) ?? throw new InvalidOperationException("The log is still being parsed, so its bytes cannot be read back yet.");

			if (fileOffset < this.StartOffset || fileOffset > this.EndOffset - destination.Length)
			{
				throw new ArgumentOutOfRangeException(nameof(fileOffset), fileOffset, "The bytes are expected to be within the range parsed.");
			}

			if (destination.IsEmpty)
			{
				return;
			}

			var readEnd = fileOffset + destination.Length;
			var firstChecksum = this.StartOffset / BlockSize;
			long length;

			// One block at a time, so the memory a read uses does not grow with what it reads.
			var buffer = ArrayPool<byte>.Shared.Rent(BlockSize);

			try
			{
				using (SafeFileHandle handle = System.IO.File.OpenHandle(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
				{
					length = RandomAccess.GetLength(handle);

					if (length < this.EndOffset)
					{
						throw new LogFileChangedException(this.Path, this.EndOffset, length);
					}

					for (var block = fileOffset / BlockSize; block * BlockSize < readEnd; block++)
					{
						var blockStart = System.Math.Max(block * BlockSize, this.StartOffset);
						var blockEnd = System.Math.Min((block + 1) * BlockSize, this.EndOffset);
						Span<byte> bytes = buffer.AsSpan(0, (int)(blockEnd - blockStart));

						ReadExactly(handle, bytes, blockStart);
						Interlocked.Add(ref _bytesRead, bytes.Length);

						if (XxHash3.HashToUInt64(bytes) != checksums[block - firstChecksum])
						{
							throw new LogFileChangedException(this.Path, blockStart);
						}

						var copyStart = System.Math.Max(blockStart, fileOffset);
						var copyEnd = System.Math.Min(blockEnd, readEnd);
						bytes.Slice((int)(copyStart - blockStart), (int)(copyEnd - copyStart)).CopyTo(destination.Slice((int)(copyStart - fileOffset)));
					}
				}
			}
			catch (LogFileChangedException exception)
			{
				// Once per parse: a filter's parallel workers, and each screen row, find the same change (#1025).
				if (Interlocked.Exchange(ref _hasChanged, 1) == 0)
				{
					Log.Default.Write(
						LogSeverityType.Warning,
						$"The log has changed since it was opened, so it must be reloaded. {this.DescribeFile()}, ExpectedLength={exception.ExpectedLength}, ActualLength={exception.ActualLength}, ChangedOffset={exception.ChangedOffset}");
				}

				throw;
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				// Once, as for a change, so scrolling a log that is gone does not log each row.
				if (Interlocked.Exchange(ref _hasBeenUnreadable, 1) == 0)
				{
					Log.Default.Write(LogSeverityType.Warning, exception, $"The log can no longer be read. {this.DescribeFile()}");
				}

				throw LogFileChangedException.FromReadFailure(this.Path, exception);
			}
			finally
			{
				ArrayPool<byte>.Shared.Return(buffer);
			}

			// Only once the blocks read are known to be unchanged: a longer log that was replaced has not grown.
			if (length > System.Math.Max(_lengthWhenOpened, this.EndOffset) && Interlocked.Exchange(ref _hasGrown, 1) == 0)
			{
				Log.Default.Write(
					LogSeverityType.Warning,
					$"The log has grown since it was opened. {this.DescribeFile()}, ExpectedLength={System.Math.Max(_lengthWhenOpened, this.EndOffset)}, ActualLength={length}");
			}
		}

		/// <summary>
		/// The log for the application's log: its path, and the file read when that is a copy.
		/// </summary>
		private string DescribeFile()
		{
			return string.Equals(this.Path, _filePath, StringComparison.Ordinal)
				? $"Path={this.Path}"
				: $"Path={this.Path}, FilePath={_filePath}";
		}

		/// <summary>
		/// The number of blocks, and so of checksums, in the range from <paramref name="startOffset"/> to <paramref name="endOffset"/>.
		/// </summary>
		private static int GetBlockCount(long startOffset, long endOffset)
		{
			return endOffset == startOffset
				? 0
				: checked((int)(((endOffset - 1) / BlockSize) - (startOffset / BlockSize) + 1));
		}

		/// <summary>
		/// Records that the bytes parsed so far end at <paramref name="endOffset"/>.
		/// </summary>
		internal void Extend(long endOffset)
		{
			Volatile.Write(ref _endOffset, endOffset);
		}

		/// <summary>
		/// Makes the source readable, once the log has been parsed.
		/// </summary>
		internal void Complete(ulong[] checksums)
		{
			Volatile.Write(ref _checksums, checksums);
		}

		private void ReadExactly(SafeFileHandle handle, Span<byte> destination, long fileOffset)
		{
			var done = 0;

			while (done < destination.Length)
			{
				var read = RandomAccess.Read(handle, destination.Slice(done), fileOffset + done);

				if (read == 0)
				{
					// The log was truncated after its length was read.
					throw new LogFileChangedException(this.Path, this.EndOffset, fileOffset + done);
				}

				done += read;
			}
		}
	}
}
