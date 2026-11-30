namespace BlueDotBrigade.Weevil.Data
{
	using System;
	using System.Collections;
	using System.Collections.Generic;
	using System.Collections.Immutable;
	using System.Threading;

	/// <summary>
	/// A read-only list of records, in the order they were given, which callers read instead of an <see cref="ImmutableArray{T}"/> (#1136).
	/// </summary>
	/// <remarks>
	/// Once records are created when they are read (#1021), a list may create each record it returns, so two reads of a position may return
	/// different objects: read a record once rather than reading the same position many times, and compare records by line number, never by reference.
	/// A list never changes: filters and Clear publish new lists.
	/// <see cref="IndexOf"/> and <see cref="Contains"/> find a record by its line number, as records are equal by line number (#1135).
	/// </remarks>
	public abstract class RecordList : IList<IRecord>, IReadOnlyList<IRecord>
	{
		/// <summary>
		/// A list without records.
		/// </summary>
#pragma warning disable S3887, S2386 // A false positive: a RecordList is read-only, though it implements IList (#1405).
		public static readonly RecordList Empty = new ArrayRecordList(ImmutableArray<IRecord>.Empty);
#pragma warning restore S3887, S2386

		public abstract int Count { get; }

		public bool IsEmpty => this.Count == 0;

		public bool IsReadOnly => true;

		public abstract IRecord this[int position] { get; }

		/// <summary>
		/// Returns the line number of the record at <paramref name="position"/>, without creating the record (#1137).
		/// </summary>
		public abstract int GetLineNumber(int position);

		/// <summary>
		/// Returns when the record at <paramref name="position"/> was created, or <see cref="Record.CreationTimeUnknown"/>,
		/// without creating the record (#1137).
		/// </summary>
		public abstract DateTime GetCreatedAt(int position);

		/// <summary>
		/// Returns the content of the record at <paramref name="position"/>, read with <paramref name="content"/>,
		/// without creating the record when the list does not hold it (#1150).
		/// </summary>
		/// <remarks>
		/// The same text as <see cref="ContentBuffer.Read(IRecord)"/> returns for the record, valid until <paramref name="content"/> reads another.
		/// </remarks>
		public virtual ReadOnlySpan<char> ReadContent(int position, ContentBuffer content)
		{
			ArgumentNullException.ThrowIfNull(content);

			return content.Read(this[position]);
		}

		/// <summary>
		/// Returns what the parser found about the record at <paramref name="position"/>: its severity, whether it spans several lines
		/// and whether the UI thread wrote it, without creating the record (#1150).
		/// </summary>
		public abstract RecordFacts GetFacts(int position);

		IRecord IList<IRecord>.this[int index]
		{
			get => this[index];
			set => throw new NotSupportedException("A record list cannot be changed.");
		}

		/// <summary>
		/// Wraps <paramref name="records"/> without copying them. A default array becomes <see cref="Empty"/>.
		/// </summary>
		public static implicit operator RecordList(ImmutableArray<IRecord> records)
		{
			return records.IsDefaultOrEmpty ? Empty : new ArrayRecordList(records);
		}

		/// <summary>
		/// Returns the position of the record on the same line as <paramref name="record"/>, or -1.
		/// </summary>
		public virtual int IndexOf(IRecord? record)
		{
			if (record is null)
			{
				return -1;
			}

			for (var position = 0; position < this.Count; position++)
			{
				if (GetLineNumber(position) == record.LineNumber)
				{
					return position;
				}
			}

			return -1;
		}

		public bool Contains(IRecord? record)
		{
			return IndexOf(record) >= 0;
		}

		public void CopyTo(IRecord[] array, int arrayIndex)
		{
			ArgumentNullException.ThrowIfNull(array);
			ArgumentOutOfRangeException.ThrowIfNegative(arrayIndex);

			if (array.Length - arrayIndex < this.Count)
			{
				throw new ArgumentException("The array is too small to hold every record.", nameof(array));
			}

			for (var position = 0; position < this.Count; position++)
			{
				array[arrayIndex + position] = this[position];
			}
		}

		/// <summary>
		/// Returns the records as an <see cref="ImmutableArray{T}"/>, without copying them when the list already holds one.
		/// </summary>
		public virtual ImmutableArray<IRecord> ToImmutableArray()
		{
			ImmutableArray<IRecord>.Builder records = ImmutableArray.CreateBuilder<IRecord>(this.Count);

			foreach (IRecord record in this)
			{
				records.Add(record);
			}

			return records.MoveToImmutable();
		}

		/// <summary>
		/// Returns a copy of the records that holds their text, so reading the copy never reads the log: it can outlive the log (#1028, #1335).
		/// </summary>
		/// <remarks>
		/// The text is read through one <see cref="ContentBuffer"/>, so a log on disk is read about once per chunk, not once per record (#1027).
		/// On disk that reads the log, so the UI thread calls it in the background.
		/// </remarks>
		/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
		/// <exception cref="IO.LogFileChangedException">The log on disk changed, or can no longer be read.</exception>
		public RecordList CopyWithText(CancellationToken cancellationToken = default)
		{
			var content = new ContentBuffer();
			ImmutableArray<IRecord>.Builder copies = ImmutableArray.CreateBuilder<IRecord>(this.Count);

			for (var position = 0; position < this.Count; position++)
			{
				cancellationToken.ThrowIfCancellationRequested();

				RecordFacts facts = GetFacts(position);

				copies.Add(new Record(
					GetLineNumber(position),
					GetCreatedAt(position),
					facts.Severity,
					ReadContent(position, content).ToString(),
					facts.IsMultiLine,
					facts.WasGeneratedByUi));
			}

			return copies.MoveToImmutable();
		}

		/// <summary>
		/// Returns an enumerator that reads each record once, in order.
		/// </summary>
		public Enumerator GetEnumerator()
		{
			return new Enumerator(this);
		}

		IEnumerator<IRecord> IEnumerable<IRecord>.GetEnumerator()
		{
			return GetEnumerator();
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return GetEnumerator();
		}

		void ICollection<IRecord>.Add(IRecord item) => throw new NotSupportedException("A record list cannot be changed.");

		void ICollection<IRecord>.Clear() => throw new NotSupportedException("A record list cannot be changed.");

		bool ICollection<IRecord>.Remove(IRecord item) => throw new NotSupportedException("A record list cannot be changed.");

		void IList<IRecord>.Insert(int index, IRecord item) => throw new NotSupportedException("A record list cannot be changed.");

		void IList<IRecord>.RemoveAt(int index) => throw new NotSupportedException("A record list cannot be changed.");

		/// <summary>
		/// Reads each record once, in order, as <see cref="List{T}.Enumerator"/> does, so a <c>foreach</c> over a list allocates nothing (#1136 review).
		/// </summary>
		public struct Enumerator : IEnumerator<IRecord>
		{
			private readonly RecordList _records;
			private readonly int _count;
			private int _position;
			private IRecord? _current;

			internal Enumerator(RecordList records)
			{
				_records = records;
				_count = records.Count;
				_position = -1;
				_current = null;
			}

			// Undefined before MoveNext and after the last record, as for List<T>.Enumerator.
			public IRecord Current => _current!;

			object IEnumerator.Current => this.Current;

			public bool MoveNext()
			{
				if (_position + 1 < _count)
				{
					_position++;
					_current = _records[_position];
					return true;
				}

				_position = _count;
				_current = null;
				return false;
			}

			public void Reset()
			{
				_position = -1;
				_current = null;
			}

			public void Dispose()
			{
				// nothing to release
			}
		}

		/// <summary>
		/// A record list over an array of records that already exist.
		/// </summary>
		private sealed class ArrayRecordList : RecordList
		{
#if DEBUG
			// Set WEEVIL_TEST_RECORD_COPIES=1 to return a new copy of a record on every read, as a list over a record table will (#1021),
			// so a test run shows which code still relies on reading the same record object twice (#1136).
			// The memory budget tests (#1086) can fail in this mode, because filter results then hold copies.
			private static readonly bool IsCopyingOnRead = Environment.GetEnvironmentVariable("WEEVIL_TEST_RECORD_COPIES") == "1";
#endif

			private readonly ImmutableArray<IRecord> _records;

			public ArrayRecordList(ImmutableArray<IRecord> records)
			{
				_records = records;
			}

			public override int Count => _records.Length;

			public override IRecord this[int position]
			{
				get
				{
#if DEBUG
					if (IsCopyingOnRead && _records[position] is Record record)
					{
						return record.Copy();
					}
#endif
					return _records[position];
				}
			}

			public override int GetLineNumber(int position) => _records[position].LineNumber;

			public override DateTime GetCreatedAt(int position) => _records[position].CreatedAt;

			public override RecordFacts GetFacts(int position)
			{
				IRecord record = _records[position];

				return new RecordFacts(record.Severity, record.IsMultiLine, record.WasGeneratedByUi);
			}

			public override ImmutableArray<IRecord> ToImmutableArray()
			{
#if DEBUG
				if (IsCopyingOnRead)
				{
					return base.ToImmutableArray();
				}
#endif
				return _records;
			}
		}
	}
}
