namespace BlueDotBrigade.Weevil.Filter.Expressions.Regular
{
	using System;
	using System.Collections.Generic;
	using System.Diagnostics;
	using System.Globalization;
	using System.Text.RegularExpressions;
	using System.Threading;
	using Data;
	using Diagnostics;

	[DebuggerDisplay("Expression={_expressionValue}")]
	public class RegularExpression : IExpression
	{
		/// <summary>
		/// How long a regular expression may spend matching one record, or one text, before it is stopped (#1363).
		/// </summary>
		/// <remarks>
		/// A normal match takes microseconds. Only an expression that backtracks without end, such as <c>(a+)+$</c>, reaches it.
		/// </remarks>
		public static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(5);

		private readonly Regex _expression;
		private readonly ThreadLocal<Regex> _threadExpression;
		private readonly string _expressionValue;

		/// <summary>
		/// Initializes a new instance of the <see cref="RegularExpression"/> class for the specified regular expression.
		/// </summary>
		/// <param name="expression">The regular expression pattern to match.</param>
		/// <see href="https://docs.microsoft.com/en-us/dotnet/standard/base-types/regular-expression-language-quick-reference">MSDN: RegEx Quick Reference</see>
		/// <see href="https://download.microsoft.com/download/D/2/4/D240EBF6-A9BA-4E4F-A63F-AEB6DA0B921C/Regular%20expressions%20quick%20reference.pdf">MSDN: RegEx Quick Reference (PDF)</see>
		public RegularExpression(string expression)
			 : this(expression, RegexOptions.None)
		{
			// nothing to do
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="RegularExpression"/> class for the specified regular expression.
		/// </summary>
		/// <param name="expression">The regular expression pattern to match.</param>
		/// <param name="options">A bitwise combination of the enumeration values that modify the regular expression.</param>
		/// <see href="https://docs.microsoft.com/en-us/dotnet/standard/base-types/regular-expression-language-quick-reference">MSDN: RegEx Quick Reference</see>
		/// <see href="https://download.microsoft.com/download/D/2/4/D240EBF6-A9BA-4E4F-A63F-AEB6DA0B921C/Regular%20expressions%20quick%20reference.pdf">MSDN: RegEx Quick Reference (PDF)</see>
		public RegularExpression(string expression, RegexOptions options)
		{
			try
			{
				_expressionValue = expression;
				_expression = new Regex(expression, RegexOptions.Compiled | options, MatchTimeout);

				// A `Regex` reuses one internal runner. When filter threads match at the same time,
				// all but one would allocate a new runner for every record, so each thread gets its own `Regex`.
				// Case-insensitive matching uses the culture current when a `Regex` is created, so each copy uses this one.
				CultureInfo culture = CultureInfo.CurrentCulture;
				_threadExpression = new ThreadLocal<Regex>(() =>
				{
					CultureInfo threadCulture = CultureInfo.CurrentCulture;
					CultureInfo.CurrentCulture = culture;
					try
					{
						return new Regex(expression, RegexOptions.Compiled | options, MatchTimeout);
					}
					finally
					{
						CultureInfo.CurrentCulture = threadCulture;
					}
				});
			}
			catch (Exception e)
			{
				Log.Default.Write(
					 LogSeverityType.Error,
					 "The regular expression is not valid.",
					 new Dictionary<string, object>
					 {
								{ "Expression", expression},
					 });

				throw new InvalidExpressionException(expression, e);
			}
		}

		/// <exception cref="InvalidExpressionException">The expression took longer than <see cref="MatchTimeout"/> to match the record.</exception>
		public bool IsMatch(IRecord record, ContentBuffer content)
		{
			try
			{
				// The factory never returns null; ThreadLocal<T>.Value is annotated as if it could.
				return (_threadExpression.Value ?? _expression).IsMatch(content.Read(record));
			}
			catch (RegexMatchTimeoutException exception)
			{
				throw CreateTimeoutException(exception);
			}
		}

		public IDictionary<string, string> GetKeyValuePairs(IRecord record)
		{
			return GetKeyValuePairs(record, record.Content);
		}

		/// <summary>
		/// As <see cref="GetKeyValuePairs(IRecord)"/>, for a record whose content has already been read,
		/// so a record that several expressions test is decoded once (#1133).
		/// </summary>
		public IDictionary<string, string> GetKeyValuePairs(IRecord record, string content)
		{
			IDictionary<string, string> results = GetKeyValuePairs(content);

			if (results.Count > 0)
			{
				Log.Default.Write(
					LogSeverityType.Trace,
					$"Data found within record content. {nameof(record.LineNumber)}={record.LineNumber}, TotalMatches={results.Count}");
			}

			return results;
		}

		/// <exception cref="InvalidExpressionException">The expression took longer than <see cref="MatchTimeout"/> to match <paramref name="value"/>.</exception>
		public IDictionary<string, string> GetKeyValuePairs(string value)
		{
			try
			{
				return ReadKeyValuePairs(value);
			}
			catch (RegexMatchTimeoutException exception)
			{
				throw CreateTimeoutException(exception);
			}
		}

		private Dictionary<string, string> ReadKeyValuePairs(string value)
		{
			var results = new Dictionary<string, string>();

			MatchCollection matches = _expression.Matches(value);
			
			var groupNames = _expression.GetGroupNames();

			foreach (Match match in matches)
			{
				foreach (var groupName in groupNames)
				{
					var groupValue = match.Groups[groupName].Value;
					if (int.TryParse(groupName, out var groupNumber))
					{
						// For now, we only care about named groups.
						// ... Ignore numbered groups.
					}
					else
					{
						if (results.ContainsKey(groupName))
						{
							throw new MatchCountException(
								_expressionValue,
								$"The regular expression group should match only one value. GroupName={groupName}"
							);

						}
						else
						{
							results.Add(groupName, groupValue);
						}
					}
				}
			}

			return results;
		}

		/// <summary>
		/// The filter, or the analysis, stops and says why, rather than leaving out the record it couldn't match (#1363).
		/// </summary>
		private InvalidExpressionException CreateTimeoutException(RegexMatchTimeoutException exception)
		{
			var seconds = (int)MatchTimeout.TotalSeconds;

			return new InvalidExpressionException(
				_expressionValue,
				$"The regular expression took longer than {seconds} seconds to match one record, so it was stopped. Simplify it: for example, avoid a repeat inside a repeat, such as (a+)+.",
				exception);
		}

		public static string GetFriendlyParameterName(string key)
		{
			return key;
		}
	}
}