namespace BlueDotBrigade.Weevil.Filter
{
	using System;
	using System.Collections.Generic;
	using System.Collections.Immutable;
	using BlueDotBrigade.Weevil.Filter.Expressions;
	using Data;
	using Diagnostics;
	using Expressions.Monikers;

	internal class FilterStrategy : IFilterStrategy
	{
		private static readonly FilterStrategy _instance = new FilterStrategy();

		private readonly FilterType _filterType;
		private readonly IFilterCriteria _filterCriteria;

		public static FilterStrategy KeepAllRecords => _instance;

		public static readonly string[] ExpressionDelimiter = new string[] { "||" };

		private const string HideDebugRecords = "HideDebugRecords";
		private const string HideTraceRecords = "HideTraceRecords";
		private const string IncludePinned = "IncludePinned";
		private const string IncludeBookmarks = "IncludeBookmarks";

		private readonly LogicalOrOperation _inclusiveFilter;
		private readonly LogicalOrOperation _exclusiveFilter;

		private readonly ExpressionBuilder? _expressionBuilder;

		private readonly bool _includePinned;
		private readonly bool _includeBookmarks;
		private readonly IBookmarkManager? _bookmarkManager;
		private readonly IRecordState? _state;

		static FilterStrategy()
		{
			// static constructor required
			// ... to tell C# compiler not to mark type as beforefieldinit
			// ... https://csharpindepth.com/articles/singleton
		}

		private FilterStrategy()
		{
			// A marker with no expressions.
			_filterCriteria = Weevil.Filter.FilterCriteria.None;
			_inclusiveFilter = new LogicalOrOperation(ImmutableArray<IExpression>.Empty);
			_exclusiveFilter = new LogicalOrOperation(ImmutableArray<IExpression>.Empty);
		}


		public FilterStrategy(
			ICoreExtension coreExtension,
			ContextDictionary context,
			IFilterAliasExpander filterAliasExpander,
			FilterType filterType,
			IFilterCriteria filterCriteria,
			IRegionManager regionManager,
			IBookmarkManager bookmarkManager,
			IRecordState state,
			ElapsedTimes? previousElapsedTimes = null)
		{
			_filterType = filterType;
			_filterCriteria = filterCriteria;
			_bookmarkManager = bookmarkManager;
			_state = state;

            _expressionBuilder = ExpressionBuilder.Create(coreExtension, context, filterType, filterCriteria, regionManager, bookmarkManager, _state, previousElapsedTimes ?? ElapsedTimes.None);

			List<IExpression> inclusiveExpressions = ConvertCriteriaIntoExpressions(filterAliasExpander, _expressionBuilder, filterCriteria, true);
			List<IExpression> exclusiveExpressions = ConvertCriteriaIntoExpressions(filterAliasExpander, _expressionBuilder, filterCriteria, false);

			exclusiveExpressions.AddRange(ConvertConfigurationIntoExpressions(filterCriteria.Configuration));

			_inclusiveFilter = new LogicalOrOperation(ImmutableArray.Create(inclusiveExpressions.ToArray()));
			_exclusiveFilter = new LogicalOrOperation(ImmutableArray.Create(exclusiveExpressions.ToArray()));

			if (filterCriteria.Configuration.ContainsKey(IncludePinned))
			{
				if (bool.TryParse(filterCriteria.Configuration[IncludePinned].ToString(), out var userConfigurationValue))
				{
					_includePinned = userConfigurationValue;
				}
			}

			if (filterCriteria.Configuration.ContainsKey(IncludeBookmarks))
			{
				if (bool.TryParse(filterCriteria.Configuration[IncludeBookmarks].ToString(), out var userConfigurationValue))
				{
					_includeBookmarks = userConfigurationValue;
				}
			}
		}

		public ExpressionBuilder? GetExpressionBuilder()
		{
			return _expressionBuilder;
		}

		public ExpressionBuilder GetAnalyzerExpressionBuilder()
		{
			if (_filterType == FilterType.RegularExpression && _expressionBuilder != null)
			{
				return _expressionBuilder;
			}

			return ExpressionBuilder.CreateRegularExpressionBuilder(_filterCriteria);
		}

		public FilterType FilterType => _filterType;

		public IFilterCriteria FilterCriteria => _filterCriteria;

		public LogicalOrOperation InclusiveFilter => _inclusiveFilter;

		public LogicalOrOperation ExclusiveFilter => _exclusiveFilter;

		/// <summary>
		/// Determines if a record should be kept based on filter criteria and special record settings.
		/// 
		/// Filter Logic:
		/// 1. No include, no exclude: all records visible
		/// 2. Only include: matching records are visible
		/// 3. Only exclude: all records visible except those matching exclude filter
		/// 4. Include and exclude: records matching include filter, then exclude matching records
		/// 
		/// Special Records (override the include and exclude filters):
		/// - If "show pinned" is enabled: pinned records are ALWAYS visible
		/// - If "show bookmarks" is enabled: bookmarked records are ALWAYS visible
		/// </summary>
		public bool CanKeep(IRecord record, ContentBuffer content)
		{
			var canKeepRecord = false;

			if (_inclusiveFilter.Count == 0 && _exclusiveFilter.Count == 0)
			{
				// No filters applied, so show everything.
				canKeepRecord = true;
			}
			else
			{
				// Check if record should be kept due to pinned or bookmarked status first
				var isPinned = _includePinned && _state != null && _state.IsPinned(record);
				var isBookmarked = _includeBookmarks && _bookmarkManager != null && _bookmarkManager.TryGetBookmarkName(record.LineNumber, out _);

				if (isPinned || isBookmarked)
				{
					// When configured, ALWAYS show pinned or bookmarked records.
					canKeepRecord = true;
				}
				else
				{
					// Filters exist and only one (or neither) special option is enabled
					// Apply normal filtering logic
					if (_inclusiveFilter.Count > 0 && _exclusiveFilter.Count == 0)
					{
						canKeepRecord = _inclusiveFilter.IsMatch(record, content);
					}
					else if (_inclusiveFilter.Count == 0 && _exclusiveFilter.Count > 0)
					{
						canKeepRecord = !_exclusiveFilter.IsMatch(record, content);
					}
					else
					{
						if (_inclusiveFilter.IsMatch(record, content))
						{
							var isRecordIgnored = _exclusiveFilter.IsMatch(record, content);
							canKeepRecord = !isRecordIgnored;
						}
					}
				}
			}

			return canKeepRecord;
		}

		private static List<IExpression> ConvertCriteriaIntoExpressions(IFilterAliasExpander filterAliasExpander, ExpressionBuilder expressionBuilder, IFilterCriteria filterCriteria, bool forInclusiveFilter)
		{
			var results = new List<IExpression>();

			var filter = forInclusiveFilter ? filterCriteria.Include : filterCriteria.Exclude;

			filter = filterAliasExpander.Expand(filter);

			var expressions = filter.Split(ExpressionDelimiter, StringSplitOptions.RemoveEmptyEntries);

			foreach (var serializedValue in expressions)
			{
				if (expressionBuilder.TryGetExpression(serializedValue, out IExpression expression))
				{
					results.Add(expression);
				}
			}

			return results;
		}

		private static List<IExpression> ConvertConfigurationIntoExpressions(IReadOnlyDictionary<string, object> configuration)
		{
			var results = new List<IExpression>();

			if (configuration.ContainsKey(HideDebugRecords))
			{
				if (bool.TryParse(configuration[HideDebugRecords].ToString(), out var hideRecords))
				{
					if (hideRecords)
					{
						results.Add(new SeverityTypeExpression(SeverityType.Debug));
						Log.Default.Write(LogSeverityType.Debug, $"Records of type `Debug` will not be included in the results.");
					}
				}
			}

			if (configuration.ContainsKey(HideTraceRecords))
			{
				if (bool.TryParse(configuration[HideTraceRecords].ToString(), out var hideRecords))
				{
					if (hideRecords)
					{
						results.Add(new SeverityTypeExpression(SeverityType.Verbose));
						Log.Default.Write(LogSeverityType.Debug, $"Records of type `Trace` will not be included in the results.");
					}
				}
			}

			return results;
		}
	}
}
