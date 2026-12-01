namespace BlueDotBrigade.Weevil.Gui.Analysis
{
	using System;
	using System.Collections.Generic;
	using System.ComponentModel;
	using System.Runtime.CompilerServices;
	using System.Windows;
	using BlueDotBrigade.Weevil.Data;
	using BlueDotBrigade.Weevil.Filter;
	using LiveChartsCore;
	using LiveChartsCore.SkiaSharpView;

	public partial class GraphDialog : Window
	{
		private readonly GraphViewModel _viewModel;

		public GraphDialog(RecordList records, string regExPattern, string windowTitle, string sourceFilePath, IFilterAliasExpander aliasExpander)
		{
			LiveCharts.Configure(
				settings => settings
					.AddDefaultMappers()
					.AddSkiaSharp()
					.AddDarkTheme());

			_viewModel = new GraphViewModel(records, regExPattern, windowTitle, sourceFilePath, aliasExpander);
			_viewModel.PropertyChanged += OnViewModelPropertyChanged;
			this.DataContext = _viewModel;

			InitializeComponent();

			this.Title = windowTitle;
			this.Closed += OnWindowClosed;
		}

		private void OnWindowClosed(object? sender, EventArgs e)
		{
			_viewModel.PropertyChanged -= OnViewModelPropertyChanged;
		}

		private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == nameof(GraphViewModel.WindowTitle))
			{
				this.Title = _viewModel.WindowTitle;
			}
		}
	}
}
