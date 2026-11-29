namespace BlueDotBrigade.Weevil.Gui
{
	internal class DroppedFileEventArgs
	{
		public DroppedFileEventArgs(string filePath)
		{
			this.FilePath = filePath;
		}

		public string FilePath { get; private set; }
	}
}