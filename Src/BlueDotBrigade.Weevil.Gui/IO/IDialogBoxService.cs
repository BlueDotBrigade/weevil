namespace BlueDotBrigade.Weevil.Gui.IO
{
	using System;
	using System.Collections.Immutable;
	using System.Diagnostics.CodeAnalysis;
	using BlueDotBrigade.Weevil.Analysis;
	using BlueDotBrigade.Weevil.Data;
	using BlueDotBrigade.Weevil.Filter;
	using BlueDotBrigade.Weevil.IO;

	internal interface IDialogBoxService : IUserDialog
	{
		/// <summary>
		/// Shows the Open As dialog, so the user finds a log and chooses how to open it in one window (#1215). Every way to open a log shows it (#1217).
		/// </summary>
		/// <param name="location">
		/// The folder or zip to show, or a file to select in its folder, such as a log dropped on Weevil.
		/// When <see langword="null"/>, the last folder used, or else the user's documents.
		/// </param>
		/// <param name="checkBeforeOpening">
		/// Checks the log chosen before it is extracted from a zip or opened, given the path it will have on disk, off the UI thread:
		/// a <see cref="LogInUseException"/> it throws keeps the dialog open and shows why (#1254).
		/// </param>
		/// <param name="choice">The log chosen and its mode, or <see langword="null"/> when the user cancelled.</param>
		/// <returns><see langword="false"/> when the user cancelled: nothing opens, and nothing was extracted.</returns>
		bool TryShowOpenAs(string? location, Action<string> checkBeforeOpening, [NotNullWhen(true)] out OpenAsChoice? choice);

		string ShowSaveFile(string targetDirectory, string targetFileName);

		void ShowMessage(string message, string caption);

		/// <summary>
		/// Asks the user a question that has a Yes or a No answer.
		/// </summary>
		/// <returns><see langword="true"/> when the user answered Yes.</returns>
		bool ShowQuestion(string message, string caption);

		string ShowUserPrompt(string title, string userPrompt);

		bool TryShowUserPrompt(string title, string userPrompt, string validationPattern, string validationError, out string userValue);

		void ShowDashboard(Version weevilVersion, IEngine engine, ImmutableArray<IInsight> insights, IBulletinMediator bulletinMediator);

		/// <summary>
		/// Closes the dashboard, if one is open.
		/// </summary>
		void CloseDashboard();

		/// <param name="aliasExpander">Expands the log's aliases in the expressions graphed, as the filter does (#1421).</param>
		void ShowGraph(RecordList records, string selectedPattern, string sourceFilePath, IFilterAliasExpander aliasExpander);
		
		bool TryShowGoTo(string defaultValue, out string userValue);

		bool TryGetExpressions(string defaultRegex, string recordsDescription, out string regularExpression);

		bool TryGetThreshold(
			string defaultRegex,
			string recordsDescription,
			string defaultThreshold,
			string defaultComparison,
			out string regularExpression,
			out string threshold,
			out string comparison);
	}
}