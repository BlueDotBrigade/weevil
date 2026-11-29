namespace BlueDotBrigade.Weevil
{
	using System.Collections.Immutable;
	using System.Diagnostics.CodeAnalysis;

	public interface IBookmarkManager
	{
		ImmutableArray<Bookmark> Bookmarks { get; }

		void Create(int id, string? bookmarkName, int lineNumber);

		bool Rename(int lineNumber, string newName);

		void Clear();

		bool Clear(int lineNumber);

		public bool TryGetBookmarkName(int lineNumber, out string bookmarkName);

		public bool TryGetBookmarkById(int id, [MaybeNullWhen(false)] out Bookmark bookmark);

		public bool TryGetBookmark(int lineNumber, [MaybeNullWhen(false)] out Bookmark bookmark);
	}
}