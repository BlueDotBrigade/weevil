namespace BlueDotBrigade.Weevil.Windows.Dialogs.Storage
{
	using System;
	using System.Collections.Generic;
	using System.IO;
	using System.Threading;

	/// <summary>
	/// Lists and reads the drives, folders and containers, such as zips, that the file browser shows.
	/// </summary>
	/// <remarks>
	/// <see cref="ContainerReader"/> reads the file system and zips. A test substitutes its own, for example to make a listing fail or wait.
	/// Every member may be called from a background thread.
	/// </remarks>
	public interface IContainerReader : IDisposable
	{
		/// <summary>
		/// Says whether a file with this name is entered like a folder, as a zip is.
		/// </summary>
		bool IsContainerName(string name);

		/// <summary>
		/// Lists what a place holds, or why it could not be listed.
		/// </summary>
		ListingResult List(Location location);

		/// <summary>
		/// Says what a typed path names, or <see langword="null"/> when it names nothing.
		/// </summary>
		ItemKind? GetKind(Location location);

		/// <summary>
		/// Says whether a file exists, on disk or in a container, for example a log's sidecar beside it.
		/// </summary>
		bool Exists(Location file);

		/// <summary>
		/// Opens a file for reading, on disk or in a container. The caller disposes the stream.
		/// </summary>
		/// <exception cref="ArgumentException"><paramref name="file"/> is <see cref="Location.Computer"/>, which is not a file.</exception>
		Stream OpenRead(Location file);

		/// <summary>
		/// Returns a short name for a file in a container, the same each time for the same file: 16 hexadecimal characters,
		/// from the outermost container's full path, each container's entry name, and the file's CRC-32 and size as its container records them (#1253).
		/// </summary>
		/// <remarks>
		/// Reads only the container's directory, so the file is not copied to tell whether it is the same one.
		/// </remarks>
		/// <exception cref="ArgumentException"><paramref name="file"/> is not in a container.</exception>
		string GetCopyKey(Location file);

		/// <summary>
		/// Gives the path of a file on disk: a file on disk as it is, and a file in a container copied out to <paramref name="destinationFolder"/>,
		/// with the companions beside it that exist, such as <c>App.log.xml</c> for <c>App.log</c>.
		/// </summary>
		/// <param name="companionSuffixes">What a companion's name adds to the file's, such as <c>.xml</c>.</param>
		/// <param name="cancellationToken">Stops the copy, for example when the dialog closes (#1251).</param>
		/// <remarks>
		/// A copy of the file already in <paramref name="destinationFolder"/>, of the file's size, is used as it is, since it may be open (#1253);
		/// a shorter one, left by a copy that stopped, is copied over. A companion already there is kept, not copied over:
		/// it holds what the analyst added since the file was last opened from the container.
		/// A copy that is cancelled or fails deletes what this call copied, and <paramref name="destinationFolder"/> when this call created it, so no partial copy is left.
		/// </remarks>
		/// <exception cref="ArgumentException"><paramref name="file"/> is <see cref="Location.Computer"/>, which is not a file.</exception>
		/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
		string Extract(Location file, IEnumerable<string> companionSuffixes, string destinationFolder, CancellationToken cancellationToken = default);
	}
}
