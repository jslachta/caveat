using System.Collections.ObjectModel;
using Caveat.App.Localization;
using Caveat.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Caveat.App.ViewModels;

public enum BlockSelectionState { Processing, Selecting, Unreadable }

/// <summary>One block of read text offered to the user.</summary>
public partial class BlockChoice(int index, PostBlock block, bool isSelected) : ObservableObject
{
    public int Index { get; } = index;

    public PostBlock Block { get; } = block;

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = isSelected;
}

public partial class BlockSelectionViewModel(
    IPostExtractor extractor,
    ExtractionThresholds thresholds,
    ILogger<BlockSelectionViewModel> logger) : ObservableObject, IQueryAttributable
{
    private byte[]? _imageBytes;
    private ExtractedPost? _candidates;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProcessing), nameof(IsSelecting), nameof(IsUnreadable))]
    public partial BlockSelectionState State { get; set; }

    /// <summary>Blocks to pick from, in reading order.</summary>
    public ObservableCollection<BlockChoice> Choices { get; } = [];

    [ObservableProperty]
    public partial string? FailureText { get; set; }

    [ObservableProperty]
    public partial ImageSource? OriginalImage { get; set; }

    [ObservableProperty]
    public partial bool IsOriginalVisible { get; set; }

    public bool IsProcessing => State == BlockSelectionState.Processing;

    public bool IsSelecting => State == BlockSelectionState.Selecting;

    public bool IsUnreadable => State == BlockSelectionState.Unreadable;

    public float UncertainWordConfidence => thresholds.UncertainWordConfidence;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        // Called again with an empty query when the user comes back from the result page.
        if (query.TryGetValue(Routes.ImageKey, out var value) && value is byte[] bytes)
        {
            _ = ReadAsync(bytes);
        }
    }

    [RelayCommand]
    private void ToggleBlock(BlockChoice choice)
    {
        choice.IsSelected = !choice.IsSelected;
        ConfirmSelectionCommand.NotifyCanExecuteChanged();
    }

    private bool CanConfirmSelection() => Choices.Any(c => c.IsSelected);

    [RelayCommand(CanExecute = nameof(CanConfirmSelection))]
    private async Task ConfirmSelectionAsync()
    {
        if (_candidates is null || _imageBytes is null)
        {
            return;
        }

        var post = PostComposer.FromSelection(_candidates, [.. Choices.Where(c => c.IsSelected).Select(c => c.Index)]);
        await Shell.Current.GoToAsync(Routes.Result, new ShellNavigationQueryParameters
        {
            [Routes.PostKey] = post,
            [Routes.ImageKey] = _imageBytes,
        });
    }

    [RelayCommand]
    private void ToggleOriginal() => IsOriginalVisible = !IsOriginalVisible;

    private async Task ReadAsync(byte[] imageBytes)
    {
        _imageBytes = imageBytes;
        _candidates = null;
        Choices.Clear();
        IsOriginalVisible = false;
        OriginalImage = ImageSource.FromStream(() => new MemoryStream(imageBytes));
        State = BlockSelectionState.Processing;

        ExtractionResult result;
        try
        {
            using var image = new MemoryStream(imageBytes);
            result = await extractor.ExtractAsync(image, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Extraction failed unexpectedly.");
            result = new ExtractionResult.Failed(new ExtractionFailure(ExtractionFailureReason.UnreadableImage));
        }

        switch (result)
        {
            case ExtractionResult.Success success:
                _candidates = success.Post;
                for (var i = 0; i < success.Post.Blocks.Count; i++)
                {
                    var block = success.Post.Blocks[i];
                    Choices.Add(new BlockChoice(i, block, block.Kind == BlockKind.Body));
                }

                ConfirmSelectionCommand.NotifyCanExecuteChanged();
                State = BlockSelectionState.Selecting;
                break;

            case ExtractionResult.Failed failed:
                FailureText = AppText.Get($"Reason_{failed.Failure.Reason}");
                State = BlockSelectionState.Unreadable;
                break;
        }
    }
}
