namespace BlueDotBrigade.Weevil.Gui.Diagnostics
{
	using System;
	using System.Linq;
	using System.Management;
	using System.Runtime.InteropServices;
	using BlueDotBrigade.Weevil.Diagnostics;
	using BlueDotBrigade.Weevil.IO;

	class ComputerSnapshot
	{
		private const string DefaultString = "Unknown";

		public ComputerSnapshot()
		{
			this.CpuName = DefaultString;
			this.CpuProcessors = 0;
			this.CpuCores = 0;

			this.OsName = DefaultString;
			this.OsVersion = DefaultString;
			this.OsIs64Bit = false;
			this.OsInstalledAt = DateTime.MaxValue;
			this.OsBootedAt = DateTime.MaxValue;
			
			this.RamTotalInstalled = new StorageUnit();
			this.RamTotalFree = new StorageUnit();
		}

		/// <summary>
		/// Reads the available physical memory: free and standby pages, the figure Task Manager shows as Available (#1028).
		/// </summary>
		/// <remarks>
		/// It answers in microseconds, unlike <see cref="Create"/>, whose WMI queries take a noticeable moment, so an open can read it.
		/// </remarks>
		/// <returns>The available memory, or <see langword="null"/> when Windows cannot say.</returns>
		public static StorageUnit? ReadAvailableMemory()
		{
			var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };

			return GlobalMemoryStatusEx(ref status)
				? new StorageUnit(status.AvailablePhysical)
				: null;
		}

		public string CpuName { get; private set; }

		public uint CpuProcessors { get; private set; }
		public uint CpuCores { get; private set; }

		public string OsName { get; private set; }
		public string OsVersion { get; private set; }
		public bool OsIs64Bit { get; private set; }
		public DateTime OsInstalledAt { get; private set; }
		public DateTime OsBootedAt { get; private set; }
		public TimeSpan OsUptime => this.OsBootedAt == DateTime.MaxValue 
			? TimeSpan.Zero 
			: DateTime.Now - this.OsBootedAt;

		/// <summary>
		/// Total amount of physical memory available to the operating system.
		/// This value does not necessarily indicate the true amount of physical memory,
		/// but what is reported to the operating system as available to it.
		/// </summary>
		public StorageUnit RamTotalInstalled { get; private set; }

		/// <summary>
		/// Represents the amount of physical memory that is not currently in use.
		/// </summary>
		public StorageUnit RamTotalFree { get; private set; }

		public static ComputerSnapshot Create()
		{
			var snapshot = new ComputerSnapshot
			{
				OsName = Environment.OSVersion.ToString(),
				OsIs64Bit = Environment.Is64BitOperatingSystem,
			};
			
			try
			{
				var cpuQuery = new SelectQuery("SELECT * FROM Win32_Processor");

				using (var searcher = new ManagementObjectSearcher(cpuQuery))
				{
					using (ManagementObjectCollection results = searcher.Get())
					{
						// Only the first processor is read.
						ManagementBaseObject? result = results.Cast<ManagementBaseObject>().FirstOrDefault();

						if (result != null)
						{
							var managementObject = (ManagementObject)result;

							snapshot.CpuName = managementObject["Name"] as string ?? DefaultString;
							snapshot.CpuProcessors = (uint)managementObject["NumberOfLogicalProcessors"];
							snapshot.CpuCores = (uint)managementObject["NumberOfCores"];
						}
					}
				}

				var osQuery = new SelectQuery("select * from Win32_OperatingSystem");

				using (var searcher = new ManagementObjectSearcher(osQuery))
				{
					using (ManagementObjectCollection results = searcher.Get())
					{
						// Windows reports one operating system: the one running.
						ManagementBaseObject? result = results.Cast<ManagementBaseObject>().FirstOrDefault();

						if (result != null)
						{
							var managementObject = (ManagementObject)result;

							snapshot.OsName = managementObject["Caption"] as string ?? DefaultString;
							snapshot.OsVersion = managementObject["Version"] as string ?? DefaultString;

							var installDate = managementObject["InstallDate"].ToString();
							snapshot.OsInstalledAt = ManagementDateTimeConverter.ToDateTime(installDate);

							var bootedAt = managementObject["LastBootUpTime"].ToString();
							snapshot.OsBootedAt = ManagementDateTimeConverter.ToDateTime(bootedAt);

							var totalVisibleKb = (ulong)managementObject["TotalVisibleMemorySize"];
							snapshot.RamTotalInstalled += new StorageUnit(totalVisibleKb * StorageUnit.BytesPerKilobyte);

							var totalFreeKb = (ulong)managementObject["FreePhysicalMemory"];
							snapshot.RamTotalFree += new StorageUnit(totalFreeKb * StorageUnit.BytesPerKilobyte);
						}
					}
				}
			}
			catch (Exception e)
			{
				Log.Default.Write(
					LogSeverityType.Error,
					e,
					"An unexpected error occurred while taking a snapshot of the computer hardware.");
			}

			return snapshot;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct MemoryStatusEx
		{
			public uint Length;
			public uint MemoryLoad;
			public ulong TotalPhysical;
			public ulong AvailablePhysical;
			public ulong TotalPageFile;
			public ulong AvailablePageFile;
			public ulong TotalVirtual;
			public ulong AvailableVirtual;
			public ulong AvailableExtendedVirtual;
		}

		[DllImport("kernel32.dll", SetLastError = true)]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
	}
}
