namespace BlueDotBrigade.Weevil.Configuration.Sidecar.v2
{
	using System;

	public class Header
	{
		public DateTime SavedAt { get; set; }

		public Version? SchemaVersion { get; set; }
	}
}