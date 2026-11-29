namespace BlueDotBrigade.Weevil
{
	using System;
	using BlueDotBrigade.Weevil.Data;

	public class RawRecordFormatter : IRecordFormatter
	{
		public string Format(IRecord record)
		{
			ArgumentNullException.ThrowIfNull(record);

			return record.Content;
		}
	}
}
