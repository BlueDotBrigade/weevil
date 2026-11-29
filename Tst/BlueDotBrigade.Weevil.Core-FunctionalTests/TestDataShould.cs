namespace BlueDotBrigade.Weevil
{
	using System.Collections.Generic;
	using System.IO;
	using System.Linq;
	using System.Xml.Linq;

	/// <summary>
	/// Verifies that test data is checked out the same way on every machine (issue #961).
	/// </summary>
	[TestClass]
	public class TestDataShould
	{
		private static readonly XNamespace SidecarNamespace =
			"http://schemas.datacontract.org/2004/07/BlueDotBrigade.Weevil.Configuration.Sidecar.v2";

		[TestMethod]
		public void GivenGlobalDefaultSidecar_WhenReadingTableOfContents_ThenEachByteOffsetIsTheStartOfItsLine()
		{
			var logFilePath = new Daten().AsFilePath(From.GlobalDefault);
			List<long> lineStarts = GetLineStarts(File.ReadAllBytes(logFilePath));

			var sections = XDocument
				.Load($"{logFilePath}.xml")
				.Descendants(SidecarNamespace + "Section")
				.Select(section => GetChild(section, "RelatesTo"))
				.ToList();

			sections.Should().NotBeEmpty();

			foreach (XElement relatesTo in sections)
			{
				var lineNumber = (int)GetChild(relatesTo, "LineNumber");
				var byteOffset = (long)GetChild(relatesTo, "ByteOffset");

				byteOffset.Should().Be(lineStarts[lineNumber - 1], $"line {lineNumber} starts at its saved byte offset");
			}
		}

		private static XElement GetChild(XElement parent, string name)
		{
			return parent.Element(SidecarNamespace + name)
				?? throw new InvalidOperationException($"<{parent.Name.LocalName}> has no <{name}> element.");
		}

		private static List<long> GetLineStarts(byte[] content)
		{
			var lineStarts = new List<long> { 0 };

			for (var i = 0; i < content.Length; i++)
			{
				if (content[i] == '\n')
				{
					lineStarts.Add(i + 1);
				}
			}

			return lineStarts;
		}
	}
}
