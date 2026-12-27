using Caveat.App.Services;
using Caveat.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Caveat.App.ViewModels;

public partial class HomeViewModel : ObservableObject
{
    private readonly SharedInputSource _input;
    private readonly ClassifierRuntime _runtime;
    private readonly ILogger<HomeViewModel> _logger;

    public HomeViewModel(SharedInputSource input, ClassifierRuntime runtime, ILogger<HomeViewModel> logger)
    {
        _input = input;
        _runtime = runtime;
        _logger = logger;
        WarmUp();
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EvaluateTextCommand))]
    public partial string Text { get; set; } = string.Empty;

    private bool CanEvaluateText() => !string.IsNullOrWhiteSpace(Text);

    [RelayCommand(CanExecute = nameof(CanEvaluateText))]
    private void EvaluateText() => _input.Offer(new SharedInput.Text(Text));

    // System photo picker: needs no storage permission.
    [RelayCommand]
    private async Task PickImageAsync()
    {
        try
        {
            var picked = await MediaPicker.Default.PickPhotosAsync(new MediaPickerOptions { SelectionLimit = 1 });
            var file = picked?.FirstOrDefault();
            if (file is null)
            {
                return;
            }

            await using var stream = await file.OpenReadAsync();
            var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            buffer.Position = 0;
            _input.Offer(new SharedInput.Image(buffer));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Picking an image failed.");
        }
    }

    /// <summary>Loads the classifier into memory ahead of the first evaluation, so that the user does not wait for it.</summary>
    private void WarmUp() => _ = Task.Run(async () =>
    {
        try
        {
            await _runtime.WarmUpAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Loading the model ahead of time failed.");
        }
    });
}
