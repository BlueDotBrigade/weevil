namespace BlueDotBrigade.Weevil.Data
{
	using System;
	using System.Diagnostics;
	using System.Diagnostics.CodeAnalysis;

	/// <threadsafety static="true" instance="true" />
	[DebuggerDisplay("Line {" + nameof(LineNumber) + "}: {this.DebuggerString()}")]
	public sealed class Record : IRecord, IEquatable<IRecord>
	{
		/// <summary>
		/// Indicates the system was unable to determine when the record was generated.
		/// </summary>
		// Declared before Dummy, which reads it: static fields are set in the order they are written (#1391).
		public static readonly DateTime CreationTimeUnknown = DateTime.MaxValue;

		/// <summary>
		/// Represents a surrogate that is used when a genuine record is not available.
		/// </summary>
		[SuppressMessage("Microsoft.Security", "CA2104")]
		public static readonly IRecord Dummy = new Record(
			-1,
			CreationTimeUnknown,
			SeverityType.Verbose,
			string.Empty);

		private readonly RecordFacts _facts;

		// The content: a string, or the chunk of the log's bytes that holds it (#1133).
		private readonly object _content;
		private readonly int _contentOffset;
		private readonly int _contentLength;

		public Record(int lineNumber, DateTime createdAt, SeverityType severity, string? content)
		: this(lineNumber, createdAt, severity, content, isMultiLine: false, wasGeneratedByUi: false)
		{
			// nothing to do
		}

		/// <param name="isMultiLine">The record spans several lines of the log.</param>
		/// <param name="wasGeneratedByUi">The record was written by the application's user interface thread.</param>
		public Record(int lineNumber, DateTime createdAt, SeverityType severity, string? content,
			 bool isMultiLine, bool wasGeneratedByUi)
		{
			this.LineNumber = lineNumber;
			this.CreatedAt = createdAt;
			_content = content ?? string.Empty;
			_facts = new RecordFacts(severity, isMultiLine, wasGeneratedByUi);
		}

		/// <summary>
		/// Creates a record whose content is the bytes at <paramref name="contentOffset"/> in <paramref name="chunk"/>, decoded when it is read (#1133).
		/// </summary>
		/// <param name="isMultiLine">The record spans several lines of the log, which <see cref="Content"/> joins with <c>\r\n</c>.</param>
		/// <param name="wasGeneratedByUi">The record was written by the application's user interface thread.</param>
		public Record(int lineNumber, DateTime createdAt, SeverityType severity, ContentChunk chunk, int contentOffset, int contentLength,
			 bool isMultiLine, bool wasGeneratedByUi)
		{
			ArgumentNullException.ThrowIfNull(chunk);

			if (contentOffset < 0 || contentLength < 0 || contentOffset > chunk.Length - contentLength)
			{
				throw new ArgumentOutOfRangeException(nameof(contentOffset), contentOffset, "The content is expected to be within the chunk.");
			}

			this.LineNumber = lineNumber;
			this.CreatedAt = createdAt;
			_content = chunk;
			_contentOffset = contentOffset;
			_contentLength = contentLength;
			_facts = new RecordFacts(severity, isMultiLine, wasGeneratedByUi);
		}

		public int LineNumber { get; }

		public DateTime CreatedAt { get; }

		public SeverityType Severity => _facts.Severity;

		public bool IsMultiLine => _facts.IsMultiLine;

		public bool WasGeneratedByUi => _facts.WasGeneratedByUi;

		/// <remarks>
		/// When the record holds the log's bytes, each read decodes them into a new string. To read many records, use a <see cref="ContentBuffer"/>.
		/// </remarks>
		public string Content => _content as string ?? ((ContentChunk)_content).GetString(_contentOffset, _contentLength, this.IsMultiLine);

		public bool HasContent => !string.IsNullOrWhiteSpace(this.Content);

#if DEBUG
		/// <summary>
		/// Returns a new record with the same line, facts and content, as a record list over a record table will (#1136).
		/// </summary>
		internal Record Copy()
		{
			return _content is ContentChunk chunk
				? new Record(this.LineNumber, this.CreatedAt, this.Severity, chunk, _contentOffset, _contentLength, this.IsMultiLine, this.WasGeneratedByUi)
				: new Record(this.LineNumber, this.CreatedAt, this.Severity, (string)_content, this.IsMultiLine, this.WasGeneratedByUi);
		}
#endif

		/// <summary>
		/// Returns where the content's bytes are, if the record holds the log's bytes rather than a string (#1025).
		/// </summary>
		/// <returns><see langword="false"/> when the record holds a string, which <see cref="Content"/> returns as it is.</returns>
		internal bool TryGetContentBytes([NotNullWhen(true)] out ContentChunk? chunk, out int offset, out int length)
		{
			chunk = _content as ContentChunk;
			offset = _contentOffset;
			length = _contentLength;

			return chunk != null;
		}

		/// <summary>
		/// Returns <see langword="true"/> if it is known when the record was created.
		/// </summary>
		public static bool ValidateCreationTime(IRecord record)
		{
			ArgumentNullException.ThrowIfNull(record);

			return record.CreatedAt != CreationTimeUnknown;
		}

		public bool HasCreationTime => Record.ValidateCreationTime(this);

		/// <summary>
		/// Indicates whether the provided value refers to a dummy record, or a null value.
		/// </summary>
		/// <returns>
		///     Returns <see langword="true" /> when the parameter refers to <see langword="null" /> or <see cref="Record.Dummy" />.
		///     Records are equal by line number, so any <see cref="Record" /> on line −1, the dummy's line, is the dummy; a log's line numbers start at 1 (#1135).
		/// </returns>
		public static bool IsDummyOrNull([NotNullWhen(false)] IRecord? record)
		{
			return record?.Equals(Record.Dummy) ?? true;
		}

		/// <summary>
		/// Indicates whether the parameter refers to an authentic record. 
		/// </summary>
		/// Returns
		/// <see langword="true" />
		/// when the provided
		/// <see cref="Record" />
		/// is not
		/// <see langword="null" />
		/// or
		/// <see cref="Record.Dummy" />
		/// .
		public static bool IsGenuine([NotNullWhen(true)] IRecord? record)
		{
			return !IsDummyOrNull(record);
		}

		/// <summary>
		/// A record is equal to any record with the same line number, which identifies a record within its log (#1135).
		/// </summary>
		/// <remarks>
		/// Records will be created when they are read (#1021), so one line can give several record objects.
		/// Records of different logs with the same line number are equal too: Weevil compares records only within one log.
		/// </remarks>
		public bool Equals(IRecord? other)
		{
			return other is not null && other.LineNumber == this.LineNumber;
		}

		public override bool Equals(object? obj)
		{
			return obj is IRecord other && Equals(other);
		}

		public override int GetHashCode()
		{
			return this.LineNumber;
		}

		private string DebuggerString()
		{
			return this.Content.Length <= 64 ? this.Content : this.Content.Substring(0, 64);
		}

		public override string ToString()
		{
			return $@"LineNumber={this.LineNumber}, Severity={this.Severity}, HasContent={this.HasContent}, CreatedAt={this.CreatedAt}, IsMultiLine={this.IsMultiLine}, WasGeneratedByUi={this.WasGeneratedByUi}";
		}
	}
}
