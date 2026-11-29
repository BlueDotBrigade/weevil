namespace BlueDotBrigade.Weevil
{
	using System;
	using System.Collections.Immutable;
	using System.Linq;
	using System.Text;
	using BlueDotBrigade.Weevil.Data;
	using BlueDotBrigade.Weevil.Navigation;
	using BlueDotBrigade.Weevil.TestTools.Data;
	using NSubstitute;

	[TestClass]
	public class SelectionManagerTest
	{
		[TestMethod]
		public void Select_FirstRecord_Line1Selected()
		{
			using IEngine engine = Engine
				.UsingPath(new Daten().AsFilePath("SampleData.log"))
				.Open();

			engine.Selector.Select(lineNumber: 1);

			RecordList selectedRecords = engine.Selector.GetSelected();

			selectedRecords.Count.Should().Be(1);
			selectedRecords[0].LineNumber.Should().Be(1);
		}
		[TestMethod]
		public void Select_LastRecord_Line32Selected()
		{
			using IEngine engine = Engine
				.UsingPath(new Daten().AsFilePath("SampleData.log"))
				.Open();

			engine.Selector.Select(lineNumber: 32);

			RecordList selectedRecords = engine.Selector.GetSelected();

			selectedRecords.Count.Should().Be(1);
			selectedRecords[0].LineNumber.Should().Be(32);
		}

		[TestMethod]
		public void Select_NonExistentRecord_ThrowsRecordNotFound()
		{
			using IEngine engine = Engine
				.UsingPath(new Daten().AsFilePath("SampleData.log"))
				.Open();

			Action act = () => engine.Selector.Select(lineNumber: int.MaxValue);
			act.Should().Throw<RecordNotFoundException>();

			engine.Selector.SelectedCount.Should().Be(0);
		}

		[TestMethod]
		public void GivenALineTheFilterHides_WhenSelectedByLineNumber_ThenRecordNotFoundIsThrown()
		{
			using IEngine engine = Engine
				.UsingPath(new Daten().AsFilePath("SampleData.log"))
				.Open();
			engine.Filter.Apply(Filter.FilterType.PlainText, new Filter.FilterCriteria("Id=002"));

			Action act = () => engine.Selector.Select(lineNumber: 1);

			act.Should().Throw<RecordNotFoundException>();
			engine.Selector.SelectedCount.Should().Be(0);
		}

		[TestMethod]
		public void GivenALineTheFilterHides_WhenUnselectedByLineNumber_ThenRecordNotFoundIsThrownAndTheSelectionIsKept()
		{
			using IEngine engine = Engine
				.UsingPath(new Daten().AsFilePath("SampleData.log"))
				.Open();
			engine.Filter.Apply(Filter.FilterType.PlainText, new Filter.FilterCriteria("Id=002"));
			var shownLineNumber = engine.Filter.Results.GetLineNumber(0);
			engine.Selector.Select(shownLineNumber);

			Action act = () => engine.Selector.Unselect(lineNumber: 1);

			act.Should().Throw<RecordNotFoundException>();
			engine.Selector.GetSelected().Select(record => record.LineNumber).Should().Equal(shownLineNumber);
		}

		[TestMethod]
		public void GivenLinesTheFilterHides_WhenSelectedOnly_ThenOnlyTheRecordsShownBetweenThemAreSelected()
		{
			RecordList records = R.WithLineNumbers(1, 10);
			RecordList odd = records.Where(r => r.LineNumber % 2 == 1).ToImmutableArray();
			SelectionManager selector = CreateSelector(records, odd);

			selector.SelectOnly(2, 6);

			selector.GetSelected().Select(record => record.LineNumber).Should().Equal(3, 5);
		}

		[TestMethod]
		public void GivenLinesBeyondTheRecords_WhenSelectedOnly_ThenNothingIsSelected()
		{
			RecordList records = R.WithLineNumbers(1, 10);
			SelectionManager selector = CreateSelector(records);
			selector.SelectOnly(1, 3);

			selector.SelectOnly(100, 200);

			selector.SelectedCount.Should().Be(0);
		}

		[TestMethod]
		public void GivenALineTheFilterHides_WhenToggled_ThenRecordNotFoundIsThrown()
		{
			RecordList records = R.WithLineNumbers(1, 10);
			RecordList odd = records.Where(r => r.LineNumber % 2 == 1).ToImmutableArray();
			SelectionManager selector = CreateSelector(records, odd);

			Action toggle = () => selector.Toggle(2);

			toggle.Should().Throw<RecordNotFoundException>();
			selector.SelectedCount.Should().Be(0);
		}

		[TestMethod]
		public void GivenSelectedRecords_WhenTheirLinesAreLookedUp_ThenNoRecordIsCreated()
		{
			// A grid asks for each row it draws, so a lookup reads only the results' line numbers (#1137); the list throws if a record is created.
			RecordList records = R.WithLineNumbers(11, 20);
			var state = new RecordState();

			// Selecting moves the active record, which is a record: only the selector reads the list that refuses to create one.
			NavigationManager navigationManager = CreateNavigationManager(records, state);
			var selector = new SelectionManager(new RecordScope(records), new ColumnsOnlyRecordList(records), navigationManager, Encoding.UTF8, state, () => { });
			selector.SelectOnly(12, 13);

			selector.SelectedCount.Should().Be(2);
			selector.IsSelected(13).Should().BeTrue();
			selector.IsSelected(14).Should().BeFalse();
			selector.IsSelected(99).Should().BeFalse();
		}

		private static SelectionManager CreateSelector(RecordList records)
		{
			return CreateSelector(records, records);
		}

		private static SelectionManager CreateSelector(RecordList records, RecordList visibleRecords)
		{
			var state = new RecordState();
			NavigationManager navigationManager = CreateNavigationManager(visibleRecords, state);

			return new SelectionManager(new RecordScope(records), visibleRecords, navigationManager, Encoding.UTF8, state, () => { });
		}

		/// <summary>
		/// Selecting reads only the records and their state, so the log's path, extension and session are placeholders.
		/// </summary>
		private static NavigationManager CreateNavigationManager(RecordList records, RecordState state)
		{
			return new NavigationManager(string.Empty, Substitute.For<ICoreExtension>(), records, new Session(records.Count), state);
		}
	}
}
