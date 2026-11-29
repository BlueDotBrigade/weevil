namespace BlueDotBrigade.Weevil.Gui
{
	using System;
	using BlueDotBrigade.Weevil.Configuration;

	internal class SoftwareDetailsBulletin
	{
		public SoftwareDetailsBulletin()
		{
			this.CurrentVersion = ApplicationInfo.NotSpecified.LatestReleaseVersion;
			this.LatestReleaseDetails = ApplicationInfo.NotSpecified;
			this.IsUpdateAvailable = false;
		}

		public SoftwareDetailsBulletin(Version? currentVersion, ApplicationInfo? latestReleaseDetails)
		{
			this.CurrentVersion = currentVersion ?? new Version();
			this.LatestReleaseDetails = latestReleaseDetails ?? ApplicationInfo.NotSpecified;

			if (!this.LatestReleaseDetails.Equals(ApplicationInfo.NotSpecified))
			{
				var current = new Version(
					this.CurrentVersion.Major, 
					this.CurrentVersion.Minor, 
					this.CurrentVersion.Build);
				
				var latest = new Version(
					this.LatestReleaseDetails.LatestReleaseVersion.Major, 
					this.LatestReleaseDetails.LatestReleaseVersion.Minor, 
					this.LatestReleaseDetails.LatestReleaseVersion.Build);

				this.IsUpdateAvailable = latest > current;
			}
		}
		public bool IsUpdateAvailable { get; }

		public ApplicationInfo LatestReleaseDetails { get; }

		public Version CurrentVersion { get; }
	}
}
