using Caveat.App.ViewModels;

namespace Caveat.App.Views;

public partial class ResultPage : ContentPage
{
	private readonly ResultViewModel _viewModel;

	public ResultPage(ResultViewModel viewModel)
	{
		InitializeComponent();
		_viewModel = viewModel;
		BindingContext = viewModel;
		viewModel.HighlightsChanged += (_, _) => RenderPost();
		RenderPost();
	}

	// Leaving the screen stops the model; switching to another app does not.
	protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
	{
		base.OnNavigatedFrom(args);
		_viewModel.Cancel();
	}

	private void RenderPost()
	{
		PostTextLayout.Children.Clear();
		if (_viewModel.Post is not { } post)
		{
			return;
		}

		for (var i = 0; i < post.Blocks.Count; i++)
		{
			var blockIndex = i;
			var highlights = _viewModel.Findings
				.Where(f => f.Finding.BlockIndex == blockIndex)
				.Select(f => new Highlight(f.Number, f.Finding.Start, f.Finding.Length, f.IsSelected))
				.ToList();

			PostTextLayout.Children.Add(new Label
			{
				FormattedText = PostTextFormatter.Build(post.Blocks[i], _viewModel.UncertainWordConfidence, highlights),
				FontSize = 16,
				LineBreakMode = LineBreakMode.WordWrap,
			});
		}
	}
}
