namespace BlueDotBrigade.Weevil.Gui.Converters
{
	using System;
	using System;
	using System;
	using System.Collections.Generic;
	using System.Globalization;
	using System.Globalization;
	using System.Globalization;
	using System.Linq;
	using System.Text;
	using System.Threading.Tasks;
	using System.Windows;
	using System.Windows;
	using System.Windows.Data;
	using System.Windows.Data;
	using System.Windows.Data;
	using BlueDotBrigade.Weevil.Data;
	using BlueDotBrigade.Weevil.Gui.Filter;
	using global::BlueDotBrigade.Weevil;
	using global::BlueDotBrigade.Weevil.Data;
	using global::BlueDotBrigade.Weevil.Gui.Filter;
	
	public class BookmarkStringConverter : IMultiValueConverter
	{
		/// <summary>
		/// Expects:
		///   values[0]: The current row (the item in the ListView), or an IRecord
		///   values[1]: The parent FilterViewModel (the DataContext of the UserControl/Window)
		///   values[2]: True indicates that a tooltip is being created.
		/// </summary>
                public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
                {
                        if (values.Length < 2)
                        {
                                return string.Empty;
                        }

                        IRecord? record = RowViewModel.ToRecord(values[0]);
                        var viewModel = values[1] as FilterViewModel;

                        if (record == null || viewModel == null)
                        {
                                return string.Empty;
                        }

                        var isToolTip = false;
                        if (values.Length >= 3)
                        {
                                bool.TryParse(values[2]?.ToString(), out isToolTip);
                        }

                        if (viewModel.TryGetBookmark(record, out Bookmark? bookmark))
                        {
                                var symbol = BookmarkSymbol.GetSymbol(bookmark.Name);
                                var bookmarkText = bookmark.Id > 0
                                        ? $"{bookmark.Id} : {bookmark.Name} "
                                        : $"{bookmark.Name} ";

                                if (isToolTip)
                                {
                                        return bookmark.Id > 0
                                                ? $"Bookmark: {bookmark.Name} (Ctrl+{bookmark.Id})"
                                                : $"Bookmark: {bookmark.Name}";
                                }

                                var displayPart = parameter as string;
                                if (string.IsNullOrEmpty(displayPart))
                                {
                                        return $"{symbol} {bookmarkText}";
                                }

                                if (string.Equals(displayPart, "Symbol", StringComparison.OrdinalIgnoreCase))
                                {
                                        return symbol;
                                }

                                if (string.Equals(displayPart, "Details", StringComparison.OrdinalIgnoreCase))
                                {
                                        return bookmarkText;
                                }

                                return $"{symbol} {bookmarkText}";
                        }

                        return string.Empty;
                }

		public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture)
		{
			throw new NotImplementedException();
		}
	}

}