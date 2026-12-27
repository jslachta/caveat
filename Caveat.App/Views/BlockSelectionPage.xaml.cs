using System.Collections.Specialized;
using Caveat.App.ViewModels;
using Microsoft.Maui.Controls.Shapes;

namespace Caveat.App.Views;

public partial class BlockSelectionPage : ContentPage
{
	private readonly BlockSelectionViewModel _viewModel;

	public BlockSelectionPage(BlockSelectionViewModel viewModel)
	{
		InitializeComponent();
		_viewModel = viewModel;
		BindingContext = viewModel;
		viewModel.Choices.CollectionChanged += OnChoicesChanged;
	}

	private void OnChoicesChanged(object? sender, NotifyCollectionChangedEventArgs e)
	{
		switch (e.Action)
		{
			case NotifyCollectionChangedAction.Add when e.NewItems is not null:
				foreach (BlockChoice choice in e.NewItems)
				{
					ChoicesLayout.Children.Add(BuildChoice(choice));
				}

				break;

			default:
				ChoicesLayout.Children.Clear();
				foreach (var choice in _viewModel.Choices)
				{
					ChoicesLayout.Children.Add(BuildChoice(choice));
				}

				break;
		}
	}

	/// <summary>A tappable card with the text of one block. The tap is on the card, never on a span.</summary>
	private Border BuildChoice(BlockChoice choice)
	{
		var card = new Border
		{
			Padding = 12,
			StrokeShape = new RoundRectangle { CornerRadius = 8 },
			Content = new Label
			{
				FormattedText = PostTextFormatter.Build(choice.Block, _viewModel.UncertainWordConfidence),
				FontSize = 16,
				LineBreakMode = LineBreakMode.WordWrap,
			},
		};
		card.GestureRecognizers.Add(new TapGestureRecognizer
		{
			Command = _viewModel.ToggleBlockCommand,
			CommandParameter = choice,
		});
		SemanticProperties.SetDescription(card, choice.Block.Text);

		ApplySelection(card, choice.IsSelected);
		choice.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(BlockChoice.IsSelected))
			{
				ApplySelection(card, choice.IsSelected);
			}
		};

		return card;
	}

	private static void ApplySelection(Border card, bool isSelected)
	{
		card.Stroke = PostTextFormatter.ResourceColor(isSelected ? "Primary" : "Gray500");
		card.StrokeThickness = isSelected ? 3 : 1;
		card.Opacity = isSelected ? 1.0 : 0.6;
	}
}
